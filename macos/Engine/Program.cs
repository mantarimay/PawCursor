using System;
using System.IO;
using System.Runtime.InteropServices;
using Pocket;

internal static unsafe class Program
{
    static Simulation scene;
#if PAW_PORTABLE
    static NativeCompanions packages;
    [UnmanagedCallersOnly]
    static int CompanionCall(int op,byte* path,byte* result,int capacity)
    {
        try{return packages==null?-1:packages.Call(op,path,result,capacity);}
        catch(Exception e){
            Console.Error.WriteLine("Companion operation "+op+" failed: "+e.GetType().Name);
            if(result!=null && capacity>0)*result=0;
            return -1;
        }
    }
#endif
    [DllImport("PawApp", EntryPoint="PawLaunch", CallingConvention=CallingConvention.Cdecl)]
    static extern int Launch(delegate* unmanaged<Tick*, DisplayFrame*, int> next, int tickSize,
                             int displaySize, int smoke
#if PAW_PORTABLE
                             ,delegate* unmanaged<int,byte*,byte*,int,int> packs
                             ,delegate* unmanaged<int,int,int,int,byte*,int,int> update
#endif
                             );

    [UnmanagedCallersOnly]
    static int Next(Tick* request, DisplayFrame* result)
    {
        // Never let a managed exception cross the AppKit event dispatch boundary.
        try
        {
            if (request == null || result == null) return -2;
            scene.Advance(*request);
            *result = scene.Render(*request);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return -1;
        }
    }
    static int Main(string[] args)
    {
        try
        {
#if PAW_PORTABLE
            if(args.Length==2 && args[0]=="--check-packs")
            {
                NativeCompanions.Verify(args[1]);
                return 0;
            }
#endif
            if (args.Length == 2 && args[0] == "--export-resources")
            {
                Catalog.Write(args[1]);
                return 0;
            }
            if (args.Length == 1 && args[0] is "--self-test" or "--stress-test")
            {
                Locale.VerifyAll(Cat.CoatCount, 12);
                MotionChecks.Verify();
                FusionChecks.Verify();
                MacChecks.Verify(args[0] == "--stress-test");
                Console.WriteLine("All coats, gallery entries, 30/60/120 Hz action, sound and Duo checks passed.");
                return 0;
            }
            if (!OperatingSystem.IsMacOS()) return 2;
            scene = new Simulation();
#if PAW_PORTABLE
            packages=new NativeCompanions(Array.IndexOf(args,"--smoke-test")>=0,scene.CatalogChanged);
            UpdateBridge.Initialize(packages);
#endif
            return Launch(&Next, sizeof(Tick), sizeof(DisplayFrame),
                Array.IndexOf(args, "--smoke-test") >= 0 ? 1 : 0
#if PAW_PORTABLE
                    ,&CompanionCall,&UpdateBridge.Invoke
#endif
                    );
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally {
#if PAW_PORTABLE
            UpdateBridge.Shutdown();
            packages?.Dispose();
#endif
            scene?.Dispose(); Art.Release(); Shelf.Release();
        }
    }
}
