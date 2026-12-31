using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// Exercise the shipped assembly, including the native window manager and DPI
// manifest. The window and cat use an isolated demo store on the other display.
internal static class SecondDisplay
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int Style(IntPtr window,int index);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("dwmapi.dll")] static extern int DwmFlush();
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,int flags);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,int relation);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll",EntryPoint="SendMessageW")]
    static extern IntPtr MenuInput(IntPtr window,int message,IntPtr flags,IntPtr point);
    [DllImport("user32.dll")] static extern uint MsgWaitForMultipleObjectsEx(uint count,IntPtr handles,
        uint timeout,uint wakeMask,uint flags);
    static string WindowName(IntPtr h)
    {
        return h==host.Handle?"manager":h==desk.Handle?"backdrop":h==pet.Handle?"cat":h==IntPtr.Zero?"none":"other";
    }
    static string output;
    static Rectangle work;
    static Form host, pet, desk;
    static int faults;
    static object Read(object o,string key)
    {
        var f = o.GetType().GetField(key,All);
        return f != null ? f.GetValue(o) : o.GetType().GetProperty(key,All).GetValue(o,null);
    }
    static object Call(object o,string name,params object[] args)
    {
        return o.GetType().GetMethod(name,All).Invoke(o,args);
    }
    static void Pump(int ms)
    {
        var clock=System.Diagnostics.Stopwatch.StartNew();
        do { Application.DoEvents(); Thread.Sleep(6); } while (clock.ElapsedMilliseconds<ms);
    }
    static void Assert(bool success,string name)
    {
        Console.WriteLine((success?"PASS ":"FAIL ")+name);
        if (!success) faults++;
    }
    static bool Hit()
    {
        if (pet==null || pet.IsDisposed || !pet.Visible || !pet.IsHandleCreated) return false;
        return WindowFromPoint(new Point(pet.Left+pet.Width/2,pet.Top+pet.Height*7/10))==pet.Handle;
    }
    static void Status(string stage)
    {
        if (pet==null || pet.IsDisposed) { Console.WriteLine(stage+" no pet"); return; }
        Console.WriteLine("{0} manager={1} bounds={2} visible={3} native={4} hit={5} perched={6} wait={7} jump={8} error={9} home={10} ex={11:X}",
            stage,host.Visible,pet.Bounds,pet.Visible,pet.IsHandleCreated&&IsWindowVisible(pet.Handle),Hit(),
            Read(pet,"InSidebar"),Read(pet,"WaitingForIntro"),Read(pet,"Entering"),Read(pet,"Faulted"),Read(pet,"Position"),
            pet.IsHandleCreated?Style(pet.Handle,-20):0);
        if (!Hit() && !((bool)Read(pet,"Entering")) && pet.IsHandleCreated)
        {
            var top=GetAncestor(WindowFromPoint(new Point(pet.Left+pet.Width/2,pet.Top+pet.Height*7/10)),2);
            Console.WriteLine("at cat="+WindowName(top)+" owner="+WindowName(GetWindow(pet.Handle,4))+" above="+WindowName(GetWindow(pet.Handle,3))+
                " active="+WindowName(GetForegroundWindow())+" canNotify="+Call(pet,"CanNotify")+" state="+pet.WindowState+" frames="+Read(pet,"Playing"));
        }
    }
    static void Shot(string stage, params ToolStripDropDown[] menus)
    {
        // Only record the test surface on DISPLAY2. Skip if another application
        // has taken the foreground or the backing window has been covered.
        if (!desk.Visible || desk.Bounds!=work || (Form.ActiveForm!=null && Form.ActiveForm!=desk && Form.ActiveForm!=host && Form.ActiveForm!=pet)) return;
        if (WindowFromPoint(new Point(work.Left+2,work.Top+2))!=desk.Handle && host.WindowState!=FormWindowState.Maximized) return;
        // A restored manager may have an unrelated window between itself
        // and the test backdrop. Never record that backdrop if it is covered.
        for (int y=work.Top+32; y<work.Bottom; y+=64)
        for (int x=work.Left+32; x<work.Right; x+=64)
        {
            var root=GetAncestor(WindowFromPoint(new Point(x,y)),2);
            if (root!=desk.Handle && root!=host.Handle && root!=pet.Handle && !menus.Any(m=>m.Visible && m.Handle==root)) return;
        }
        DwmFlush();
        using(var bitmap = new Bitmap(work.Width,work.Height))
        using(var g=Graphics.FromImage(bitmap))
        {
            g.CopyFromScreen(work.Location,Point.Empty,work.Size);
            int width = Math.Min(work.Width,1080);
            using(var small = new Bitmap(width,(int)(width*(double)work.Height/work.Width)))
            using(var view=Graphics.FromImage(small))
            {
                view.InterpolationMode=InterpolationMode.HighQualityBicubic;
                view.DrawImage(bitmap,0,0,small.Width,small.Height);
                small.Save(Path.Combine(output,stage+".png"),ImageFormat.Png);
            }
        }
    }

    static void ExpectPerch(string phase)
    {
        Pump(55);
        WaitFrame(5);
        Pump(135);
        var r = (Rectangle)Call(host,"CatLaunchSlot");
        Status(phase);
        Console.WriteLine("manager bounds="+host.Bounds+" state="+host.WindowState+" slot="+r);
        Assert(Hit() && !(bool)Read(pet,"Entering") && !pet.TopMost && (bool)Read(pet,"InSidebar") && r.Contains(pet.Bounds) && work.Contains(pet.Bounds),
            phase+" owns a visible sidebar cat on DISPLAY2");
    }

    static void WaitFrame(double seconds)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while ((bool)Read(pet,"Entering") && (double)Read(pet,"elapsed")<seconds && clock.ElapsedMilliseconds<5000) Pump(5);
    }

    static Rectangle Body()
    {
        return (Rectangle)Call(pet,"CurrentBody");
    }

    // Sample the actual transparent window bitmap at a fixed desktop point.
    // It should remain lit briefly after the cat has left it.
    static bool StarPixel(Point anchor)
    {
        var image = (Bitmap)Read(Read(pet,"surface"),"bitmap");
        for (int x=anchor.X-pet.Left-3;x<=anchor.X-pet.Left+3;x++)
        {
            int y=anchor.Y-pet.Top;
            if (x<0 || y<0 || x>=image.Width || y>=image.Height) continue;
            var p=image.GetPixel(x,y);
            if (p.A>48 && p.R>192 && p.G>134) return true;
        }
        return false;
    }

    static void Starlight(string name,string shot)
    {
        var route=Read(pet,"entrance");
        if (route==null)
        {
            Assert(false,name+" ended early at "+Read(pet,"elapsed")+"s (animated="+Read(pet,"animated")+")");
            return;
        }
        int count=(int)Read(route,"HopCount");
        Assert(count>=2 && count<=7,name+" crosses the screen in "+count+" bounds");
        if (count<2) return;
        var home=(Point)Read(pet,"Position");
        double t=(double)Call(route,"Contact",0);
        var landing=(Rectangle)Call(route,"ScreenBody",t);
        var anchor=new Point(landing.X+landing.Width/2+
            (int)Math.Round(((bool)Read(route,"Right") ? 1 : -1)*landing.Width*38/208d),
            landing.Bottom-landing.Height/27);
        WaitFrame(t+.078);
        Assert(work.Contains(Body()) && StarPixel(anchor) && Body().Bottom==landing.Bottom &&
            (Style(pet.Handle,-20)&32)!=0,name+" lights up under the feet without blocking clicks");
        Shot(shot+"-touch");
        WaitFrame(t+.23);
        Assert(StarPixel(anchor) && Body().Bottom<landing.Bottom && home==(Point)Read(pet,"Position"),
            name+" leaves the star at the contact point on push-off");
        Shot(shot+"-lift");
    }

    static void Travel(string name,Rectangle origin,bool walk,string shot)
    {
        var route=Read(pet,"entrance");
        Assert(route!=null && (bool)Read(route,"Walking")==walk && (bool)Read(pet,"InSidebar")
            && Read(pet,"fold")==null && (Style(pet.Handle,-20)&32)!=0, name+" uses "+(walk?"steps":"a jump"));
        if (route==null) return;
        var start=(Rectangle)Call(route,"ScreenBody",0d);
        Assert(Math.Abs(start.Left-origin.Left)<=1 && Math.Abs(start.Top-origin.Top)<=1 &&
            start.Size==origin.Size,name+" starts at the last visible frame");
        double depart=(double)Read(route,"Depart"), touch=(double)Read(route,"Touchdown");
        if (name=="double click") Starlight(name,"16-in");
        if (name=="far drag") Assert((int)Read(route,"HopCount")>=2,"long drag triggers multiple bounds");
        if (walk) Assert((int)Read(route,"HopCount")==0,name+" walks without starlight");
        WaitFrame((depart+touch)/2);
        var mid=Body();
        var end=(Rectangle)Call(route,"ScreenBody",touch);
        Assert((bool)Read(pet,"Entering") && mid!=end && mid!=origin &&
            (walk ? Math.Abs(mid.Bottom-(origin.Bottom+end.Bottom)/2)<6 :
                mid.Bottom<(origin.Bottom+end.Bottom)/2-5),name+" has a distinct mid-route frame");
        if (shot!=null) Shot(shot);
        ExpectPerch(name);
        Assert(pet.Bounds==end,name+" stops at the intended position");
    }

    static void DragCat(int dx,int dy,bool walk,string name,string shot)
    {
        Point home=(Point)Read(pet,"Position");
        var p=pet.Bounds;
        int x=p.Width/2, y=p.Height/2;
        Call(pet,"OnMouseDown",new MouseEventArgs(MouseButtons.Left,1,x,y,0));
        Call(pet,"OnMouseMove",new MouseEventArgs(MouseButtons.Left,1,x+dx,y+dy,0));
        var release=pet.Bounds;
        Assert(release.X==p.X+dx && release.Y==p.Y+dy,name+" follows the hand");
        Call(pet,"OnMouseUp",new MouseEventArgs(MouseButtons.Left,1,x,y,0));
        Travel(name,release,walk,shot);
        Assert(home==(Point)Read(pet,"Position"),name+" leaves the desktop position alone");
    }

    // Mean fps alone misses a sequence of alternating short and long frames.
    static void ReportPacing(string name,System.Collections.Generic.List<double> times)
    {
        if (times.Count<3) return;
        var gaps=Enumerable.Range(1,times.Count-1).Select(i=>(times[i]-times[i-1])*1000).OrderBy(x=>x).ToArray();
        Console.WriteLine("PACING {0} p05/median/p95 {1:F1}/{2:F1}/{3:F1} ms, {4}/{5} outside 25-42 ms",
            name,gaps[gaps.Length/20],gaps[gaps.Length/2],gaps[gaps.Length*19/20],
            gaps.Count(t=>t<25 || t>42),gaps.Length);
    }

    static ToolStripMenuItem Command(ToolStripDropDown menu, string title)
    {
        return menu.Items.OfType<ToolStripMenuItem>().Single(i=>i.Text==title);
    }

    // Dispatch only to the temporary test menu. The desktop pointer stays put.
    static void ClickCommand(ToolStripMenuItem command)
    {
        var owner=command.Owner;
        var r=command.Bounds;
        int x=r.Left+r.Width/2, y=r.Top+r.Height/2;
        var point=new IntPtr((y<<16)|x);
        var handle=owner.Handle;
        Assert(WindowFromPoint(owner.PointToScreen(new Point(x,y)))==handle,"visible command "+command.Text);
        MenuInput(handle,0x200,IntPtr.Zero,point);
        MenuInput(handle,0x201,new IntPtr(1),point);
        MenuInput(handle,0x202,IntPtr.Zero,point);
        Pump(100);
    }

    static void MenuShot(ToolStripDropDown menu,string stage)
    {
        Pump(190);
        var items=menu.Items.OfType<ToolStripMenuItem>().ToArray();
        Console.WriteLine(stage+" "+menu.Bounds+" first="+items.First().Bounds+" last="+items.Last().Bounds);
        Assert(menu.Visible && work.Contains(menu.Bounds) && items.All(i=>i.Visible && menu.ClientRectangle.Contains(i.Bounds)) &&
            items.All(a=>items.All(b=>a==b || !a.Bounds.IntersectsWith(b.Bounds))),stage+" fits DISPLAY2 with no clipped or overlapping rows");
        using (var shot=new Bitmap(menu.Width,menu.Height))
        {
            menu.DrawToBitmap(shot,new Rectangle(Point.Empty,menu.Size));
            shot.Save(Path.Combine(output,stage+".png"),ImageFormat.Png);
        }
    }

    static void CheckMenus(bool menusOnly)
    {
        var petMenu=(ContextMenuStrip)Read(host,"petMenu");
        var trayMenu=(ContextMenuStrip)Read(host,"trayMenu");
        Call(pet,"OnMouseDown",new MouseEventArgs(MouseButtons.Right,1,pet.Width/2,pet.Height/2,0));
        Assert(!petMenu.Bounds.IntersectsWith(pet.Bounds) && petMenu.Items.OfType<ToolStripMenuItem>().Count()==5,
            "pet menu has five actions and does not cover the cat");
        var play=Command(petMenu,"和叶子玩");
        play.Select();
        MenuShot(petMenu,"pet-menu");
        Shot("pet-position",petMenu);
        play.ShowDropDown();
        MenuShot(play.DropDown,"pet-activities");
        Shot("pet-gallery",petMenu,play.DropDown);
        Assert(!play.DropDown.Bounds.IntersectsWith(pet.Bounds),"activities open away from the cat");
        Assert(play.DropDownItems.Count==12 && play.DropDownItems.Cast<ToolStripItem>().All(i=>i.Image!=null),
            "all activities have thumbnails");
        ClickCommand(Command(play.DropDown,"喂小鱼干"));
        Assert(Read(pet,"Pose").ToString()=="Treat" && !petMenu.Visible && !play.DropDown.Visible,
            "clicking a thumbnail plays the action and closes both menus");
        if (petMenu.Visible) petMenu.Close();
        trayMenu.Show(new Point(work.Left+90,work.Top+120));
        Assert(trayMenu.Items.OfType<ToolStripMenuItem>().Count()==5 && trayMenu.Items.OfType<ToolStripMenuItem>().Last().Text=="退出未央",
            "tray menu keeps direct exit and five actions");
        var schedule=Command(trayMenu,"近期安排");
        schedule.Select();
        MenuShot(trayMenu,"tray-menu");
        schedule.ShowDropDown();
        MenuShot(schedule.DropDown,"tray-schedule");
        schedule.HideDropDown();
        var more=Command(trayMenu,"更多操作");
        more.ShowDropDown();
        MenuShot(more.DropDown,"tray-more");
        var store=Read(host,"store");
        bool quiet=(bool)Read(Read(store,"Data"),"Dnd");
        ClickCommand(Command(more.DropDown,quiet ? "关闭免打扰" : "开启免打扰"));
        Assert(!trayMenu.Visible && (bool)Read(Read(store,"Data"),"Dnd")!=quiet,"menu click toggles DND and dismisses");
        trayMenu.Show(new Point(work.Right-3,work.Bottom-3));
        more=Command(trayMenu,"更多操作");
        more.ShowDropDown();
        Pump(140);
        Console.WriteLine("tray near screen edge="+trayMenu.Bounds+" submenu="+more.DropDown.Bounds+" work area="+work);
        Assert(work.Contains(trayMenu.Bounds) && work.Contains(more.DropDown.Bounds),"tray submenus fit at bottom-right");
        ClickCommand(Command(more.DropDown,quiet ? "开启免打扰" : "关闭免打扰"));
        Assert((bool)Read(Read(store,"Data"),"Dnd")==quiet,"menu rebuild shows the current state");
        Assert(!trayMenu.Visible && !petMenu.Visible && Hit(),"menus dismiss without changing the desktop pet");
        if (!menusOnly) return;
        trayMenu.Show(new Point(work.Left+90,work.Top+120));
        var plans=Command(trayMenu,"近期安排");
        plans.ShowDropDown();
        Pump(140);
        ClickCommand(Command(plans.DropDown,"课程表"));
        WaitFrame(5);
        ExpectPerch("menu course");
        Assert((string)Read(host,"page")=="courses","schedule opens the timetable");
        Call(pet,"OnMouseDown",new MouseEventArgs(MouseButtons.Right,1,pet.Width/2,pet.Height/2,0));
        Pump(150);
        Assert(!petMenu.Bounds.IntersectsWith(pet.Bounds) && work.Contains(petMenu.Bounds),"sidebar menu leaves the cat visible");
        var options=Command(petMenu,"更多操作");
        options.ShowDropDown();
        Pump(140);
        Shot("sidebar-menu",petMenu,options.DropDown);
        ClickCommand(Command(options.DropDown,"设置"));
        Assert((string)Read(host,"page")=="settings","pet menu opens settings");
        CheckDialEditor();
        CheckLedger();
        Call(pet,"OnMouseDown",new MouseEventArgs(MouseButtons.Right,1,pet.Width/2,pet.Height/2,0));
        options=Command(petMenu,"更多操作");
        options.ShowDropDown();
        Pump(140);
        ClickCommand(Command(options.DropDown,"隐藏叶子"));
        Assert(pet.IsDisposed && Read(host,"companion")==null,"hide command removes the pet");
        trayMenu.Show(new Point(work.Left+90,work.Top+120));
        options=Command(trayMenu,"更多操作");
        options.ShowDropDown();
        Pump(140);
        Assert(!options.DropDownItems.OfType<ToolStripMenuItem>().Any(i=>i.Text=="和叶子玩"),
            "no play entry when the cat is hidden");
        ClickCommand(Command(options.DropDown,"显示叶子"));
        pet=(Form)Read(host,"companion");
        ExpectPerch("tray restores pet");
    }

    static void CheckLedger()
    {
        var sidebar = (Panel)Read(host,"sidebar");
        var buttons = sidebar.Controls.OfType<Button>().Where(b=>b.Visible).OrderBy(b=>b.Top).ToList();
        Assert(buttons.Zip(buttons.Skip(1),(a,b)=>a.Bottom<=b.Top).All(ok=>ok),"ledger navigation leaves all buttons clear");
        buttons.Single(b=>b.Text=="记账").PerformClick();
        ExpectPerch("ledger");
        Assert((string)Read(host,"page")=="ledger","shipped sidebar opens ledger");
        var main = (Panel)Read(host,"main");
        var store = Read(host,"store");
        int before = ((System.Collections.IList)Read(Read(store,"Data"),"Ledger")).Count;
        using (var timer = new System.Windows.Forms.Timer { Interval = 180 })
        {
            timer.Tick += delegate
            {
                var dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(f=>f.Modal);
                if (dialog==null) return;
                timer.Stop();
                try
                {
                    Assert(dialog.Text=="记一笔" && work.Contains(dialog.Bounds),"shipped ledger entry fits secondary display");
                    var fields=dialog.Controls.Cast<Control>().SelectMany(c=>c.Controls.OfType<TextBox>()).ToArray();
                    fields.Single(b=>b.AccessibleName=="金额（元）").Text="38.50";
                    fields.Single(b=>b.AccessibleName=="备注（选填）").Text="午餐";
                    dialog.AcceptButton.PerformClick();
                }
                finally { if (dialog.DialogResult==DialogResult.None) dialog.Close(); }
            };
            timer.Start();
            main.Controls.OfType<Button>().Single(b=>b.Text=="记一笔").PerformClick();
        }
        var entries=(System.Collections.IList)Read(Read(store,"Data"),"Ledger");
        Assert(entries.Count==before+1 && (long)Read(entries[before],"Fen")==3850L &&
            (string)Read(entries[before],"Note")=="午餐", "shipped ledger persists amount and note");
        Pump(480);
        Shot("ledger");
        Call(host,"Navigate","settings");
        ExpectPerch("after ledger");
    }

    static void CheckDialEditor()
    {
        var scroll=(Panel)Read(host,"settingsScroll");
        var section=scroll.Controls["Section_外观"];
        var button=section.Controls.OfType<Button>().Single(c=>c.Text=="表盘字体与颜色");
        scroll.ScrollControlIntoView(section);
        var data=Read(Read(host,"store"),"Data");
        using(var timer=new System.Windows.Forms.Timer { Interval=240 })
        {
            timer.Tick+=delegate
            {
                var dialog=Application.OpenForms.Cast<Form>().FirstOrDefault(f=>f.Modal);
                if (dialog==null) return;
                timer.Stop();
                try
                {
                    Assert(dialog.Text=="表盘字体与颜色" && work.Contains(dialog.Bounds),"shipped font dialog fits secondary display");
                    var choices=dialog.Controls.OfType<ComboBox>().ToList();
                    var face=choices.Single(c=>c.AccessibleName=="数字字体");
                    face.SelectedItem="Consolas";
                    dialog.Controls.OfType<Button>().Single(b=>b.AccessibleName=="数字颜色 · 浅金").PerformClick();
                    var mode=dialog.Controls.Cast<Control>().Single(c=>c.AccessibleName=="数字效果");
                    Call(mode,"OnMouseClick",new MouseEventArgs(MouseButtons.Left,1,mode.Width*3/4,mode.Height/2,0));
                    var amber=dialog.Controls.OfType<Button>().Single(b=>b.AccessibleName=="数字效果 · 暖金");
                    Assert(amber.Visible && amber.AccessibleDescription=="已选中" && mode.Text=="金沙" &&
                        dialog.GetChildAtPoint(new Point(amber.Left+amber.Width/2,amber.Top+amber.Height/2),GetChildAtPointSkip.Invisible)==amber,
                        "gold finish visible above the solid controls at high zoom");
                    Assert((string)Read(Read(data,"DialText"),"NumberFinish")=="","finish is not committed during preview");
                    Assert((string)Read(Read(data,"DialText"),"NumberColor")=="","font preview is a draft");
                    Pump(230);
                    using (var shot=new Bitmap(dialog.Width,dialog.Height))
                    {
                        dialog.DrawToBitmap(shot,new Rectangle(Point.Empty,dialog.Size));
                        shot.Save(Path.Combine(output,"dial-editor.png"),System.Drawing.Imaging.ImageFormat.Png);
                    }
                    dialog.AcceptButton.PerformClick();
                }
                catch (Exception ex) { Console.WriteLine(ex); faults++; }
                finally { if (dialog.DialogResult==DialogResult.None) dialog.Close(); }
            };
            timer.Start();
            button.PerformClick();
        }
        var saved=Read(Read(Read(host,"store"),"Data"),"DialText");
        Assert((string)Read(saved,"NumberFont")=="Consolas" && (string)Read(saved,"NumberColor")=="#FFD781" &&
            (string)Read(saved,"NumberFinish")=="amber" && (string)Read(saved,"TextFinish")=="",
            "shipped editor applies gold numbers and remembers the underlying solid palette");
    }

    static void CheckActivities(string mode)
    {
        // Let the shipped timer run in real time on the secondary display.
        // Exercise both menu entry points without sending system input.
        string action=mode=="saved" ? "Read" : mode=="normal" ? "Rest" : "Yarn";
        string sample=mode=="saved" ? "Type" : mode=="normal" ? "Read" : "Dance";
        double length=mode=="default" ? 10 : 30;
        var scroll=(Panel)Read(host,"settingsScroll");
        var section=scroll.Controls["Section_桌面宠物"];
        var portrait=section.Controls.Cast<Control>().Single(c=>c.GetType().Name=="CatPortrait");
        scroll.ScrollControlIntoView(section);
        Pump(200);
        Call(host,"BuildTray");
        var tray=(ContextMenuStrip)Read(host,"trayMenu");
        var choices=Command(Command(tray,"更多操作").DropDown,"和叶子玩").DropDownItems;
        Action<string> play=name=>choices.OfType<ToolStripMenuItem>().Single(i=>i.Tag.ToString()==name).PerformClick();
        Action previewAction=()=>((ToolStripDropDown)Read(portrait,"Actions")).Items.OfType<ToolStripMenuItem>().Single(i=>i.Tag.ToString()==sample).PerformClick();
        play(action);
        previewAction();
        double start=(double)Read(pet,"start");
        Assert((double)Read(pet,"duration")==length && (double)Read(portrait,"duration")==length,
            action+" and "+sample+" use the same "+length+"s setting in the tray and local preview");
        int last=-1, other=-1, changes=0, samples=0;
        var desktopTimes=new System.Collections.Generic.List<double>();
        var previewTimes=new System.Collections.Generic.List<double>();
        double elapsed=0;
        // Keep dispatching messages as the application would. A full-screen
        // capture or a polling sleep on this thread stalls both renderers.
        while (Read(pet,"Pose").ToString()==action && elapsed<length+1)
        {
            Application.DoEvents();
            elapsed=(double)Read(pet,"Now")-start;
            int current=(int)Read(pet,"lastSample");
            int preview=(int)Read(portrait,"painted");
            if (elapsed>=0 && elapsed<length && current!=last) { last=current; changes++; desktopTimes.Add(elapsed); }
            if ((double)Read(portrait,"Elapsed")<length && preview!=other) { other=preview; samples++; previewTimes.Add(elapsed); }
            MsgWaitForMultipleObjectsEx(0,IntPtr.Zero,10,0x04ff,4);
        }
        ReportPacing(action,desktopTimes);
        ReportPacing(sample,previewTimes);
        Assert(elapsed>=length && elapsed<length+.5 && Read(pet,"Pose").ToString()!=action && Hit(),
            action+" finishes at "+elapsed.ToString("F2")+"s and stays interactive");
        Assert(changes>=length*29 && changes<=length*30 && samples>=length*29 && samples<=length*30 &&
            (double)Read(portrait,"Elapsed")>=length*.99,
            "independent drawings in "+action+" ("+changes+", "+(changes/length).ToString("F2")+" fps) and "+
            sample+" ("+samples+", "+(samples/length).ToString("F2")+" fps)");
        play(action);
        previewAction();
        Pump(1350);
        Shot("17-"+action+"-"+sample);
        play("Type");
        Pump(1200);
        play("Wash");
        Assert(Read(pet,"Pose").ToString()=="Wash" && (double)Read(pet,"duration")==10,
            "a new action interrupts typing without waiting for 30 seconds");
        var assembly=pet.GetType().Assembly;
        var message=Activator.CreateInstance(assembly.GetType("nondara.PetMessage"),true);
        message.GetType().GetField("Source",All).SetValue(message,Activator.CreateInstance(assembly.GetType("nondara.Notice"),true));
        message.GetType().GetField("Title",All).SetValue(message,"测试提醒");
        message.GetType().GetField("Detail",All).SetValue(message,"还剩 5 分钟");
        Call(pet,"Display",message,1,false);
        play("Read");
        Assert(Read(pet,"Pose").ToString()=="Notify" && !((Rectangle)Read(pet,"BubbleBounds")).IsEmpty,
            "a notice interrupts the routine and blocks stale menu selections");
        Call(pet,"Display",null,0,false);
    }

    static bool SameCoat(Bitmap previous, Point offset, Bitmap frame)
    {
        if (!new Rectangle(Point.Empty,frame.Size).Contains(new Rectangle(offset,previous.Size))) return false;
        int sampled=0, matched=0;
        for (int y=3;y<previous.Height;y+=7)
        for (int x=3;x<previous.Width;x+=7)
        {
            var p=previous.GetPixel(x,y);
            if (p.A<245 || p.R-p.B<30) continue;
            var q=frame.GetPixel(x+offset.X,y+offset.Y);
            sampled++;
            if (q.A>=245 && Math.Abs(p.R-q.R)+Math.Abs(p.G-q.G)+Math.Abs(p.B-q.B)<36) matched++;
        }
        Console.WriteLine("aligned coat pixels "+matched+"/"+sampled);
        return sampled>0 && matched*2>sampled;
    }

    static void CloseAndCheckStart(string stage)
    {
        // Observe the first resize *inside* Close, before any timer frame.
        // A move followed by a redraw exposes the old cat at the form's origin.
        var start=pet.Bounds;
        var surface=Read(pet,"surface");
        var title=new Point(host.Left+host.Width/2,(host.Top+host.PointToScreen(Point.Empty).Y)/2);
        var side=((Control)Read(host,"sidebar")).BackColor;
        bool moved=false, ready=false, aligned=false, themed=false;
        using (var previous=new Bitmap((Bitmap)Read(surface,"bitmap")))
        {
            EventHandler firstMove=delegate
            {
                if (moved || Read(pet,"fold")==null || pet.Width<=start.Width) return;
                moved=true;
                var frame=(Bitmap)Read(surface,"bitmap");
                ready=frame!=null && frame.Size==pet.ClientSize;
                Console.WriteLine("first fold window="+pet.Bounds+" bitmap="+(frame==null?"missing":frame.Size.ToString()));
                if (ready)
                {
                    aligned=SameCoat(previous,new Point(start.X-pet.Left,start.Y-pet.Top),frame);
                    themed=pet.Bounds.Contains(title) && frame.GetPixel(title.X-pet.Left,title.Y-pet.Top).ToArgb()==side.ToArgb();
                }
                Shot(stage+"-first-move");
            };
            pet.LocationChanged+=firstMove;
            try { host.Close(); }
            finally { pet.LocationChanged-=firstMove; }
        }
        Assert(moved && ready,"first fold move already has the full frame ready");
        Assert(aligned,"first fold keeps the visible cat at its original screen coordinates");
        Assert(themed,"first fold uses the themed title bar without a legacy frame");
        Shot(stage+"-fold-start");
    }

    static void Exercise(Point saved,string mode,bool startupOnly,bool menusOnly)
    {
        pet = (Form)Read(host,"companion");
        Assert(pet!=null,"cold launch creates the companion");
        if (pet==null) return;
        var first=Rectangle.Empty;
        bool flying=false;
        EventHandler capture=delegate
        {
            if (!pet.Visible || !first.IsEmpty) return;
            first=pet.Bounds;
            flying=(bool)Read(pet,"Entering");
        };
        pet.VisibleChanged+=capture;
        capture(null,EventArgs.Empty);
        var timer=System.Diagnostics.Stopwatch.StartNew();
        var intro=Read(host,"intro");
        if (intro!=null && startupOnly)
        {
            var route=Read(intro,"jump");
            var destination=(Rectangle)Call(host,"CatLaunchSlot");
            Assert(route!=null && (bool)Read(pet,"WaitingForIntro") && !pet.Visible,
                "the cover alone paints Yezi on launch");
            if (route!=null)
            {
                var origin=host.RectangleToScreen((Rectangle)Call(route,"ScreenBody",0d));
                var seat=host.RectangleToScreen((Rectangle)Call(route,"ScreenBody",Read(route,"Duration")));
                Assert(host.Bounds.Contains(origin) && !origin.IntersectsWith(destination) && destination.Contains(seat),
                    "jump is from the seal to the real sidebar slot on DISPLAY2");
                Pump(940);
                Shot("00-seal");
                Pump(Math.Max(0, 1720-(int)timer.ElapsedMilliseconds));
                Shot("00-jump");
            }
        }
        while (first.IsEmpty && timer.ElapsedMilliseconds<5000) Pump(6);
        pet.VisibleChanged-=capture;
        var slot=(Rectangle)Call(host,"CatLaunchSlot");
        Console.WriteLine("first visible "+first+" airborne="+flying+" slot="+slot);
        Assert(!first.IsEmpty && !flying && !(bool)Read(pet,"Entering") && slot.Contains(first) &&
            pet.Owner==host && !pet.TopMost,"the interactive pet takes over at the landing without a second flight");
        Assert(saved.IsEmpty || saved==(Point)Read(pet,"Position"),"first placement preserves the desktop landing point");
        Pump(65);
        Shot("00-arrival");
        if (startupOnly) return;
        WaitFrame(5);
        Pump(135);
        Console.WriteLine("manager "+host.Bounds+" slot "+Call(host,"CatLaunchSlot"));
        Status("opened");
        Shot("01-sidebar");
        Assert(Hit() && ((Rectangle)Call(host,"CatLaunchSlot")).Contains(pet.Bounds), "visible coat above settings on DISPLAY2");
        CloseAndCheckStart("01");
        WaitFrame(.205);
        Status("closing");
        Shot("02-fold");
        Assert(!host.Visible && (bool)Read(pet,"Entering") && Read(pet,"fold")!=null, "closing paints one fold");
        WaitFrame(.512);
        Status("takeoff");
        Shot("03-takeoff");
        WaitFrame(.735);
        Status("midair");
        Shot("04-jump");
        Assert((bool)Read(pet,"Entering") && work.Contains(pet.Bounds) && (Style(pet.Handle,-20)&32)!=0,"click-through flight on DISPLAY2");
        Starlight("close to tray","15-out");
        WaitFrame(5);
        Pump(140);
        Status("landed");
        Shot("05-desktop");
        Assert(!((bool)Read(pet,"Entering")) && Read(pet,"fold")==null && (Style(pet.Handle,-20)&32)==0,
            "landing releases the temporary layer and accepts clicks");
        Assert(Hit() && work.Contains(pet.Bounds) && !pet.TopMost && (saved.IsEmpty || pet.Location==saved), "landed, visible and interactive on DISPLAY2");
        CheckMenus(menusOnly);
        if (menusOnly) return;
        var desktop=pet.Bounds;
        if (!saved.IsEmpty)
        {
            int x=desktop.Width/2,y=desktop.Height/2;
            Call(pet,"OnMouseDown",new MouseEventArgs(MouseButtons.Left,1,x,y,0));
            Call(pet,"OnMouseMove",new MouseEventArgs(MouseButtons.Left,1,x-80,y-12,0));
            Call(pet,"OnMouseUp",new MouseEventArgs(MouseButtons.Left,1,x,y,0));
            desktop.Offset(-80,-12);
            var prefs=Read(Read(host,"store"),"Data");
            Assert(pet.Bounds==desktop && (int)Read(prefs,"PetX")==desktop.X && (int)Read(prefs,"PetY")==desktop.Y,
                "a deliberate desktop drag still saves the resting spot");
        }
        Call(pet,"OnMouseDown",new MouseEventArgs(MouseButtons.Left,2,pet.Width/2,pet.Height/2,0));
        Travel("double click",desktop,false,"10-desktop-return");
        Status("reopened");
        Shot("06-reopened");
        Assert(Hit() && ((Rectangle)Call(host,"CatLaunchSlot")).Contains(pet.Bounds), "reopen uses the same cat");
        host.WindowState=FormWindowState.Minimized;
        desk.BringToFront();
        Pump(80);
        WaitFrame(4);
        Pump(150);
        Status("minimized");
        Shot("07-minimized");
        Assert(Hit() && work.Contains(pet.Bounds) && !(bool)Read(pet,"InSidebar"),"minimize returns to second desktop");
        Assert(pet.Bounds==desktop,"the next departure returns to the saved spot");
        desktop=pet.Bounds;
        Call(host,"OpenCenter");
        Travel("restore",desktop,false,null);
        Shot("08-restore");
        var before=pet.Bounds;
        Call(host,"OnResizeBegin",EventArgs.Empty);
        for (int n=0;n<4;n++) { host.Left+=24; Pump(35); }
        Assert(pet.Bounds==before && !(bool)Read(pet,"Entering"),"a continuous drag waits for release");
        Call(host,"OnResizeEnd",EventArgs.Empty);
        Travel("window drag",before,true,"11-window-walk");
        DragCat(pet.Width/2,0,true,"near drag","12-cat-walk");
        DragCat(pet.Width*3,-pet.Height,false,"far drag","13-cat-leap");
        var config=Read(Read(host,"store"),"Data");
        config.GetType().GetField("PetLocked").SetValue(config,true);
        Call(host,"SyncCompanion",DateTime.UtcNow);
        before=pet.Bounds;
        Call(pet,"OnMouseDown",new MouseEventArgs(MouseButtons.Left,1,pet.Width/2,pet.Height/2,0));
        Call(pet,"OnMouseMove",new MouseEventArgs(MouseButtons.Left,1,pet.Width*2,pet.Height/2,0));
        Call(pet,"OnMouseUp",new MouseEventArgs(MouseButtons.Left,1,pet.Width*2,pet.Height/2,0));
        Assert(pet.Bounds==before && !(bool)Read(pet,"Entering"),"locked cat stays on the ledge");
        config.GetType().GetField("PetLocked").SetValue(config,false);
        Call(host,"SyncCompanion",DateTime.UtcNow);

        var prev=host.Bounds;
        host.Size=new Size((int)(work.Width*.56),host.Height);
        ExpectPerch("narrow");
        before=pet.Bounds;
        host.Left+=work.Width/4;
        var firstRoute=Read(pet,"entrance");
        Assert(firstRoute!=null && !(bool)Read(firstRoute,"Walking"),"long window move starts a leap");
        WaitFrame(.48);
        before=Body();
        host.Left-=work.Width/5;
        Travel("redirected window",before,false,null);
        host.Bounds=prev;
        ExpectPerch("reset size");
        host.WindowState=FormWindowState.Maximized;
        ExpectPerch("maximized");
        CloseAndCheckStart("max");
        WaitFrame(.82);
        Status("max-close");
        Assert(!host.Visible && (bool)Read(pet,"Entering"),"close a maximized window");
        var inFlight=Body();
        Call(host,"OpenCenter");
        Travel("reopen in flight",inFlight,false,"14-turn");
        host.WindowState=FormWindowState.Normal;
        ExpectPerch("unmaximize");
        var savedBounds=host.Bounds;
        host.Size=new Size(1040,720);
        ExpectPerch("compact");
        Shot("09-compact");
        host.Bounds=savedBounds;
        ExpectPerch("grown");
        Call(host,"ShowIntro");
        Pump(100);
        Call(host,"DismissIntro");
        ExpectPerch("skip-intro");
        Call(host,"Navigate","tasks");
        Call(((Control)Read(host,"main")).Controls["TaskViews"],"Choose",2);
        ExpectPerch("gantt");
        var chart = (Control)Read(host,"gantt");
        Assert(chart.Visible && (int)Read(Read(chart,"items"),"Count")==(mode=="normal" ? 0 : 5),
            "Gantt opens with active tasks only");
        Shot("16-gantt");
        Call(host,"Navigate","settings");
        ExpectPerch("settings");
        CheckActivities(mode);
        Call(host,"TogglePet");
        Pump(150);
        Assert(pet.IsDisposed && Read(host,"companion")==null,"hide pet detaches the window");
        Call(host,"TogglePet");
        pet=(Form)Read(host,"companion");
        ExpectPerch("enable");
        Call(pet,"ResetHome");
        var home=(Point)Read(pet,"Position");
        Assert(work.Contains(home),"recall targets the current display "+home);
        var current=Read(Read(host,"store"),"Data");
        current.GetType().GetField("PetMotion").SetValue(current,false);
        Call(host,"SyncCompanion",DateTime.UtcNow);
        host.Close();
        Pump(420);
        Assert(Hit() && work.Contains(pet.Bounds) && !(bool)Read(pet,"Entering") && !(bool)Read(pet,"Playing"),
            "motion off returns an interactive pet without a timer");
        Call(host,"OpenCenter");
        ExpectPerch("static reopen");
    }
    [STAThread] static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var screen = Screen.AllScreens.FirstOrDefault(s => s.DeviceName.EndsWith("DISPLAY2") && !s.Primary) ??
            Screen.AllScreens.FirstOrDefault(s => !s.Primary);
        if (screen==null) throw new Exception("A second display is required");
        work = screen.WorkingArea;
        Console.WriteLine(screen.DeviceName+" physical work area "+work);
        output=Path.GetFullPath(args[1]);
        Directory.CreateDirectory(output);
        var asm=Assembly.LoadFrom(Path.GetFullPath(args[0]));
        Console.WriteLine("Binary "+asm.FullName);
        var db=Path.Combine(Path.GetTempPath(),"nondara-monitor-"+Guid.NewGuid().ToString("N"));
        try
        {
            var store = Activator.CreateInstance(asm.GetType("nondara.Store"),new object[]{db});
            bool demo=args.Length<3 || args[2]!="normal";
            if (demo)
            {
                var seed=asm.GetType("nondara.DemoData");
                seed.GetMethod("Seed",All).Invoke(null,new object[]{store,false});
                seed.GetMethod("SeedCourses",All).Invoke(null,new object[]{store});
            }
            var data=Read(store,"Data");
            data.GetType().GetField("InterfaceZoom").SetValue(data,180);
            bool light = args.Length>=3 && args[2]=="default";
            data.GetType().GetField("Theme").SetValue(data,light ? "light" : "dark");
            var saved=Point.Empty;
            if (args.Length<3 || args[2]!="default")
            {
                saved = new Point(work.Right-306,work.Bottom-333);
                data.GetType().GetField("PetX").SetValue(data,(int?)saved.X);
                data.GetType().GetField("PetY").SetValue(data,(int?)saved.Y);
            }
            using (var activation=new EventWaitHandle(false,EventResetMode.AutoReset))
            using (var art=(Bitmap)asm.GetType("nondara.PreviewSky").GetMethod("Create",All).Invoke(null,new object[]{work.Size,light}))
            using (desk=new Form { Text="nondara display 2", StartPosition=FormStartPosition.Manual, ShowInTaskbar=false, FormBorderStyle=FormBorderStyle.None,
                AutoScaleMode=AutoScaleMode.None, Bounds=work, BackgroundImage=art, BackgroundImageLayout=ImageLayout.Stretch })
            using (host=(Form)Activator.CreateInstance(asm.GetType("nondara.MainWindow"),All,null,new object[]{store,activation,demo,demo},null))
            {
                host.GetType().GetProperty("AllowPetPreview",All).SetValue(host,demo,null);
                host.StartPosition=FormStartPosition.Manual;
                host.Bounds=new Rectangle(work.Left+work.Width/30,work.Top+work.Height/32,work.Width*83/100,work.Height*93/100);
                desk.Show();
                host.Shown+=delegate
                {
                    host.BeginInvoke(new Action(delegate
                    {
                        try { Exercise(saved,args.Length>2 ? args[2] : "saved",args.Contains("--startup-only"),args.Contains("--menus-only")); }
                        catch(Exception e) { Console.WriteLine(e); faults++; }
                        finally { if(!host.IsDisposed)Call(host,"ExitImmediately"); }
                    }));
                };
                Application.Run(host);
            }
        }
        finally
        {
            string log=Path.Combine(db,"nondara.log");
            if (File.Exists(log)) Console.WriteLine(File.ReadAllText(log));
            if (Directory.Exists(db)) Directory.Delete(db,true);
        }
        return faults==0?0:1;
    }
}
