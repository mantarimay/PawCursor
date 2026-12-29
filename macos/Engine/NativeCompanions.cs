#if PAW_PORTABLE
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// Native hosts poll on their main thread only when no outfit edit or preview
// is in progress. No pointers or references to managed data escape the call.
// The published bundle is read-only. A per-process cache holds generated UI
// resources, not executable content, and is never reused for another launch.
internal sealed class NativeCompanions : IDisposable
{
    static string ExecutableDirectory()
    {
        if(!OperatingSystem.IsLinux())return AppContext.BaseDirectory;
        string processPath=Environment.ProcessPath;
        if(string.IsNullOrEmpty(processPath))return AppContext.BaseDirectory;
        string executable=File.ResolveLinkTarget(processPath,true)?.FullName ?? processPath;
        return Path.GetDirectoryName(Path.GetFullPath(executable));
    }

    internal static readonly string ContentRoot=OperatingSystem.IsMacOS() &&
        Directory.Exists(Path.Combine(AppContext.BaseDirectory,"..","Resources","Content"))
        ? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","Resources","Content"))
        : Path.Combine(ExecutableDirectory(),"Content");
    internal static IntPtr Module(string stem)
    {
        // These two filenames are part of the engine, not the pack format.
        if(stem!="paw_raster" && stem!="paw_packs")throw new ArgumentException(nameof(stem));
        string name=OperatingSystem.IsWindows()?stem+".dll":"lib"+stem+
            (OperatingSystem.IsMacOS()?".dylib":".so");
        string path=Path.Combine(AppContext.BaseDirectory,name);
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException(name);
        return NativeLibrary.Load(path);
    }

    readonly CompanionLibrary library;
    internal CompanionLibrary Library => library;
    internal void NotifyUpdate()
    {
        Interlocked.Exchange(ref refresh,1);
        Interlocked.Exchange(ref dirty,1);
        Interlocked.Exchange(ref stableAfter,0);
    }
    readonly DirectoryInfo scratch;
    FileSystemWatcher watcher;
    int dirty=1,restart,refresh;
    long retryAt,stableAfter;
    PawCatalog.Snapshot staged;
    string livePath,stagedPath;
    readonly Action changed;
    static readonly UTF8Encoding Strict=new(false,true);

