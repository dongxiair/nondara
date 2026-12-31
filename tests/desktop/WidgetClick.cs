using System;
using System.Collections;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using nondara;

// Windows integration test. Use the built application, a new store, the real
// Explorer layer, and mouse input restricted to this test's own widget.
internal static class WidgetClick
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd,StringBuilder text,int length);
    [DllImport("user32.dll")] static extern uint SendInput(uint count, Input[] events,int bytes);
    [StructLayout(LayoutKind.Sequential)]
    struct MouseData { public int x,y; public uint data,flags,time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)]
    struct Input
    {
        public uint type;
        public MouseData mouse;
        public Input(uint flags) { type=0; mouse=new MouseData {flags=flags}; }
    }

    static object Read(object obj,string name)
    {
        var field=obj.GetType().GetField(name,All);
        return field==null ? obj.GetType().GetProperty(name,All).GetValue(obj,null) : field.GetValue(obj);
    }

    static void Check(bool ok,string what)
    {
        if (!ok) throw new InvalidOperationException(what);
        Console.WriteLine("PASS "+what);
    }

    static void Pump(int ms)
    {
        var timer=System.Diagnostics.Stopwatch.StartNew();
        do { Application.DoEvents(); Thread.Sleep(4); } while (timer.ElapsedMilliseconds < ms);
    }

    static string Class(Point p)
    {
        var text=new StringBuilder(64);
        GetClassName(WindowFromPoint(p),text,text.Capacity);
        return text.ToString();
    }

    static string captureDirectory;
    static void Capture(Rectangle box, Form input, string name)
    {
        if (captureDirectory==null) return;
        for (int y=box.Top;y<box.Bottom;y+=12)
        for (int x=box.Left;x<box.Right;x+=12)
        {
            var p=new Point(x,y);
            if (input!=null && WindowFromPoint(p)==input.Handle) continue;
            var c=Class(p);
            if (c!="SysListView32" && c!="SHELLDLL_DefView" && c!="Progman" && c!="WorkerW")
                throw new InvalidOperationException("Another window covers the test region.");
        }
        Directory.CreateDirectory(captureDirectory);
        using (var image=new Bitmap(box.Width,box.Height))
        {
            using (var g=Graphics.FromImage(image)) g.CopyFromScreen(box.Location,Point.Empty,box.Size);
            image.Save(Path.Combine(captureDirectory,name+".png"),System.Drawing.Imaging.ImageFormat.Png);
        }
    }

    static Rectangle FreeSpace(Rectangle work)
    {
        for (int y=work.Top+60;y+360<work.Bottom;y+=115)
        for (int x=work.Right-420;x>work.Left+20;x-=132)
        {
            var box=new Rectangle(x,y,300,326);
            bool free=true;
            for (int j=10;j<box.Height && free;j+=36)
            for (int i=10;i<box.Width;i+=36)
            {
                string name=Class(new Point(x+i,y+j));
                if (name!="SysListView32" && name!="SHELLDLL_DefView" && name!="Progman" && name!="WorkerW")
                { free=false; break; }
            }
            if (free) return box;
        }
        throw new InvalidOperationException("No uncovered desktop space found on the second monitor.");
    }

    static void Click(Control surface, Point point)
    {
        Check(!surface.IsDisposed && surface.IsHandleCreated && surface.Visible &&
            Cursor.Position==point && Control.MouseButtons==MouseButtons.None &&
            WindowFromPoint(point)==surface.Handle, "target is the temporary task's input window");
        var events=new[] { new Input(2), new Input(4) };
        Check(SendInput(2,events,Marshal.SizeOf(typeof(Input)))==2,"Windows accepted mouse down and up");
    }

    static void Exercise(Form host,Store store,TaskItem task,Rectangle box,string mode)
    {
        var widgets=Read(host,"widgets");
        var windows=(IDictionary)Read(widgets,"windows");
        Pump(750);
        var widget=(Form)windows[task.Id];
        Check(widget!=null && widget.Visible,"real Explorer widget visible");
        var center=new Point(box.X+box.Width/2,box.Y+box.Height/2);
        var done=new Point(box.Right-18,box.Top+18);
        for (int i=0;i<40 && Read(widget,"input")==null;i++) Pump(100);
        var surface=(Form)Read(widget,"input");
        Console.WriteLine("layer={0} direct={1} rect={2} center={3} button={4}",
            Read(widgets,"LayerAvailable"),Read(widgets,"DirectInputAvailable"),Read(widget,"DropBounds"),Class(center),Class(done));
        Check(surface!=null && surface.Visible && surface.RectangleToScreen(surface.ClientRectangle)==box,
            "input matches the visible desktop widget");
        Check(WindowFromPoint(center)==surface.Handle && WindowFromPoint(done)==surface.Handle,
            "the dial and the checkmark belong to this instance");
        int downs=0,ups=0;
        surface.MouseDown+=delegate { downs++; };
        surface.MouseUp+=delegate { ups++; };
        DateTime due=store.Data.Tasks.Single(t=>t.Id==task.Id).DueUtc;
        var old=Cursor.Position;
        Point last=old;
        try
        {
            Check(Control.MouseButtons==MouseButtons.None,"no other drag");
            if (mode=="direct") Cursor.Position=last=done;
            else
            {
                Cursor.Position=last=center;
                Pump(355);
                for (int i=1;i<=12;i++)
                {
                    if (Cursor.Position!=last || Control.MouseButtons!=MouseButtons.None)
                        throw new InvalidOperationException("Pointer moved by another source");
                    Cursor.Position=last=new Point(center.X+(done.X-center.X)*i/12,center.Y+(done.Y-center.Y)*i/12);
                    Pump(12);
                }
            }
            Pump(mode=="direct" ? 20 : 260);
            Console.WriteLine("hover="+Read(widget,"hovering")+" alpha="+Read(Read(widget,"actions"),"Value")+" hit="+Class(done));
            Capture(box,surface,"1-before");
            Click(surface,done);
            Pump(300);
        }
        finally { if (Cursor.Position==last && Control.MouseButtons==MouseButtons.None) Cursor.Position=old; }
        Pump(950);
        Check(downs==1 && ups==1,"one physical down/up pair received by the test widget");
        bool completed=store.Data.Tasks.Single(t=>t.Id==task.Id).CompletedUtc.HasValue;
        Console.WriteLine("down={0} up={1} archived={2} disposed={3} inputDisposed={4} windows={5}",
            downs,ups,completed,widget.IsDisposed,surface.IsDisposed,windows.Count);
        Check(completed,"in-memory completion");
        Check(widget.IsDisposed && surface.IsDisposed && !windows.Contains(task.Id),"widget and input removed");
        Capture(box,null,"2-completed");
        var saved=new Store(store.DirectoryPath).Data;
        var original=saved.Tasks.Single(t=>t.Id==task.Id);
        Check(original.CompletedUtc.HasValue && original.DueUtc==due,
            "archive persisted with the original deadline after reopening storage");
        if (task.Type!="repeat")
        {
            Check(saved.Tasks.Count==1 && windows.Count==0,"one-off task did not create another widget");
            return;
        }
        var next=saved.Tasks.Single(t=>t.Id!=task.Id);
        Check(next.SeriesId==task.Id && next.Sequence==1 && next.StartUtc==original.StartUtc.AddDays(1) && next.DueUtc==due.AddDays(1) &&
            !next.CompletedUtc.HasValue && next.Desktop,"one new uncompleted occurrence for the next day");
        Console.WriteLine("checked at {0:HH:mm:ss.fff} next start {1:HH:mm:ss.fff}",original.CompletedUtc.Value.ToLocalTime(),next.StartUtc.ToLocalTime());
        Console.WriteLine("successor: same title={0} starts later={1} visible now={2} due change={3}h",
            next.Title==task.Title,next.StartUtc>DateTime.UtcNow,windows.Contains(next.Id),(next.DueUtc-due).TotalHours);
        Check(next.StartUtc>DateTime.UtcNow && !windows.Contains(next.Id),
            "future occurrence does not immediately replace the checked widget");
        Check(saved.Placements.ContainsKey(next.Id) && saved.Placements[next.Id].Monitor==saved.Placements[task.Id].Monitor,
            "next occurrence keeps its display");
    }

    static void Reopen(Form host, Store store, Rectangle box)
    {
        var windows=(IDictionary)Read(Read(host,"widgets"),"windows");
        var next=store.Data.Tasks.Single(t=>!t.CompletedUtc.HasValue);
        Pump(400);
        Check(DateTime.UtcNow<next.StartUtc && windows.Count==0,"fresh manager respects the scheduled start");
        var cutoff=next.StartUtc.AddSeconds(3);
        while (!windows.Contains(next.Id) && DateTime.UtcNow<cutoff) Pump(60);
        var successor=(Form)windows[next.Id];
        Console.WriteLine("observed at {0:HH:mm:ss.fff}",DateTime.Now);
        Check(DateTime.UtcNow>=next.StartUtc && successor!=null && successor.Visible &&
            (Rectangle)Read(successor,"DropBounds")==box,"next occurrence appears at its start on the same display");
        Pump(550);
        var input=(Form)Read(successor,"input");
        Check(input!=null && input.Visible && WindowFromPoint(new Point(box.Right-18,box.Top+18))==input.Handle,
            "new checkmark is available at the original location");
        Capture(box,input,"3-started");
    }

    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Exception failure=null;
        Application.ThreadException+=(s,e)=>{failure=e.Exception; Console.WriteLine("UI EXCEPTION "+e.Exception);};
        string root=Path.Combine(Path.GetTempPath(),"nondara-WidgetClick-"+Guid.NewGuid().ToString("N"));
        try
        {
            if (args.Length>1) captureDirectory=args[1];
            var screen=Screen.AllScreens.First(s=>!s.Primary && s.DeviceName.EndsWith("DISPLAY2"));
            var box=FreeSpace(screen.WorkingArea);
            Console.WriteLine(screen.DeviceName+" "+box+" "+typeof(Store).Assembly.FullName);
            var store=new Store(root);
            var now=new DateTime(DateTime.UtcNow.Ticks / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond, DateTimeKind.Utc);
            var task=new TaskItem {Title="临时测试", Desktop=true, Mute=true, DueUtc=now.AddDays(10)};
            if (args[0]=="daily")
            {
                task.Type="repeat";
                task.Repeat="daily";
                task.StartUtc=now.AddDays(-1).AddSeconds(10);
                task.DueUtc=now.AddSeconds(8);
            }
            var work=screen.WorkingArea;
            bool open=args[0]=="normal" && box.Left>work.Left+1200;
            store.Change(d=>{
                d.PetVisible=open; d.PetLocked=true; d.PetX=work.Left+80; d.PetY=work.Bottom-260; d.AutoBackup=false;
                d.Tasks.Add(task);
                d.Placements[task.Id]=new WidgetPlacement{X=box.X,Y=box.Y,Width=box.Width,Height=box.Height,Monitor=screen.DeviceName};
            });
            for (int launch=0;launch<(args[0]=="daily"?2:1);launch++)
            using(var activation=new EventWaitHandle(false,EventResetMode.AutoReset))
            using(var host=(Form)Activator.CreateInstance(typeof(Store).Assembly.GetType("nondara.MainWindow"),All,null,
                new object[]{store,activation,false,false},null))
            {
                host.StartPosition=FormStartPosition.Manual;
                host.Bounds=new Rectangle(work.Left+20,work.Top+20,1130,Math.Min(820,work.Height-50));
                host.GetType().GetProperty("StartInTray",All).SetValue(host,!open,null);
                host.GetType().GetProperty("SkipStartup",All).SetValue(host,true,null);
                Console.WriteLine("manager and companion visible: "+open);
                host.Shown+=delegate
                {
                    host.BeginInvoke(new Action(delegate
                    {
                        try
                        {
                            if (launch==0) Exercise(host,store,task,box,args[0]);
                            else Reopen(host,store,box);
                        }
                        catch(Exception ex) { failure=ex; }
                        finally { host.GetType().GetMethod("ExitImmediately",All).Invoke(host,null); }
                    }));
                };
                Application.Run(host);
                if (failure!=null) throw failure;
                if (args[0]=="daily" && launch==0) store=new Store(root);
            }
            return 0;
        }
        catch(Exception ex) { Console.WriteLine("FAIL "+ex); return 1; }
        finally { if (Directory.Exists(root)) Directory.Delete(root,true); }
    }
}
