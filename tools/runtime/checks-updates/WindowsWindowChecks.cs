#if PAW_PACKS && PAW_TEST_WIRE && !NET
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;

// Compile with /main:WindowsWindowChecks and the offline UpdateChecks wire.
// Pass the repository root, then optionally a directory for UI snapshots.
internal static class WindowsWindowChecks
{
    [STAThread] static int Main(string[] args)
    {
        if(args.Length<1 || args.Length>2)return 2;
        string repo=Path.GetFullPath(args[0]);
        string images=args.Length>1?Path.GetFullPath(args[1]):null;
        string temp=Path.GetFullPath(Path.GetTempPath());
        string root=Path.Combine(temp,"PawCursor-UpdateUI-"+Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            if(images!=null)Directory.CreateDirectory(images);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            DesktopCat.CheckUpdateWindows(repo,root,images);
            Console.WriteLine("Windows update UI passed offline.");
            return 0;
        }
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
        finally
        {
            if(Directory.Exists(root) && String.Equals(Path.GetDirectoryName(root),
                temp.TrimEnd(Path.DirectorySeparatorChar),StringComparison.OrdinalIgnoreCase))
                Directory.Delete(root,true);
        }
    }
}

partial class DesktopCat
{
    internal static void CheckUpdateWindows(string repo,string root,string images)
    {
        foreach(Cursor c in new[]{Cursors.Arrow,Cursors.Default,Cursors.Hand,Cursors.WaitCursor,Cursors.AppStarting})
            if(!OrdinaryCursor(c.Handle))throw new InvalidOperationException("ordinary Windows pointer was hidden");
        foreach(Cursor c in new[]{Cursors.IBeam,Cursors.SizeAll,Cursors.SizeNWSE,Cursors.SizeNS,Cursors.Cross})
            if(OrdinaryCursor(c.Handle))throw new InvalidOperationException("precision pointer was exposed");
        if(OrdinaryCursor(IntPtr.Zero))throw new InvalidOperationException("invisible pointer");
        library=new CompanionLibrary(Path.Combine(root,"Companions"));
        using(var quit=new EventWaitHandle(false,EventResetMode.AutoReset))
        using(var open=new EventWaitHandle(false,EventResetMode.AutoReset))
        using(var host=new DesktopCat(quit,open,true))
        {
            // Run a real STA loop so asynchronous completions return to the UI.
            Exception failure=null;
            EventHandler start=null;
            start=delegate{
                Application.Idle-=start;
                try{UpdateWindow.TestWindows(host,repo,root,images);}
                catch(Exception e){failure=e;}
                finally{Application.ExitThread();}
            };
            Application.Idle+=start;
            Application.Run();
            if(failure!=null)throw new InvalidOperationException("Windows update UI failed",failure);
        }
    }