    public NativeCompanions(bool testing, Action reset)
    {
        changed=reset;
        scratch=Directory.CreateTempSubdirectory("PawCursor-view-");
        string home=testing?scratch.FullName:Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PawCursor");
        if(!Path.IsPathFullyQualified(home))throw new IOException("No local companion directory");
        library=new CompanionLibrary(Path.Combine(home,"Companions"));
        library.Prepare();
        Watch();
    }
    void Signal(object sender,FileSystemEventArgs e)
    {
        Interlocked.Exchange(ref stableAfter,Environment.TickCount64+200);
        Interlocked.Exchange(ref dirty,1);
    }
    void Watch()
    {
        watcher?.Dispose();
        watcher=null;
        try
        {
            library.Prepare();
            watcher=new FileSystemWatcher(library.Folder,"*.paw"){
                NotifyFilter=NotifyFilters.LastWrite|NotifyFilters.FileName|NotifyFilters.Size
            };
            watcher.Created+=Signal;
            watcher.Changed+=Signal;
            watcher.Renamed+=Signal;
            watcher.Deleted+=Signal;
            watcher.Error+=(_,_)=>Interlocked.Exchange(ref restart,1);
            watcher.EnableRaisingEvents=true;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            watcher?.Dispose();
            watcher=null;
            Console.Error.WriteLine("Companion directory monitor unavailable: "+e.GetType().Name);
            retryAt=Environment.TickCount64+3000;
        }
    }
    static void ClearView(string directory)
    {
        if(string.IsNullOrEmpty(directory))return;
        try{Directory.Delete(directory,true);}
        catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static void Publish(PawCatalog.Snapshot rows)
    {
        var map=PawCatalog.Publish(rows);
        Outfits.RefreshCatalog(map);
    }
    string Stage()
    {
        if(staged!=null)return stagedPath;
        if(Interlocked.Exchange(ref restart,0)!=0 || (watcher==null && Environment.TickCount64>=retryAt))
        {
            Watch();
            Interlocked.Exchange(ref dirty,1);
        }
        if(Environment.TickCount64<Interlocked.Read(ref stableAfter) || Interlocked.Exchange(ref dirty,0)==0)
            return null;
        var previous=PawCatalog.Current;
        var rows=library.Scan();
        if(rows.Faults>0)Console.Error.WriteLine("Ignored invalid companion files: "+rows.Faults);
        if(Interlocked.Exchange(ref refresh,0)==0 && rows.Matches(previous))return null;
        stagedPath=Path.Combine(scratch.FullName,Guid.NewGuid().ToString("N"));
        // Catalog.Write uses the same generated shape/locale/portrait routines as
        // the installed native gallery. Roll back until the host accepts all data.
        try
        {
            Publish(rows);
            Catalog.Write(stagedPath,true);
            staged=rows;
            return stagedPath;
        }
        catch{ClearView(stagedPath);stagedPath=null;throw;}
        finally{Publish(previous);}
    }
    internal int Invoke(int op,string source,out string output)
    {
        output="";
        switch(op)
        {
            case 0:
                output=Stage();
                return string.IsNullOrEmpty(output)?0:1;
            case 1:
                if(staged==null)return -1;
                Publish(staged);
                changed?.Invoke();
                ClearView(livePath);livePath=stagedPath;
                staged=null;stagedPath=null;
                return 1;
            case 2:
                ClearView(stagedPath);staged=null;stagedPath=null;
                return 1;
            case 3:
                if(string.IsNullOrEmpty(source)||!Path.IsPathFullyQualified(source))return -1;
                output=library.Import(source).Key;
                Interlocked.Exchange(ref refresh,1);
                Interlocked.Exchange(ref dirty,1);
                Interlocked.Exchange(ref stableAfter,0);
                return 1;
            case 4: output=library.Folder;return 1;
            default:return -1;
        }
    }
    internal unsafe int Call(int op,byte* source,byte* result,int capacity)
    {
        if(result==null||capacity<1||capacity>65536)return -1;
        *result=0;
        string file=null;
        if(op==3){
            if(source==null)return -1;
            int n=0;while(n<8192&&source[n]!=0)n++;
            if(n==0||n>=8192)return -1;
            file=Strict.GetString(source,n);
        }
        int status=Invoke(op,file,out string message);
        if(!string.IsNullOrEmpty(message))
        {
            int count=Strict.GetByteCount(message);
            if(count>=capacity){if(op==0)Invoke(2,null,out _);return -1;}
            Strict.GetBytes(message.AsSpan(),new Span<byte>(result,count));result[count]=0;
        }
        return status;
    }

    internal static void Verify(string fixture)
    {
        static void Require(bool test,string why){if(!test)throw new InvalidDataException(why);}
        MediaStore.VerifyAll();
        Require(Cat.PocketRasterEntry!=IntPtr.Zero,"Rust renderer unavailable");
        using var state=new NativeCompanions(true,null);
        const string fennec="paw.fennec-dune";
        string root=Path.GetFullPath(fixture);
        string file=Path.Combine(root,"packs",fennec+".paw");
        string update=Path.Combine(root,"packs-v2",fennec+".paw");
        Require(state.Invoke(0,null,out _)==0 && Cat.CoatCount==89,"initial catalog");
        Require(state.Invoke(3,file,out var key)==1 && key==fennec,"verified import");
        bool Poll(int action)
        {
            var elapsed=Stopwatch.StartNew();
            do
            {
                if(state.Invoke(0,null,out string temp)==1)
                {
                    Require(File.Exists(Path.Combine(temp,"Catalog.json")),"missing staged catalog");
                    return state.Invoke(action,null,out _)==1;
                }
                Thread.Sleep(50);
            }while(elapsed.Elapsed.TotalSeconds<8);
            return false;
        }
        Require(Poll(2)&&Cat.CoatCount==89,"native reject");
        Require(state.Invoke(3,file,out _)==1 && Poll(1),"first install");
        Require(Cat.CoatCount==90 && PawCatalog.Get(89).Revision==1,"first revision");
        var first=PawCatalog.Get(89).Call;
        Require(state.Invoke(3,update,out _)==1 && Poll(1),"upgrade");
        Require(PawCatalog.Get(89).Revision==2 && PawCatalog.Get(89).Key==key &&
                CompanionLibrary.VoiceHash(first)!=CompanionLibrary.VoiceHash(PawCatalog.Get(89).Call),"new voice");
        Require(state.Invoke(4,null,out string folder)==1,"test folder");
        File.Delete(Path.Combine(folder,key+".paw"));
        Require(Poll(1)&&Cat.CoatCount==89,"uninstall");
        string stock=Path.Combine(root,"stock");
        foreach(int id in new[]{0,16,256,281})
        {
            var label="stock.slot-"+id;
            Require(state.Invoke(3,Path.Combine(stock,label+".paw"),out string selected)==1 && selected==label,"preset address");
        }
        Require(Poll(1) && Cat.CoatCount==89 && PawCatalog.Current.Stock.Count==4,"fixed stock addresses");
        Require(PetLook.Original(0).Hat==HatType.Beret && PetLook.Original(256).Hat==HatType.Beret &&
                PetLook.Original(281).Hat==HatType.Beret && AnimalBook.Get(16).Label=="赤狐","appearance revision");
        foreach(var filename in new[]{"partner-0-0.png","partner-0-16.png","partner-1-0.png","partner-2-25.png","partner-2-40.png"})
            Require(File.Exists(Path.Combine(state.livePath,filename)),"missing stock view "+filename);
        foreach(int id in new[]{0,16,256,281})File.Delete(Path.Combine(folder,"stock.slot-"+id+".paw"));
        Require(Poll(1) && PawCatalog.Current.Stock.Count==0 && PetLook.Original(0).Hat!=HatType.Beret &&
            !File.Exists(Path.Combine(state.livePath,"partner-0-0.png")),"stock removal");
        Console.WriteLine("PASS Rust modules, signed import, staged rejection, upgrade, voice, watcher, removal and stock changes");
    }
    public void Dispose()
    {
        watcher?.Dispose();
        ClearView(scratch.FullName);
    }
}
#endif
