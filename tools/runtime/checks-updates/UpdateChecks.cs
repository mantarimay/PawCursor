#if PAW_TEST_WIRE
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

// Offline, deterministic source for UpdateFeed.Fetch. No live requests, shell
// commands, actual installer, or changes to the user's active profile.
internal static class UpdateChecks
{
    static string root,scenario;
    internal static int Requests,Downloads;
    static int assertions;
    const string App="win-x64-msi";
    internal const string Current="2.3.0";
    static CancellationToken None {get{return CancellationToken.None;}}
    internal static void Reset(string repo,string test)
    {
        root=Path.GetFullPath(repo);
        scenario=test;
        Requests=Downloads=0;
    }
    static byte[] Fixture(string name)
    {
        return File.ReadAllBytes(Path.Combine(root,"tools/runtime/checks-updates/fixtures",name+".txt"));
    }
    static byte[] Metadata(string name)
    {
        return File.ReadAllBytes(Path.Combine(root,"updates/lab",name+".txt"));
    }
    internal static Stream Get(Uri url,CancellationToken token,out string jump)
    {
        Interlocked.Increment(ref Requests);
        token.ThrowIfCancellationRequested();
        jump=null;
        if(scenario=="delay"){token.WaitHandle.WaitOne(5000);token.ThrowIfCancellationRequested();}
        bool gitee=url.Host=="gitee.com";
        if(scenario=="offline" || (scenario=="fallback" && gitee))throw new IOException("Offline");
        string path=url.AbsolutePath;
        if(!url.IsAbsoluteUri || url.Scheme!="https" || !url.IsDefaultPort ||
            url.UserInfo.Length!=0 || url.Fragment.Length!=0)throw new Exception("Insecure request.");
        if(scenario=="redirect"){jump="https://nonexistent.invalid/file";return null;}
        if(scenario=="loop"){jump=url.AbsoluteUri;return null;}
        if(scenario=="http"){jump="http://github.com/miniongk/PawCursor/";return null;}
        if(path.EndsWith(".txt",StringComparison.Ordinal))
        {
            Require(path.StartsWith("/miniongk/PawCursor/"+(gitee?"raw/":"")+"lab/companion-runtime/updates/lab/"),
                "Wrong metadata route");
            Require(gitee || url.Host=="raw.githubusercontent.com","Unexpected domain");
            string key=Path.GetFileNameWithoutExtension(path);
            byte[] data=Metadata(key);
            if(key=="companions")
            {
                if(scenario=="nopacks")throw new IOException("Unavailable pack index.");
                if(scenario=="stock" || scenario=="identity" || scenario=="conflict" || scenario=="future" ||
                    scenario=="falsename")data=Fixture(scenario);
            }
            else
            {
                if(scenario=="noapp")throw new IOException("Unavailable app feed.");
                if(scenario=="invalidapp")data=Fixture(scenario);
                else if(scenario=="app" || scenario=="app-bad" || scenario=="app-short" ||
                    scenario=="app-long" || scenario=="app-fallback" || scenario=="app-jump")
                    data=Fixture("app");
            }
            if(scenario=="badindex" || (scenario=="badmirror" && gitee))data[0]^=1;
            if(scenario=="large")Array.Resize(ref data,131073);
            return new MemoryStream(data,false);
        }
        Interlocked.Increment(ref Downloads);
        byte[] file;
        if(path.EndsWith(".paw",StringComparison.Ordinal))
        {
            Require(path.Contains("/updates/lab/packs/"),"Unexpected payload path");
            string fixture=Path.Combine(root,"updates/lab/packs",Path.GetFileName(path));
            if(scenario=="stock")
            {
                foreach(var line in Encoding.ASCII.GetString(Fixture("stock")).Split('\n'))
                {
                    string[] fields=line.Split('|');
                    if(fields.Length!=7 || !fields[0].StartsWith("stock.slot-",StringComparison.Ordinal) ||
                        fields[4]!=Path.GetFileNameWithoutExtension(path))continue;
                    fixture=Path.Combine(root,"tools/runtime/fixtures/stock",fields[0]+".paw");
                }
            }
            file=File.ReadAllBytes(fixture);
            if(scenario=="tamper" || scenario=="onebad" && file.Length<2000 ||
                scenario=="retry-file" && gitee)file[file.Length/2]^=8;
        }
        else
        {
            if(scenario=="app-jump" && url.Host=="github.com")
            {
                jump="https://release-assets.githubusercontent.com/github-production-release-asset/42/file?sig=fixture";
                return null;
            }
            Require((url.Host=="github.com" || gitee) &&
                path=="/miniongk/PawCursor/releases/download/v2.3.1/PawCursor-2.3.1-Windows-x64.msi" ||
                url.Host=="release-assets.githubusercontent.com" && scenario=="app-jump","Unexpected installer path");
            var builder=new StringBuilder();
            for(int i=0;i<2491;i++)builder.Append("PawCursor inert offline test, not an installer.");
            file=Encoding.ASCII.GetBytes(builder.ToString());
            if(scenario=="app-bad" || (scenario=="app-fallback" && gitee))file[42]^=8;
            if(scenario=="app-short")Array.Resize(ref file,file.Length-1);
            if(scenario=="app-long")Array.Resize(ref file,file.Length+1);
        }
        return new MemoryStream(file,false);
    }
    static void Require(bool ok,string message)
    {
        if(!ok)throw new Exception(message);
        assertions++;
    }
    static void Reject(Action operation)
    {
        try{operation();}
        catch(Exception e)
        {
            if(e is InvalidOperationException || e is InvalidDataException || e is IOException ||
                e is OperationCanceledException || e is UnauthorizedAccessException){assertions++;return;}
            throw;
        }
        throw new Exception("Invalid operation was accepted in "+scenario);
    }
    static void CheckFeeds(CompanionLibrary library)
    {
        Require(UpdateFeed.DefaultSource("CN")==1 && UpdateFeed.DefaultSource("156")==1 &&
            UpdateFeed.DefaultSource("TW")==2 && UpdateFeed.DefaultSource("US")==2 &&
            UpdateFeed.DefaultSource(null)==2,"Wrong regional source");
        foreach(string key in new[]{App,"macos-universal","linux-x64-deb","linux-x64-rpm",
                  "linux-x64-tar","linux-arm64-deb","linux-arm64-rpm","linux-arm64-tar"})
        {
            foreach(int source in new[]{1,2})
            {
                Reset(root,"ok");
                var installed=UpdateFeed.Check(key,Current,source,None);
                Require(!installed.Available && installed.Source==source && Requests==1 && Downloads==0,"Current app");
            }
        }
        var s=new UpdateService(library);
        Reset(root,"ok");
        Require(!s.Check(1,App,Current,1,None).Available && Downloads==0,"Unsolicited new companion");
        foreach(string test in new[]{"redirect","loop","http","badindex","large","offline"})
        {
            Reset(root,test);
            Reject(()=>s.Check(5,App,Current,1,None));
            Reject(()=>s.Check(6,App,Current,1,None));
            Require(Downloads==0 && Requests<22,"Unbounded retry");
        }
        foreach(string test in new[]{"fallback","badmirror"})
        {
            Reset(root,test);
            Require(s.Check(5,App,Current,1,None).Source==2 && Requests==2,"Bad primary index not isolated");
            Require(s.Check(6,App,Current,1,None).Source==2 && Downloads==0,"Failed to switch app source");
        }
        foreach(string test in new[]{"conflict","invalidapp"})
        {
            Reset(root,test);
            Reject(()=>s.Check(test=="conflict"?5:6,App,Current,1,None));
        }
        Reset(root,"future");
        Require(!s.Check(5,App,Current,1,None).Available,"Too-new model");
        Reset(root,"app");
        var candidate=Fixture("app");
        Require(!UpdateFeed.Parse(candidate,App,"2.3.1",1).Available &&
            !UpdateFeed.Parse(candidate,App,"2.4.0",1).Available,"App rollback");
        Reject(()=>UpdateFeed.Parse(candidate,"macos-universal",Current,1));
        Reject(()=>UpdateFeed.Parse(candidate,App,"2.03.0",1));
        Reject(()=>s.Check(3,App,Current,1,None));
        Reject(()=>s.Check(6,App,Current,0,None));
        Reject(()=>s.Check(6,"../bad",Current,1,None));
        Reject(()=>s.Check(6,App,Current,1,new CancellationToken(true)));
        Require(Requests==0,"Invalid check contacted network");
    }
    static void CheckInstaller(CompanionLibrary library,string cache)
    {
        var service=new UpdateService(library);
        foreach(string test in new[]{"app-short","app-long","app-bad","app","app-fallback","app-jump"})
        {
            Reset(root,test);
            var offer=service.Check(6,App,Current,test=="app-jump"?2:1,None);
            Require(offer.Available && !offer.IsCompanion && offer.Version=="2.3.1" && Downloads==0,"Installer consent");
            Reject(()=>new UpdateService(library).Apply(offer,cache,null,None));
            if(test=="app-short"||test=="app-long"||test=="app-bad")
            {
                Reject(()=>service.Apply(offer,cache,null,None));
                Require(Directory.GetFiles(cache,"*",SearchOption.AllDirectories).Length==0,"Left a partial file");
                continue;
            }
            int progress=-1;
            string file=service.Apply(offer,cache,p=>progress=p,None);
            Require(Path.GetFileName(file)==offer.Name && progress==100 && UpdateFeed.Verify(offer,file,None),"Installer integrity");
            if(test=="app-fallback")Require(offer.Source==2,"Installer mirror fallback");
            Reject(()=>service.Apply(offer,cache,null,None));
            File.AppendAllText(file,"later change");
            Require(!UpdateFeed.Verify(offer,file,None),"Changed MSI");
            File.Delete(file);
        }
        Reset(root,"app");
        var first=service.Check(6,App,Current,1,None);
        service.Check(5,App,Current,1,None);
        Reject(()=>service.Apply(first,cache,null,None));
        Require(Downloads==0,"Replayed ticket");
        var pending=service.Check(6,App,Current,1,None);
        using(var cancel=new CancellationTokenSource())
            Reject(()=>service.Apply(pending,cache,p=>cancel.Cancel(),cancel.Token));
        Require(Directory.GetFiles(cache,"*",SearchOption.AllDirectories).Length==0,"Cancellation residue");
    }
    static void CheckUpdates(CompanionLibrary library,string tmp)
    {
        var service=new UpdateService(library);
        foreach(string test in new[]{"tamper","onebad","falsename","identity"})
        {
            Reset(root,test);
            var offer=service.Check(5,App,Current,1,None);
            Require(offer.Available && Downloads==0 && offer.NewCount==offer.Count,"Unexpected early download");
            Reject(()=>service.Apply(offer,tmp,null,None));
            Require(library.Scan().Extras.Length==0,"Invalid batch caused partial install");
        }
        Reset(root,"ok");
        var approval=service.Check(5,App,Current,1,None);
        Require(approval.Count==2 && approval.NewCount==2 && Downloads==0,"Opt-in discovery");
        using(var cancel=new CancellationTokenSource())
            Reject(()=>service.Apply(approval,tmp,p=>cancel.Cancel(),cancel.Token));
        Require(library.Scan().Extras.Length==0,"Cancelled change");
        string old=Path.Combine(root,"tools/runtime/fixtures/packs/paw.fennec-dune.paw");
        library.Import(old);
        Reset(root,"app");
        var both=service.Check(1,App,Current,1,None);
        Require(both.Available && both.AppAvailable && both.IsCompanion && both.NewCount==0 && both.Count==1 && Downloads==0,
            "Simultaneous notifications");
        Reset(root,"noapp");
        Require(service.Check(1,App,Current,1,None).IsCompanion,"App failure blocked companion updates");
        Reset(root,"ok");
        var stale=service.Check(5,App,Current,1,None);
        File.Delete(Path.Combine(library.Folder,"paw.fennec-dune.paw"));
        Reject(()=>service.Apply(stale,tmp,null,None));
        Require(library.Scan().Extras.Length==0,"Reinstalled removed pet");
        library.Import(old);
        Reset(root,"retry-file");
        var update=service.Check(5,App,Current,1,None);
        Require(update.Count==1 && update.NewCount==0 && Downloads==0,"New pets bundled into updates");
        int percent=-1;
        string result=service.Apply(update,tmp,p=>{Require(p>=percent,"Progress regression");percent=p;},None);
        var current=library.Scan();
        Require(result=="" && current.Extras.Length==1 && current.Extras[0].Revision==2 &&
            percent==100 && Downloads==2,"Hot update did not survive mirror failure");
        Reject(()=>service.Apply(update,tmp,null,None));
        Reset(root,"ok");
        Require(!service.Check(1,App,Current,1,None).Available && Downloads==0,"Duplicate notification");
        Reject(()=>library.Import(old));
        var more=service.Check(5,App,Current,2,None);
        Require(more.NewCount==1 && more.Count==1 && Downloads==0,"Opt-in second companion");
        service.Apply(more,tmp,null,None);
        Require(library.Scan().Extras.Length==2 && !service.Check(5,App,Current,2,None).Available,"Companions not current");
        foreach(string f in Directory.GetFiles(library.Folder))
            Require(Path.GetExtension(f)==".paw","Install debris");
        Reset(root,"nopacks");
        Require(!service.Check(6,App,Current,2,None).Available,"Pack failure blocked the app");
    }
    static void CheckStock(string tmp)
    {
        Reset(root,"stock");
        var known=Path.Combine(root,"tools/runtime/fixtures/stock");
        var library=new CompanionLibrary(Path.Combine(tmp,"BuiltIn"));
        var service=new UpdateService(library);
        foreach(string bad in new[]{"invalid-hat","invalid-slot","old"})
            Reject(()=>library.Import(Path.Combine(known,bad+".paw")));
        foreach(string invalid in new[]{"stock.slot-258","stock.slot-259","stock.slot-296","stock.slot-89",
                "stock.slot-00","stock.slot--1"})Reject(()=>CompanionPack.Address(invalid));
        int supported=0;
        for(int i=0;i<Outfits.Figure+Pocket.Shelf.Count;i++)if(CompanionPack.StockIndex(i))supported++;
        Require(supported==127 && supported==CompanionPack.StockLimit,"Missing editable companion");
        Require(library.Scan().Stock.Count==0 && Cat.CoatCount==89,"Dirty stock test");
        var baseCat=PetLook.Original(0);
        var baseFigure=PetLook.Original(256);
        var oldFox=AnimalBook.Get(16);
        Outfits.Load(tmp);
        // A deliberate custom choice that happens to match a future default.
        var personal=(PetLook[])Outfits.Saved.Clone();
        var chosen=CompanionPack.Parse(File.ReadAllBytes(Path.Combine(known,"stock.slot-0.paw"))).Look.Value;
        personal[0]=chosen;
        Require(Outfits.Save(personal),"Save personal style");
        var offers=service.Check(1,App,Current,1,None);
        Require(offers.IsCompanion && offers.Count==4 && offers.NewCount==0 && Downloads==0,"Default pack upgrades");
        service.Apply(offers,tmp,null,None);
        Require(Downloads==4 && Cat.CoatCount==89 && PetLook.Original(0).Equals(baseCat),"Update bypassed UI gate");
        Action refresh=delegate{Outfits.RefreshCatalog(PawCatalog.Publish(library.Scan()));};
        refresh();
        Require(PawCatalog.Current.Extras.Length==0 && PawCatalog.Current.Stock.Count==4 &&
            PawCatalog.Current.Ids.Count==0 && Cat.CoatCount==89,"Stock update consumed slots");
        Require(PetLook.Original(0).Equals(chosen) && Outfits.Saved[0].Equals(chosen) &&
            Outfits.Saved[256].Hat==HatType.Beret && PetLook.Original(281).Hat==HatType.Beret,"Stock preset not visible");
        Require(AnimalBook.Get(16)!=oldFox && AnimalBook.Get(16).Kind==oldFox.Kind &&
            AnimalBook.Get(16).Coat!=oldFox.Coat,"In-place model patch");
        Require(Outfits.Save((PetLook[])Outfits.Saved.Clone()),"Resave unchanged look");
        Outfits.Load(tmp);
        Require(!service.Check(1,App,Current,2,None).Available && service.Check(5,App,Current,2,None).NewCount==2,
            "Stock revision and manual companion discovery mixed");
        library.Import(Path.Combine(known,"v3.paw"));
        refresh();
        Require(PetLook.Original(0).Hat==HatType.Knit && Outfits.Saved[0].Equals(chosen),"Lost saved choice on v3");
        Reject(()=>library.Import(Path.Combine(known,"stock.slot-0.paw")));
        foreach(string f in Directory.GetFiles(library.Folder,"*.paw"))File.Delete(f);
        refresh();
        Require(PawCatalog.Current.Stock.Count==0 && PetLook.Original(0).Equals(baseCat) &&
            Outfits.Saved[0].Equals(chosen) && Outfits.Saved[256].Equals(baseFigure) &&
            AnimalBook.Get(16)==oldFox,"Restore original after removal");
        Outfits.Load(tmp);
        Require(Outfits.Saved[0].Equals(chosen),"Lost custom stock look after restart");
    }
    static int Main(string[] args)
    {
        if(args.Length!=1)throw new ArgumentException("Expected repository path.");
        string scratch=Path.Combine(Path.GetTempPath(),"PawCursor-UpdateCheck-"+Guid.NewGuid().ToString("N"));
        try
        {
            Reset(args[0],"ok");
            var library=new CompanionLibrary(Path.Combine(scratch,"Companions"));
            CheckFeeds(library);
            CheckInstaller(library,Path.Combine(scratch,"Cache"));
            CheckUpdates(library,scratch);
            CheckStock(scratch);
            Console.WriteLine("PASS "+assertions+" offline assertions for update consent, signatures, mirrors and atomic hot reload.");
            return 0;
        }
        finally
        {
            if(Directory.Exists(scratch))Directory.Delete(scratch,true);
        }
    }
}
#endif