    sealed partial class UpdateWindow
    {
        static void Check(bool condition,string message)
        {
            if(!condition)throw new InvalidOperationException(message);
        }
        static void Until(Func<bool> done)
        {
            var elapsed=Stopwatch.StartNew();
            do
            {
                Application.DoEvents();
                if(elapsed.ElapsedMilliseconds>15000)throw new TimeoutException("Update UI did not settle.");
                Thread.Sleep(3);
            }while(!done());
        }
        static UpdateWindow OpenOffline(DesktopCat host,string repo,string scenario,bool packs)
        {
            UpdateChecks.Reset(repo,scenario);
            var window=new UpdateWindow(host,packs){
                Opacity=0,ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,
                Location=new Point(-31000,-31000)
            };
            window.Show();
            Until(()=>UpdateChecks.Requests>0 && (scenario=="delay" || window.running==null));
            Check(UpdateChecks.Downloads==0,"Check downloaded without approval");
            return window;
        }
        void Snapshot(string folder,string name)
        {
            foreach(int dpi in new[]{96,120,144,192})
            {
                SetDpi(dpi);
                Check(heading.Height>=heading.Font.Height && TextRenderer.MeasureText(heading.Text,heading.Font).Width<=heading.Width,"Clipped heading");
                Check(!action.Visible || (action.Left>=Px(18) && action.Right<dismiss.Left &&
                    TextRenderer.MeasureText(action.Text,action.Font).Width+Px(8)<=action.Width),"Clipped primary button");
                Check(dismiss.Right<ClientSize.Width && dismiss.Bottom<ClientSize.Height &&
                    TextRenderer.MeasureText(dismiss.Text,dismiss.Font).Width+Px(8)<=dismiss.Width,"Clipped secondary button");
                Check(hint.Bottom<=dismiss.Top && card.Bottom<=hint.Top,"Overlapping update details");
                if(folder==null)continue;
                foreach(bool dark in new[]{false,true})
                {
                    ApplyTheme(dark);
                    using(var image=new Bitmap(Width,Height))
                    {
                        DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));
                        string suffix=(dark?"-dark-":"-light-")+(dpi*100/96);
                        image.Save(Path.Combine(folder,name+suffix+".png"),ImageFormat.Png);
                    }
                }
            }
            SetDpi(96);
            ApplyTheme(host.studio.UpdateDark);
        }
        internal static void TestWindows(DesktopCat host,string repo,string root,string images)
        {
            host.ConnectUpdates();
            Check(host.updates==null && host.updateDelay==null,"Test host started automatic updates");
            host.updates=new UpdatePreferences(root);
            host.updateDelay=new System.Windows.Forms.Timer();
            host.ChangeUpdates(true,UpdateFeed.Gitee);
            Check(host.updateDelay.Interval>=30000 && host.updateDelay.Enabled,"Startup was not deferred");
            UpdateChecks.Reset(repo,"ok");
            host.DailyCheck(null,EventArgs.Empty);
            Until(()=>host.automaticCheck==null);
            int requests=UpdateChecks.Requests;
            host.DailyCheck(null,EventArgs.Empty);
            Check(requests>0 && requests==UpdateChecks.Requests && UpdateChecks.Downloads==0,"Daily check repeated");
            var saved=new UpdatePreferences(root);
            Check(saved.Preferred==UpdateFeed.Gitee && !saved.Due(DateTime.UtcNow)
                && saved.Due(DateTime.UtcNow.AddDays(1)),"Daily preference not persisted");
            host.ChangeUpdates(false,UpdateFeed.GitHub);
            Check(!host.updateDelay.Enabled && new UpdatePreferences(root).Preferred==UpdateFeed.GitHub,"Disable or source switch failed");
            host.ChangeUpdates(false,UpdateFeed.Gitee);
            host.lang=2;
            using(var w=OpenOffline(host,repo,"ok",false))
                Check(!w.action.Visible && w.heading.Text.Contains("up to date"),"Current app was offered an installer");
            using(var w=OpenOffline(host,repo,"fallback",false))
                Check(w.source.Text.Contains("GitHub"),"Actual mirror was not displayed");
            using(var w=OpenOffline(host,repo,"offline",false))
                Check(w.next==Step.Check && w.action.Visible && w.hint.Text.Length>0,"Missing retry after failure");
            using(var w=OpenOffline(host,repo,"delay",false))
            {
                w.dismiss.PerformClick();
                Until(()=>w.running==null);
                Check(w.heading.Text=="Cancelled" && w.action.Enabled,"Cancellation did not restore controls");
            }
            using(var w=OpenOffline(host,repo,"app",false))
            {
                Check(w.next==Step.Download && w.heading.Text.Contains(w.offer.Version),"Installer preview missing");
                w.Snapshot(images,"app-offer");
                w.action.PerformClick();
                Until(()=>w.running==null);
                Check(w.next==Step.Install && UpdateChecks.Downloads>0 && File.Exists(w.installer),"MSI not staged");
                var command=InstallerCommand(host.updates.CacheRoot,w.installer);
                Check(command.FileName==Path.Combine(Environment.SystemDirectory,"msiexec.exe")
                    && !command.UseShellExecute && command.Arguments=="/i \""+w.installer+"\"","Expected interactive /i only");
                w.Snapshot(images,"app-ready"); // Never open Windows Installer.
            }
            using(var w=OpenOffline(host,repo,"tamper",true))
            {
                Check(w.next==Step.Download,"Missing companion offer");
                w.action.PerformClick();
                Until(()=>w.running==null);
                Check(w.next==Step.Check && library.Scan().Extras.Length==0,"Damaged payload was installed");
            }
            for(host.lang=0;host.lang<3;host.lang++)
            using(var w=OpenOffline(host,repo,"ok",true))
            {
                var item=w.offer;
                Check(w.next==Step.Download && item.NewCount>0 && w.details.Lines.Length==item.Count,"Incomplete list");
                foreach(var pack in item.Packs)
                    Check(w.details.Text.Contains(host.lang<2?pack.Chinese:pack.English),"Missing localized name");
                Check(w.source.Text.Contains("Gitee") && w.source.Text.Contains(SizeText(item.Bytes)),"Missing source or size");
                w.Snapshot(images,"companions-"+host.lang);
                if(host.lang!=2)continue;
                w.action.PerformClick();
                Until(()=>w.running==null);
                Check(UpdateChecks.Downloads>=item.Count && library.Scan().Extras.Length==item.Count &&
                    host.packDelay.Enabled,"Approved companions did not schedule a live refresh");
            }
        }
    }
}
#endif
