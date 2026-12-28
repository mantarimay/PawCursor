using System;
using System.Drawing;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// Exercise the actual Studio paint, draft, show and hide path offscreen. No
// installation, audio, cursor hooks, settings, network, or working-set trim.
static class MemoryBench
{
    [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr process,int kind);
    [DllImport("psapi.dll",SetLastError=true)]
    static extern bool QueryWorkingSet(IntPtr process,IntPtr info,int size);
    static readonly Process process=Process.GetCurrentProcess();
    static IntPtr info;
    const int Capacity=4*1024*1024;
    static unsafe long PrivatePages()
    {
        if(!QueryWorkingSet(process.Handle,info,Capacity))return -1;
        long* pages=(long*)info;
        long n=0;
        for(int i=1;i<=pages[0];i++)if((pages[i]&0x100)==0)n++;
        return n*Environment.SystemPageSize;
    }
    internal static void Measure(string moment,int index,double ms,long duringOpen=0)
    {
        long committed=GC.GetTotalMemory(false);
        var bytes=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
        process.Refresh();
        Console.WriteLine(String.Format(CultureInfo.InvariantCulture,
            "{0},{1},{2:F2},{3:F2},{4:F2},{5:F2},{6:F2},{7:F2},{8},{9},{10},{11},{12:F3},{13}",
            moment,index,PrivatePages()/1048576d,process.WorkingSet64/1048576d,
            process.PrivateMemorySize64/1048576d,committed/1048576d,bytes/1048576d,process.PeakWorkingSet64/1048576d,
            GetGuiResources(process.Handle,0),GetGuiResources(process.Handle,1),
            GC.CollectionCount(2),process.Threads.Count,ms,duringOpen));
    }
    [STAThread] static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        AppDomain.MonitoringIsEnabled=true;
        info=Marshal.AllocHGlobal(Capacity);
        try{
            Console.WriteLine("phase,cycle,private_working_MiB,working_MiB,commit_MiB,managed_MiB,allocated_MiB,peak_working_MiB,gdi,user,GC2,threads,open_ms,open_bytes");
            int loops=args.Length>0?int.Parse(args[0]):40;
            float dpi=args.Length>1?float.Parse(args[1],CultureInfo.InvariantCulture):1f;
            string mode=args.Length>2?args[2]:"same";
            DesktopCat.MemorySeries(loops,dpi,mode);
        }finally{Marshal.FreeHGlobal(info);}
        return 0;
    }
    internal static void Rest(int ms){
        var w=Stopwatch.StartNew();
        do{Application.DoEvents();Thread.Sleep(3);}while(w.ElapsedMilliseconds<ms);
    }
}
partial class DesktopCat
{
    internal static void MemorySeries(int loops,float deviceScale,string mode)
    {
        using(var a=new EventWaitHandle(false,EventResetMode.AutoReset))
        using(var b=new EventWaitHandle(false,EventResetMode.AutoReset))
        using(var host=new DesktopCat(a,b,true))
        {
            host.Shown-=host.Start;
            host.area=new Rectangle(0,0,1920,1080);
            host.dpi=deviceScale;
            host.lang=0;
            host.started=true;
            host.SelectRole(Partner.New(0,0));
            host.CreateSurface();
            host.effects.SetVolume(35);
            host.effects.PartnerStep(0,"idle",1,0,false,"");
            for(int n=0;n<100;n++)
                host.PaintCat(540,480,host.dpi*host.scale,0,Moves.Sit(n*.016,false),n*.016);
            MemoryBench.Measure("desktop",0,0);
            for(int cycle=1;cycle<=loops;cycle++)
            {
                long start=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
                var tick=Stopwatch.StartNew();
                host.studio.MemoryOpen(host.BuildStudioState(deviceScale),mode,cycle);
                double open=tick.Elapsed.TotalMilliseconds;
                long allocation=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize-start;
                MemoryBench.Measure("studio",cycle,open,allocation);
                host.studio.HidePanel();
                for(int n=0;n<6;n++)
                    host.PaintCat(540,480,host.dpi*host.scale,0,Moves.Sit(n*.02,false),n*.02);
                MemoryBench.Rest(mode=="slow"?1500:85);
                MemoryBench.Measure("closed",cycle,open);
            }
            MemoryBench.Rest(1000);
            MemoryBench.Measure("one_second",loops,0);
            MemoryBench.Rest(2200);
            MemoryBench.Measure("idle",loops,0);
            // Last line is a retained-object diagnostic and is NEVER a reported
            // user-facing result. There is no explicit collection in the app.
            GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
            MemoryBench.Measure("diagnostic_gc",loops,0);
        }
    }
}
sealed partial class StudioWindow
{
    protected override bool ShowWithoutActivation {get{return true;}}
    internal void MemoryOpen(State state,string mode,int cycle)
    {
        BeginDraft(state);
        if(mode=="alternate"){
            int k=cycle%4;
            if(k!=0)SelectFamily(k);
        }
        dpi=state.Dpi;
        TopMost=ShowInTaskbar=false;Opacity=0;
        StartPosition=FormStartPosition.Manual;
        Bounds=new Rectangle(-30000,-30000,(int)Math.Ceiling(LogicalW*dpi),(int)Math.Ceiling(LogicalH*dpi));
        // Let each production painter acquire its own stage/portrait buffers.
        stageReset=true;
        StepPreview(.016);
        lastTick=watch.Elapsed.TotalSeconds;
        ApplyDwmFrame();
        if(!Visible)Show();
        stageTimer.Start();
        Invalidate();
        Refresh();
        MemoryBench.Rest(32);
    }
}
