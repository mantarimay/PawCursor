using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// Each private PawCursor.exe keeps its own probing path, resources and static
// fields. Calls across domains remain synchronous on the same STA thread.
public sealed class StudioBaseline : MarshalByRefObject
{
    const BindingFlags Static=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static;
    const BindingFlags Instance=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
    static readonly string[] Languages={"zh-CN","zh-TW","en","ja","ko"};
    static readonly string[] Families={"fox","birds","hamster","mustelid"};

    static void Check(bool condition,string message)
    {
        if(!condition)throw new InvalidDataException(message);
    }
    static void Verify(Assembly binary,bool reference)
    {
        var cat=binary.GetType("Cat",true);
        if(reference)
        {
            Check(binary.GetName().Version==new Version(2,3,0,0) && binary.GetType("PawCatalog")==null,
                "Expected the v2.3.0 Windows release.");
            Check((int)cat.GetField("CoatCount",Static).GetRawConstantValue()==89,
                "Expected all 89 original animal presets.");
            return;
        }
        binary.GetType("PawCatalog",true);
        binary.GetType("MediaStore",true).GetMethod("VerifyAll",Static).Invoke(null,null);
        var rust=binary.GetType("Cat+RasterNative",true);
        Check(rust.GetField("Active",Static).GetValue(null)!=null,
            "Rust rasterizer is unavailable. The managed fallback is not a valid comparison.");
        Check((int)cat.GetProperty("CoatCount",Static).GetValue(null,null)==89,
            "This baseline requires a clean catalog.");
    }
    static int GroupIndex(Array groups,string code)
    {
        for(int i=0;i<groups.Length;i++)
        {
            object group=groups.GetValue(i);
            if((string)group.GetType().GetField("Code",Instance).GetValue(group)==code)return i;
        }
        throw new InvalidDataException("Missing Studio family "+code);
    }
    static void Save(object result,string prefix,string family,float scale)
    {
        using(var bitmap=(Bitmap)result)
        {
            Check(bitmap.Width==(int)Math.Ceiling(984*scale) && bitmap.Height==(int)Math.Ceiling(650*scale),
                "Wrong canvas dimensions for "+prefix+family);
            if(prefix!=null)bitmap.Save(prefix+family+".png",ImageFormat.Png);
        }
    }
    Assembly binary;
    public void Load(bool reference)
    {
        string file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"PawCursor.exe");
        binary=Assembly.LoadFrom(file);
        Check(String.Equals(binary.Location,file,StringComparison.OrdinalIgnoreCase),"Incorrect binary "+file);
        Verify(binary,reference);
    }
    public void Capture(int suite,bool record)
    {
        Type window=binary.GetType("StudioWindow",true);
        Type state=binary.GetType("StudioWindow+State",true);
        Type roster=binary.GetType("Roster",true);
        var groups=(Array)binary.GetType("AnimalBook",true).GetProperty("Groups",Static).GetValue(null,null);
        MethodInfo snapshot=window.GetMethod("Snapshot",Instance);
        MethodInfo open=window.GetMethod("OpenSpecies",Instance);
        MethodInfo frame=window.GetMethod("Frame",Instance);
        MethodInfo back=window.GetMethod("ShowSpecies",Instance);
        int language=suite/2;
        bool dark=(suite%2)==1;
        float scale=dark?1.25f:1f;
        string folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"frames");
        if(record)Directory.CreateDirectory(folder);
        string prefix=record?Path.Combine(folder,Languages[language]+(dark?"-dark125-":"-light100-")):null;
        using(var app=(Form)Activator.CreateInstance(window,true))
        {
            object settings=Activator.CreateInstance(state,true);
            state.GetField("Book",Instance).SetValue(settings,Activator.CreateInstance(roster,true));
            state.GetField("Size",Instance).SetValue(settings,1);
            state.GetField("Lang",Instance).SetValue(settings,language);
            state.GetField("Dpi",Instance).SetValue(settings,scale);
            state.GetField("ArtReady",Instance).SetValue(settings,true);
            Save(snapshot.Invoke(app,new object[]{settings,0,dark}),prefix,"friends",scale);
            foreach(string family in Families)
            {
                open.Invoke(app,new object[]{GroupIndex(groups,family)});
                Save(frame.Invoke(app,new object[]{scale,dark}),prefix,family,scale);
                back.Invoke(app,null);
            }
        }
    }

    static StudioBaseline Mount(string folder,bool reference)
    {
        string role=reference?"reference":"runtime";
        var setup=new AppDomainSetup { ApplicationBase=Path.GetFullPath(folder) };
        var domain=AppDomain.CreateDomain(role,null,setup);
        var type=typeof(StudioBaseline);
        var capture=(StudioBaseline)domain.CreateInstanceFromAndUnwrap(type.Assembly.Location,type.FullName);
        capture.Load(reference);
        return capture;
    }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            Check(args.Length==3,"Expected reference and runtime directories and a locale/scale index.");
            int suite=int.Parse(args[2]);
            Check(suite>=0 && suite<Languages.Length*2,"Unknown locale/scale index.");
            var original=Mount(args[0],true);
            var runtime=Mount(args[1],false);
            // Warm both sets of fonts and all five pages before recording.
            // Each pass has a fresh form, settings and roster. Only the final
            // pass writes files, with no retries or changes to the bitmaps.
            original.Capture(suite,false);
            runtime.Capture(suite,false);
            original.Capture(suite,true);
            runtime.Capture(suite,true);
            return 0;
        }
        catch(Exception error)
        {
            Console.Error.WriteLine(error.GetBaseException());
            return 1;
        }
    }
}
