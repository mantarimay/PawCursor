using System;
using System.IO;
using System.Runtime.InteropServices;
using Pocket;
using PawLinux;

internal static unsafe class Program
{
    static Simulation scene;
    static readonly bool UseLibinput = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));

    [DllImport("PawLinux", EntryPoint="paw_run", CallingConvention=CallingConvention.Cdecl)]
    static extern int Launch(delegate* unmanaged<Tick*, DisplayFrame*, int> next, int tickSize,
                             int displaySize, int argc, nint* argv);

    [UnmanagedCallersOnly]
    static int Next(Tick* request, DisplayFrame* result)
    {
        // Never let a managed exception cross the GTK event dispatch boundary.
        try
        {
            if (request == null || result == null) return -2;

            if (UseLibinput && request->Has(Tick.NoPointer))
            {
                var (lx, ly) = LibinputTracker.GetInput((float)request->Width, (float)request->Height,
                    out bool hasPointer, out int pressedButtons, out int heldButtons, out int scroll, out bool dragging);
                if (hasPointer)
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
                Console.WriteLine("PawCursor 2.3.0");
                return 0;
            }
            if (!OperatingSystem.IsLinux()) return 2;
            scene = new Simulation();
            var argv = new nint[args.Length + 2];
            try
            {
                argv[0] = Marshal.StringToCoTaskMemUTF8(Environment.ProcessPath ?? "pawcursor");
                for (int i=0; i<args.Length; ++i)
                    argv[i+1] = Marshal.StringToCoTaskMemUTF8(args[i]);
                fixed (nint* ptr=argv)
                    return Launch(&Next,sizeof(Tick),sizeof(DisplayFrame),args.Length+1,ptr);
            }
            finally { foreach (var arg in argv) if (arg!=0) Marshal.FreeCoTaskMem(arg); }
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { scene?.Dispose(); Art.Release(); Shelf.Release(); }
    }
}
