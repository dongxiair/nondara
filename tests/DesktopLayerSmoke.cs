using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using nondara;
internal static class DesktopLayerSmoke
{
    private static void Verify(bool condition, string step)
    {
        if (!condition) throw new InvalidOperationException(step);
        Console.WriteLine("PASS " + step);
    }
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern IntPtr RealChildWindowFromPoint(IntPtr parent, Point point);
    [DllImport("user32.dll")] private static extern IntPtr ChildWindowFromPointEx(IntPtr parent, Point point, uint flags);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr handle);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr handle, uint type);
    [DllImport("user32.dll")] private static extern int GetWindowRgn(IntPtr handle, IntPtr region);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
    [DllImport("gdi32.dll")] private static extern bool PtInRegion(IntPtr region, int x, int y);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr region);

    private static bool ReceivesPoint(Form host, Point screenPoint, Control expected)
    {
        const uint skipInvisible = 1;
        var point = host.PointToClient(screenPoint);
        return RealChildWindowFromPoint(host.Handle, point) == expected.Handle &&
            ChildWindowFromPointEx(host.Handle, point, skipInvisible) == expected.Handle;
    }

    private static bool HitTargets(Form host, Point first, Control target, Point second, DesktopPointerSurface surface)
    {
        var hole = surface.PointToClient(first);
        var solid = surface.PointToClient(second);
        var mask = CreateRectRgn(0, 0, 1, 1);
        try
        {
            Verify(GetWindowRgn(surface.Handle, mask) > 0 && !PtInRegion(mask, hole.X, hole.Y) &&
                PtInRegion(mask, solid.X, solid.Y) && !PtInRegion(mask, 5, 5), "native pointer region excludes icons and empty corners");
        }
        finally { DeleteObject(mask); }
        Verify(GetWindow(host.Handle, 5) == surface.Handle && GetWindow(surface.Handle, 2) == target.Handle,
            "native pointer surface is directly above the icon layer");
        // Ask Windows to resolve hits inside our shell even if a different application
        // covers this part of the screen. This checks actual child windows, not just masks.
        Verify(ReceivesPoint(host, first, target) && ReceivesPoint(host, second, surface) &&
            ReceivesPoint(host, surface.PointToScreen(new Point(5, 5)), target),
            "native child hit testing routes icon holes and empty corners to icons, dial to widget");
        // Wait for the test host's layered windows and hit regions to reach DWM.
        for (int i = 0; i < 30; i++)
        {
            Application.DoEvents();
            if (WindowFromPoint(first) == target.Handle && WindowFromPoint(second) == surface.Handle) return true;
            System.Threading.Thread.Sleep(20);
        }
        if (GetAncestor(WindowFromPoint(first), 2) == host.Handle || GetAncestor(WindowFromPoint(second), 2) == host.Handle)
            throw new InvalidOperationException("Unexpected target inside test host");
        Console.WriteLine("SKIP global pointer hit test: another top-level window covers the host");
        return false;
    }
    [DllImport("user32.dll")] private static extern bool GetLayeredWindowAttributes(IntPtr window, out uint key, out byte alpha, out uint flags);

    internal static void PriorityFaces()
    {
        var screen = new Rectangle(0, 0, 1920, 1080);
        var now = new DateTime(2026, 12, 26, 9, 0, 0, DateTimeKind.Local).ToUniversalTime();
        var folder = Environment.GetEnvironmentVariable("NONDARA_UI_PREVIEWS");
        var tiles = DesktopWidgets.ArrangeBounds(screen, Enumerable.Repeat(new Size(300, 326), 6).ToArray());
        Verify(tiles[0].X == tiles[1].X && tiles[1].Y > tiles[0].Y && tiles[2].X == tiles[0].X &&
            tiles[3].X < tiles[0].X && tiles[3].Y == tiles[0].Y, "fill down, wrap into the next column");
        Verify(tiles.All(t => screen.Contains(t) && tiles.Count(o => t.IntersectsWith(o)) == 1), "vertical layout has no overlaps");
        var ordinary = DesktopWidgets.DefaultBounds(screen, 0, false, 0);
        var basic = new AppData();
        using (var output = new Bitmap(1020, 720, PixelFormat.Format32bppPArgb))
        using (var graphics = Graphics.FromImage(output))
        {
            graphics.Clear(Ui.Back);
            for (int row = 0; row < 2; row++)
                using (var sky = PreviewSky.Create(new Size(1020, 360), row != 0))
                    graphics.DrawImageUnscaled(sky, 0, row * 360);
            string[] titles = { "发布前检查", "提交项目提案", "准备周会材料", "核对设计稿", "整理阅读笔记", "清理归档文件" };
            var durations = new[] { TimeSpan.FromMinutes(25.6), TimeSpan.FromHours(4.5), TimeSpan.FromDays(4.5),
                TimeSpan.FromDays(126.7), TimeSpan.FromHours(21.53), TimeSpan.FromMinutes(42.3) };
            for (int i = 0; i < 6; i++)
            {
                var bounds = DesktopWidgets.DefaultBounds(screen, 0, false, i);
                if (bounds != ordinary) throw new InvalidOperationException("inconsistent task geometry");
                bounds.Location = new Point(i % 3 * 340 + (340 - bounds.Width) / 2, 16 + i / 3 * 360);
                var sample = new TaskItem {
                    Title = titles[i], Category = "工作", Priority = i, StartUtc = now.AddDays(-1), CreatedUtc = now.AddDays(-1),
                    DueUtc = now + durations[i]
                };
                WidgetFace.Paint(graphics, bounds, sample, Dial.Read(sample, now), i < 3 ? "dark" : "light", false, basic, 60);
            }
            if (!String.IsNullOrEmpty(folder))
            {
                System.IO.Directory.CreateDirectory(folder);
                output.Save(System.IO.Path.Combine(folder, "priority.png"), ImageFormat.Png);
            }
        }
        Verify(true, "same frame and dial across all six priorities");
        if (String.IsNullOrEmpty(folder)) return;
        using (var output = new Bitmap(1140, 716, PixelFormat.Format32bppPArgb))
        using (var g = Graphics.FromImage(output))
        {
            for (int i = 0; i < 8; i++)
            {
                int x = i % 4 * 285, y = i / 4 * 358;
                bool small = i % 2 == 0;
                bool light = i % 4 >= 2;
                var frame = new Rectangle(x + (small ? 56 : 5), y + (small ? 75 : 18), small ? 172 : 274, small ? 208 : 322);
                var sample = new TaskItem {
                    Title = "准备交付前的最终演示与汇报", Category = "设计工作与资料整理", Priority = i % 6,
                    StartUtc = now.AddDays(-1), DueUtc = i == 1 ? now.AddDays(1234567) : now.AddMinutes(59.99),
                    Notes = "检查演示稿、发布说明和附件。"
                };
                using (var brush = new SolidBrush(light ? Color.FromArgb(18, 20, 35) : Color.White))
                    g.FillRectangle(brush, x, y, 285, 358);
                WidgetFace.Paint(g, frame, sample, Dial.Read(sample, now), light ? "light" : "dark", small, basic, i < 4 ? 60 : 0);
            }
            output.Save(System.IO.Path.Combine(folder, "contrasts.png"), ImageFormat.Png);
        }
    }

    private static void Companion()
    {
        var data = new AppData { PetLocked = true, PetMotion = false };
        var now = DateTime.UtcNow;
        var task = new TaskItem { Title = "桌宠窗口测试", Priority = 0, DueUtc = now.AddMinutes(5) };
        data.SetInitialPresets();
        data.Tasks.Add(task);
        var inbox = new PetInbox();
        var note = new Notice { Id = "cat-test", TaskId = task.Id, Kind = "reminder", Text = task.Title, AtUtc = now };
        data.Notices.Add(note);
        Verify(inbox.Offer(note, data, now), "task enters the cat inbox");
        using (var cat = new DesktopCat(100))
        {
            Exception fault = null;
            cat.Failed += e => fault = e;
            PetAction chosen = PetAction.None;
            cat.Invoked += (m,a) => { if (m == inbox.Current) chosen = a; };
            cat.Configure(data);
            if (fault != null) throw fault;
            var position = cat.Position;
            Verify(IsWindowVisible(cat.Handle) && !cat.Playing && !cat.ShowInTaskbar && !cat.TopMost,
                "non-activating idle pet is visible without an animation timer");
            cat.PlayAction(CatPose.Type);
            Verify(!cat.CanPlay && cat.Pose == CatPose.Idle, "disabled animations cannot be restarted from a menu");
            using (var host = new Form())
            {
                cat.Place(host,new Rectangle(position.X-400,position.Y-150,190,170));
                cat.Launch(host);
                Verify(cat.InSidebar && !cat.Entering && !cat.Playing, "motion off suppresses the closing animation");
                cat.Place(host,Rectangle.Empty);
            }
            cat.Display(inbox.Current,1,true);
            if (fault != null) throw fault;
            var r = cat.BubbleBounds;
            Verify(cat.TopMost && r.Width == NoticeBubble.Width && cat.Position == position && cat.Pose == CatPose.Urgent,
                "one anchored urgent bubble is shown");
            var actions = new[] { PetAction.Complete, PetAction.Snooze, PetAction.Details, PetAction.Dismiss };
            var clicks = new[] { new Point(51,110), new Point(155,110), new Point(267,110), new Point(300,21) };
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            for (int i = 0; i < clicks.Length; i++)
            {
                var pt = clicks[i];
                pt.Offset(r.Location);
                var e = new MouseEventArgs(MouseButtons.Left,1,pt.X,pt.Y,0);
                typeof(DesktopCat).GetMethod("OnMouseDown",flags).Invoke(cat,new object[] { e });
                typeof(DesktopCat).GetMethod("OnMouseUp",flags).Invoke(cat,new object[] { e });
                Verify(chosen == actions[i], "cat button " + actions[i]);
            }
            cat.Display(null,0,false);
            Verify(cat.BubbleBounds.IsEmpty && !cat.TopMost, "idle pet returns to desktop level");
            cat.Celebrate();
            Verify(cat.Pose == CatPose.Celebrate, "completion feedback with animation off");
            data.PetMotion = true;
            cat.Configure(data);
            if (Motion.Enabled)
            {
                cat.WaitForIntro();
                Verify(cat.WaitingForIntro && !cat.Visible && !cat.Playing, "cat waits offscreen during intro");
                using (var host = new Form())
                {
                    cat.Place(host,new Rectangle(position.X-400,position.Y-150,190,170));
                    cat.Launch(host);
                }
                cat.Display(null,0,true);
                Verify(cat.Entering && cat.Position == position && cat.TopMost && cat.Playing, "refresh keeps one airborne pet");
            }
            // The ordinary pet can already be covered by a different foreground window.
            // Test the running clock with a visible alert, then turn motion off in place.
            cat.Display(inbox.Current,1,true);
            Verify(!cat.Entering && cat.Pose == CatPose.Urgent && !cat.BubbleBounds.IsEmpty &&
                cat.Position == position && cat.CanNotify(), "a real notice takes over mid-flight");
            Verify(cat.Playing == Motion.Enabled, "visible cat respects motion preference");
            data.PetMotion = false;
            cat.Configure(data);
            Verify(!cat.Playing, "turning off motion stops the animation clock during a reminder");
            cat.Display(null,0,false);
            data.PetMotion = true;
            cat.Configure(data);
            if (Motion.Enabled)
            {
                Action<string,int,int> mouse = (name,x,y) =>
                    typeof(DesktopCat).GetMethod(name,flags).Invoke(cat,new object[] {
                        new MouseEventArgs(MouseButtons.Left,1,x,y,0) });
                Action<int,int,CatPose> tap = (x,y,expected) =>
                {
                    mouse("OnMouseDown",x,y);
                    mouse("OnMouseUp",x,y);
                    Verify(cat.Pose == expected, "pet touch " + expected);
                };
                tap(70,51,CatPose.Pat);
                tap(70,91,CatPose.Roll);
                tap(70,118,CatPose.Knead);
                tap(119,105,CatPose.Yarn);
                cat.PlayAction(CatPose.Read);
                typeof(DesktopCat).GetMethod("OnMouseEnter",flags).Invoke(cat,new object[] { EventArgs.Empty });
                Verify(cat.Pose == CatPose.Read, "hover preserves current activity");
                cat.Display(inbox.Current,1,true);
                cat.PlayAction(CatPose.Treat);
                Verify(!cat.CanPlay && cat.Pose == CatPose.Urgent && !cat.BubbleBounds.IsEmpty, "reminders interrupt play and block stale menu actions");
                cat.Display(null,0,false);
            }
            int saves = 0;
            cat.PositionSaved += loc => saves++;
            Action<int> drag = dx =>
            {
                foreach (string name in new [] {"OnMouseDown","OnMouseMove","OnMouseUp"})
                {
                    typeof(DesktopCat).GetMethod(name,flags).Invoke(cat,new object[] {
                        new MouseEventArgs(MouseButtons.Left,1,68 + (name == "OnMouseMove" ? dx : 0),75,0) });
                    if (name=="OnMouseMove" && Motion.Enabled)
                        Verify((cat.Pose == CatPose.Carry) == !data.PetLocked, "lift only when unlocked");
                }
            };
            drag(-35);
            Verify(saves == 0 && cat.Position == position, "cat lock blocks manual drag");
            data.PetLocked = false;
            cat.Configure(data);
            drag(-35);
            Verify(saves == 1 && cat.Position.X == position.X-35, "unlocked cat saves settled drag position once");
            Verify(cat.Pose != CatPose.Carry, "release always ends the carry loop");
            bool context = false;
            cat.ContextRequested += () => context = true;
            typeof(DesktopCat).GetMethod("OnMouseDown",flags).Invoke(cat,new object[] {
                new MouseEventArgs(MouseButtons.Right,1,52,53,0) });
            Verify(context, "pet right click requests the shared menu");
            cat.ResetHome();
            Verify(cat.Position == position, "recall cat to primary monitor");
            var other = new Rectangle(-1920,-200,1920,1080);
            Verify(DesktopCat.Constrain(new Point(-2120,980),new Size(160,140),other) == new Point(-1920,740),
                "negative monitor coordinates remain inside the work area");
        }
    }

    internal static void Run()
    {
        PriorityFaces();
        Companion();
        var task = new TaskItem { Title = "版本交付检查", Category = "项目工作", DueUtc = DateTime.UtcNow.AddDays(5), Notes = "核对图层关系与桌面可读性" };
        var defaults = new AppData();
        using (var bitmap = new Bitmap(282, 337, PixelFormat.Format32bppPArgb))
        {
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.Clear(Color.Transparent);
                WidgetFace.Paint(graphics, new Rectangle(Point.Empty, bitmap.Size), task, Dial.Read(task, DateTime.UtcNow),
                    "dark", false, defaults, defaults.WidgetOpacity);
            }
            Verify(bitmap.GetPixel(16, 25).A == 0, "no rectangular desktop background");
            int clear = 0;
            foreach (var x in Enumerable.Range(65,150))
                foreach (var y in Enumerable.Range(67,150))
                    if (bitmap.GetPixel(x,y).A == 0) clear++;
            Verify(clear > 9000, "orbit leaves wallpaper visible throughout the reading area");
            var doneArea = WidgetFace.DoneBounds(new Rectangle(Point.Empty,bitmap.Size));
            Verify(bitmap.GetPixel(doneArea.Left+14,doneArea.Top+14).A == 0, "idle completion is hidden");
            task.DialStyle = "ticks";
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.Clear(Color.Transparent);
                WidgetFace.Paint(graphics, new Rectangle(Point.Empty, bitmap.Size), task, Dial.Read(task, DateTime.UtcNow),
                    "dark", false, defaults, defaults.WidgetOpacity);
            }
            // The centre at y=108 can include the task title's stroke/shadow.
            // Sample the empty margins, between the ticks and the text.
            var background = new[] { new Point(40, 155), new Point(242, 155), new Point(141, 50) };
            Verify(background.All(p => bitmap.GetPixel(p.X,p.Y).A == 153), "dial background matches the selected 60 percent alpha");
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.Clear(Color.Transparent);
                WidgetFace.Paint(graphics, new Rectangle(Point.Empty, bitmap.Size), task, Dial.Read(task, DateTime.UtcNow),
                    "dark", false, defaults, 0);
            }
            Verify(background.All(p => bitmap.GetPixel(p.X,p.Y).A == 0), "widget background can be fully transparent");
            Verify(Enumerable.Range(55, 170).Any(x => Enumerable.Range(110, 58).Any(y => bitmap.GetPixel(x, y).A == 255)), "visible lettering remains opaque");
        }

        task.DialStyle = "standard";
        string opened = null, completed = null;
        WidgetPlacement saved = null;
        using (var manager = new DesktopWidgets(id => opened = id, id => completed = id,
            (id, placement) => saved = placement, null, null, null))
        using (var parent = new Form { StartPosition = FormStartPosition.CenterScreen, ShowInTaskbar = false, TopMost = true, Size = new Size(700, 500) })
        {
            var wallpaper = new Panel { Dock = DockStyle.Fill };
            var icons = new Panel { Dock = DockStyle.Fill };
            parent.Controls.Add(wallpaper);
            parent.Controls.Add(icons);
            icons.BringToFront();
            parent.Show();
            Application.DoEvents();
            // A hidden console launcher may suppress its process's first native ShowWindow.
            if (!IsWindowVisible(parent.Handle))
            {
                parent.Hide();
                parent.Show();
                Application.DoEvents();
            }
            Verify(IsWindowVisible(parent.Handle), "mock shell is natively visible");
            var widgetType = typeof(DesktopWidgets).GetNestedType("WidgetWindow", BindingFlags.NonPublic);
            using (var child = (Form)Activator.CreateInstance(widgetType, BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { manager, task.Id }, null))
            {
                var apply = widgetType.GetMethod("Apply", BindingFlags.Instance | BindingFlags.NonPublic);
                apply.Invoke(child, new object[] { task, null, defaults, DateTime.UtcNow, false });
                var place = widgetType.GetMethod("SetDesktopHost", BindingFlags.Instance | BindingFlags.NonPublic);
                var size = parent.RectangleToScreen(new Rectangle(40, 40, 260, 280));
                var layer = new DesktopNative.ShellLayer(parent.Handle, icons.Handle, parent.Handle);
                place.Invoke(child, new object[] { layer, size });
                Application.DoEvents();
                Verify(child.Visible && DesktopNative.GetParent(child.Handle) == parent.Handle, "widget is shown only in an approved host");
                Verify(DesktopNative.IsBelowIcons(child.Handle, layer) && GetWindow(icons.Handle, 2) == child.Handle &&
                    GetWindow(child.Handle, 2) == wallpaper.Handle, "widget is between icon view and wallpaper in Win32 z-order");
                var perPixel = widgetType.GetField("perPixel", BindingFlags.Instance | BindingFlags.NonPublic);
                Verify((bool)perPixel.GetValue(child), "embedded widget successfully uses native per-pixel compositing");
                defaults.WidgetOpacity = 100;
                place.Invoke(child, new object[] { layer, size });
                Verify(child.Visible && (bool)perPixel.GetValue(child), "raised shell remains a layered child at full opacity");
                var pointerUpdate = widgetType.GetMethod("UpdatePointerSurface", BindingFlags.Instance | BindingFlags.NonPublic);
                var pointerField = widgetType.GetField("input", BindingFlags.Instance | BindingFlags.NonPublic);
                var overlap = new Rectangle(size.Left + 112, size.Top + 93, 42, 42);
                var exclusions = new[] { overlap };
                pointerUpdate.Invoke(child, new object[] { parent.Handle, exclusions });
                var surface = (DesktopPointerSurface)pointerField.GetValue(child);
                Application.DoEvents();
                var iconPoint = new Point(overlap.Left + 7, overlap.Top + 7);
                var clearPoint = new Point(size.Left + 84, size.Top + 84);
                uint key, flags;
                byte alpha;
                Verify(surface.Visible && GetLayeredWindowAttributes(surface.Handle, out key, out alpha, out flags) && alpha == 1,
                    "pointer surface is visually transparent");
                bool uncovered = HitTargets(parent, iconPoint, icons, clearPoint, surface);
                if (uncovered) Verify(true, "actual native hit targets include the icon view in a hole and the widget elsewhere");
                Verify(DesktopNative.IsBelowIcons(child.Handle, layer), "widget drawing stays below the icon view during interaction");
                InvokePointer(surface, "OnMouseDoubleClick", new Point(84, 84));
                var done = WidgetFace.DoneBounds(child.ClientRectangle);
                Verify(ReceivesPoint(parent, surface.PointToScreen(new Point(done.Left + 14, done.Top + 14)), surface),
                    "floating completion button has an active native hit area");
                var hit = new Point(done.Left + 14, done.Top + 14);
                var original = child.Bounds;
                InvokePointer(surface, "OnMouseLeave", hit);
                InvokePointer(surface, "OnMouseDown", hit);
                InvokePointer(surface, "OnMouseUp", hit);
                Verify(completed == null, "hidden completion does not accept clicks");
                bool reduced = Motion.Reduce;
                Motion.Reduce = true;
                InvokePointer(surface, "OnMouseEnter", hit);
                InvokePointer(surface, "OnMouseDown", hit);
                InvokePointer(surface, "OnMouseUp", new Point(70, 80));
                Verify(completed == null, "leaving the completion button cancels a click");
                InvokePointer(surface, "OnMouseDown", hit);
                InvokePointer(surface, "OnMouseUp", hit);
                InvokePointer(surface, "OnMouseLeave", hit);
                Motion.Reduce = reduced;
                Verify(child.Bounds == original, "hover leaves the widget in place");
                Verify(opened == task.Id && completed == task.Id, "normal mode can open and complete via the pointer surface");
                pointerUpdate.Invoke(child, new object[] { parent.Handle, null });
                Verify(!surface.Visible && ReceivesPoint(parent, clearPoint, icons) &&
                    (!uncovered || WindowFromPoint(clearPoint) == icons.Handle), "unverified icon regions hide the pointer surface");

                typeof(DesktopWidgets).GetField("host", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(manager, layer);
                apply.Invoke(child, new object[] { task, null, defaults, DateTime.UtcNow, true });
                pointerUpdate.Invoke(child, new object[] { parent.Handle, exclusions });
                InvokePointer(surface, "OnMouseDown", new Point(85, 85));
                InvokePointer(surface, "OnMouseMove", new Point(145, 120));
                InvokePointer(surface, "OnMouseUp", new Point(145, 120));
                Verify(saved != null && saved.X == size.X + 60 && saved.Y == size.Y + 35,
                    "edit mode moves a widget and saves its new screen position");

                pointerUpdate.Invoke(child, new object[] { parent.Handle, exclusions });
                InvokePointer(surface, "OnMouseDown", new Point(size.Width - 9, size.Height - 9));
                InvokePointer(surface, "OnMouseUp", new Point(size.Width + 21, size.Height + 11));
                Verify(saved.Width == size.Width + 30 && saved.Height == size.Height + 20,
                    "edit mode resizes a widget and saves its dimensions");

                apply.Invoke(child, new object[] { task, null, defaults, DateTime.UtcNow, false });
                pointerUpdate.Invoke(child, new object[] { parent.Handle, exclusions });
                var locked = saved;
                InvokePointer(surface, "OnMouseDown", new Point(85, 85));
                InvokePointer(surface, "OnMouseUp", new Point(145, 120));
                Verify(saved == locked, "normal mode preserves the locked layout");
                place.Invoke(child, new object[] { default(DesktopNative.ShellLayer), size });
                Verify(!child.Visible && !surface.Visible, "widget and its pointer surface hide when the desktop layer is unavailable");
            }
        }
    }

    private static void InvokePointer(Form surface, string method, Point point)
    {
        typeof(Control).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(surface, new object[] { new MouseEventArgs(MouseButtons.Left, method == "OnMouseDoubleClick" ? 2 : 1,
                point.X, point.Y, 0) });
    }
}
