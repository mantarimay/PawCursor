using System;
using System.IO;
using System.Runtime.InteropServices;
using Pocket;
using PawLinux;

internal static unsafe class Program
{
    static Simulation scene;
    static readonly bool UseLibinput = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));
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
    [DllImport("PawLinux", EntryPoint="paw_run", CallingConvention=CallingConvention.Cdecl)]
    static extern int Launch(delegate* unmanaged<Tick*, DisplayFrame*, int> next, int tickSize,
                             int displaySize, int argc, nint* argv
#if PAW_PORTABLE
                             ,delegate* unmanaged<int,byte*,byte*,int,int> packs
                             ,delegate* unmanaged<int,int,int,int,byte*,int,int> update
#endif
                             );

    [UnmanagedCallersOnly]
    static int Next(Tick* request, DisplayFrame* result)
    {
        // Never let a managed exception cross the GTK event dispatch boundary.
        try
        {
            if (request == null || result == null) return -2;

            if (UseLibinput)
            {
                bool noPointer = request->Has(Tick.NoPointer);
                var (lx, ly) = LibinputTracker.GetInput(
                    (float)request->Width,
                    (float)request->Height,
                    !noPointer,
                    (float)request->X,
                    (float)request->Y,
                    out bool hasPointer,
                    out int pressedButtons,
                    out int heldButtons,
                    out int scroll,
                    out bool dragging);

                // Only overwrite X/Y when compositor did not supply a pointer position (identical to original behavior)
                if (noPointer && hasPointer)
                {
                    request->X = lx;
                    request->Y = ly;
                    request->Flags &= ~Tick.NoPointer;
                }
                request->Buttons |= pressedButtons;
                request->Scroll += scroll;
                int inputFlags = (heldButtons & 1) != 0 ? Tick.Held : 0;
                if (dragging) inputFlags |= Tick.Drag;
                request->Flags = (request->Flags & ~(Tick.Held | Tick.Drag)) | inputFlags;
                request->Flags &= ~Tick.Grab;
                if (dragging && request->Kind == 0 && request->Has(Tick.YarnEnabled) &&
                    !request->Has(Tick.Reduce))
                    request->Flags |= Tick.Grab;
            }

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
                Console.WriteLine("Linux engine: all coats, gallery entries, 30/60/120 Hz action, sound and Duo checks passed.");
                return 0;
            }
            if (args.Length==1 && args[0]=="--version")
            {
                Console.WriteLine("PawCursor 2.4.2");
                return 0;
            }
            if (!OperatingSystem.IsLinux()) return 2;
            scene = new Simulation();
#if PAW_PORTABLE
            packages=new NativeCompanions(Array.IndexOf(args,"--smoke-test")>=0,scene.CatalogChanged);
            UpdateBridge.Initialize(packages);
#endif
            var argv = new nint[args.Length + 2];
            try
            {
                string processPath = Environment.ProcessPath ?? "pawcursor";
                string executablePath = File.ResolveLinkTarget(processPath, true)?.FullName ?? processPath;
                argv[0] = Marshal.StringToCoTaskMemUTF8(executablePath);
                for (int i=0; i<args.Length; ++i)
                    argv[i+1] = Marshal.StringToCoTaskMemUTF8(args[i]);
                fixed (nint* ptr=argv)
                    return Launch(&Next,sizeof(Tick),sizeof(DisplayFrame),args.Length+1,ptr
#if PAW_PORTABLE
                    ,&CompanionCall,&UpdateBridge.Invoke
#endif
                    );
            }
            finally { foreach (var arg in argv) if (arg!=0) Marshal.FreeCoTaskMem(arg); }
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
