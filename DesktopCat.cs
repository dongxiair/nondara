using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace nondara
{
    // One non-activating layered surface for both the cat and its current notice.
    // During the short entrance, even opaque pixels let clicks reach the window below.
    internal sealed class DesktopCat : Form
    {
        private readonly LayeredWidgetSurface surface = new LayeredWidgetSurface();
        private readonly KittenClock frames;
        private readonly Stopwatch watch = Stopwatch.StartNew();
        private readonly Random random = new Random();
        private readonly CatActivities activities = new CatActivities();
        private readonly float scale;
        private readonly Size catSize;
        private CatEntrance entrance;
        private PortalFold fold;
        private Rectangle perch, slot, held;
        private bool awaitingIntro, automaticHome;
        private double launched, elapsed;
        private Point anchor, at, startDrag, beforeDrag;
        private int walkFrom, walkTo, activity, queued;
        private Rectangle area, bubble, cat;
        private CatPose pose, tap;
        private int lastFrame = -1, lastSample = -1;
        private KittenStrip strip, returning;
        private const double ReturnTime = .053;
        private double start, returnStart, duration, nextBehavior, expires, nextUrgency;
        private bool animated, locked, urgent, faceRight, light, first = true, occluded;
        private bool touching, hovering, moved, busy, bubbleAbove, failed;
        private PetAction hot, pressed;
        private PetMessage message;
        private string details;

        internal event Action<Point> PositionSaved;
        internal event Action ContextRequested, OpenRequested;
        internal event Action<PetMessage, PetAction> Invoked;
        internal event Action<Exception> Failed;
        internal PetMessage ActiveNotice { get { return message; } }
        internal Point Position { get { return at; } }
        internal Size NaturalSize { get { return catSize; } }
        internal bool Playing { get { return frames.Enabled; } }
        internal bool WaitingForIntro { get { return awaitingIntro; } }
        internal bool Entering { get { return entrance != null; } }
        internal bool InSidebar { get { return !perch.IsEmpty; } }
        internal bool CanPlay { get { return animated && !Entering && !awaitingIntro && message == null && !failed && !IsDisposed && Visible; } }
        internal bool Faulted { get { return failed; } }
        internal CatPose Pose { get { return pose; } }
        internal Rectangle BubbleBounds { get { return bubble; } }
        private double Now { get { return watch.Elapsed.TotalSeconds; } }

        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr handle);
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point position);
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, int flags);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after,
            int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr handle);

        internal bool CanNotify()
        {
            if (failed || !Visible || !IsHandleCreated || !IsWindowVisible(Handle) || !IsWindowEnabled(Handle)) return false;
            const int cloaked = 14;
            int flags;
            return Ui.DwmGetWindowAttribute(Handle,cloaked,out flags,sizeof(int)) != 0 || flags == 0;
        }

        internal DesktopCat(int dpi)
        {
            scale = Math.Min(2.5f, Math.Max(.85f, dpi / 100f));
            catSize = new Size(Px(152), Px(140));
            Text = Brand.Name + " · " + Brand.Pet;
            AccessibleName = Brand.Pet;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.StandardDoubleClick | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            frames = new KittenClock(this,()=>Now-(Entering ? launched : returnStart),Advance);
        }

        private int Px(int n) { return (int)Math.Round(n*scale); }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08080080; // WS_EX_NOACTIVATE | WS_EX_LAYERED | WS_EX_TOOLWINDOW
                if (Entering) cp.ExStyle |= 0x20; // WS_EX_TRANSPARENT on a layered window
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; }
            base.WndProc(ref m);
        }

        // Stay inside the coat through both a low roll and the gap between
        // the hind paws at the top of a jump, including on a small sidebar.
        internal static Point CoatPoint(Size size)
        {
            return new Point(size.Width/2,size.Height*2/3);
        }

        internal static Point Constrain(Point pt, Size size, Rectangle work)
        {
            return new Point(Math.Max(work.Left,Math.Min(pt.X,work.Right-size.Width)),
                Math.Max(work.Top,Math.Min(pt.Y,work.Bottom-size.Height)));
        }

        private void SetHome(Rectangle work)
        {
            area = work;
            anchor = at = Constrain(new Point(work.Right-catSize.Width-Px(39),
                work.Bottom-catSize.Height-Px(12)),catSize,work);
        }

        private Rectangle LocalWorkArea()
        {
            return InSidebar ? Screen.FromRectangle(perch).WorkingArea : Screen.FromPoint(at).WorkingArea;
        }

        private IntPtr WindowOverCoat()
        {
            var body = CurrentBody();
            var center = CoatPoint(body.Size);
            center.Offset(body.Location);
            return WindowFromPoint(center);
        }

        // During WM_SIZE Windows can finish restacking owned windows *after*
        // the pet moved. Set the ordinary (non-topmost) order once the message
        // returns. A different app covering the manager should stay in front.
        private void RestoreLayer()
        {
            if (Disposing || IsDisposed || failed || !Visible || !IsHandleCreated ||
                Entering || awaitingIntro || message!=null || touching) return;
            var cover = WindowOverCoat();
            if (cover==Handle) return;
            const int root = 2;
            if (InSidebar && (Owner==null || !Owner.IsHandleCreated ||
                GetAncestor(cover,root)!=Owner.Handle)) return;
            const uint noMoveOrSize = 3, noActivate = 0x10, noOwnerOrder = 0x200;
            SetWindowPos(Handle,IntPtr.Zero,0,0,0,0,noMoveOrSize | noActivate | noOwnerOrder);
            occluded = WindowOverCoat()!=Handle;
            Rate();
        }

        private Rectangle CurrentBody()
        {
            if (Entering) return entrance.ScreenBody(elapsed);
            if (InSidebar && moved) return held;
            return InSidebar ? perch : new Rectangle(at,catSize);
        }

        private CatEntrance Route(Rectangle from, Rectangle to, bool folding, bool jump)
        {
            int ceiling = Math.Min(Screen.FromRectangle(from).WorkingArea.Top,Screen.FromRectangle(to).WorkingArea.Top);
            int cel = Entering ? entrance.Cel(elapsed) : lastFrame;
            bool direction = Entering ? entrance.Facing(elapsed) : faceRight;
            return new CatEntrance(from,to,catSize,ceiling,cel,direction,folding,jump);
        }

        private void BeginTrip(CatEntrance route, PortalFold portal = null)
        {
            ReleaseFold();
            fold = portal;
            entrance = route;
            awaitingIntro = occluded = hovering = false;
            elapsed = 0;
            if (IsHandleCreated) UpdateStyles();
            DrawFrame();
            launched = Now;
            Rate();
            frames.Resync();
        }

        // Record the destination separately from the currently painted cat.
        // Duplicate layout events must not restart a jump. A changed destination
        // starts at the actual drawing, even if the previous trip has not landed.
        internal void Place(Form manager, Rectangle space)
        {
            if (failed || IsDisposed || Disposing) return;
            bool dock = space.Width>0 && space.Height>0;
            if (!dock && Entering && !InSidebar) return;
            Form owner = dock ? manager : null;
            if (!awaitingIntro && slot==space && Owner==owner &&
                (first || Entering || (Visible && IsHandleCreated && IsWindowVisible(Handle)))) return;

            bool switching = InSidebar!=dock;
            // Nothing was on the desktop during the intro. Keep the saved
            // desktop point for the next departure, never as a fictitious origin.
            var from = awaitingIntro ? Rectangle.Empty : CurrentBody();
            if (switching && touching)
            {
                // A hotkey can open the manager while the mouse still holds
                // the pet. Finish the old grip before changing its coordinate space.
                if (InSidebar) moved = false;
                ReleaseGrip();
                Capture = false;
            }
            slot = space;
            perch = dock ? CatEntrance.PerchBounds(space,catSize) : Rectangle.Empty;
            if (Owner!=owner) Owner = owner;
            if (first) return;
            if (dock && automaticHome) SetHome(LocalWorkArea());
            if (switching && message==null) at = anchor;
            var destination = dock ? perch : new Rectangle(at,catSize);
            bool move = !from.IsEmpty && (Math.Abs(from.Left-destination.Left)>1 ||
                Math.Abs(from.Top-destination.Top)>1 || from.Size!=destination.Size);
            if (move && (dock || manager.WindowState==FormWindowState.Minimized) &&
                animated && message==null && !touching && Motion.Enabled)
            {
                BeginTrip(Route(from,destination,false,switching));
                return;
            }

            bool interrupted = Entering || awaitingIntro;
            if (interrupted) ClearEntrance();
            if ((switching || interrupted) && message==null && !touching)
            {
                lastFrame = -1;
                SetPose(CatPose.Idle,0);
            }
            occluded = false;
            DrawFrame();
            Rate();
            if ((switching || interrupted) && IsHandleCreated && !failed) BeginInvoke(new Action(RestoreLayer));
        }

        internal void WaitForIntro()
        {
            if (touching || message!=null || failed || IsDisposed) return;
            if (Entering) ClearEntrance();
            awaitingIntro = true;
            frames.Stop();
            if (Visible) Hide();
        }

        internal void JoinIntro(StartupIntro intro, Rectangle space)
        {
            if (!awaitingIntro || Visible || failed || space.Width<=0 || space.Height<=0) return;
            // The startup jump faces left. Keep the coat and tail on the
            // same side when the last cel hands off to the live pet.
            if (animated) faceRight = false;
            // A reminder may take over while the cover is still on screen.
            intro.SetCompanion(space,catSize,animated,faceRight,
                () => awaitingIntro && !Visible && !failed && !IsDisposed);
        }

        internal void Launch(Form manager)
        {
            if (!InSidebar || !animated || message!=null || failed || touching ||
                awaitingIntro || !Motion.Enabled || Owner!=manager) return;
            var jump = Route(CurrentBody(),new Rectangle(at,catSize),true,true);
            Owner = null;
            // Capture while the original form is still visible. If print support
            // is unavailable, the kitten can still make the same jump.
            PortalFold portal = null;
            try { portal = new PortalFold(manager,perch,jump); }
            catch (ExternalException) { }
            catch (ArgumentException) { }
            catch (OutOfMemoryException) { }
            slot = perch = Rectangle.Empty;
            BeginTrip(jump,portal);
        }

        private void ReleaseFold()
        {
            if (fold == null) return;
            fold.Dispose();
            fold = null;
        }

        private void ClearEntrance()
        {
            awaitingIntro = false;
            ReleaseFold();
            if (Entering)
            {
                entrance = null;
                if (IsHandleCreated) UpdateStyles();
            }
            lastFrame = -1;
            occluded = false;
        }

        internal void FinishEntrance()
        {
            if (!Entering || failed || IsDisposed) return;
            ClearEntrance();
            SetPose(CatPose.Idle,0);
            DrawFrame();
            if (InSidebar && !failed) RestoreLayer();
        }

        internal void Configure(AppData data)
        {
            bool motion = data.PetMotion && !data.ReduceMotion && Motion.Enabled;
            bool stopWalking = (!locked && data.PetLocked) || activity != data.PetActivity || motion != animated;
            bool different = first || light != Ui.IsLight || stopWalking;
            activity = data.PetActivity;
            locked = data.PetLocked;
            light = Ui.IsLight;
            animated = motion;
            if (!animated && Entering) ClearEntrance();
            if (first)
            {
                var saved = new Point(data.PetX.GetValueOrDefault(),data.PetY.GetValueOrDefault());
                var display = Screen.FromPoint(saved);
                automaticHome = !data.PetX.HasValue || !data.PetY.HasValue || !display.Bounds.Contains(saved);
                if (automaticHome) SetHome(InSidebar ? LocalWorkArea() : Screen.PrimaryScreen.WorkingArea);
                else
                {
                    area = display.WorkingArea;
                    anchor = at = Constrain(saved,catSize,area);
                }
                first = false;
                SetPose(CatPose.Idle,0);
            }
            else if (stopWalking)
            {
                if (locked)
                {
                    anchor = at;
                    if (data.PetX==at.X && data.PetY==at.Y) automaticHome = false;
                }
                SetPose(message == null ? CatPose.Idle : message.Urgent ? CatPose.Urgent : CatPose.Notify, 2.2);
            }
            if (different) DrawFrame();
            Rate();
        }

        internal void ResetHome()
        {
            if (Entering || awaitingIntro) ClearEntrance();
            automaticHome = false;
            SetHome(LocalWorkArea());
            SetPose(CatPose.Jump, 1.1);
            DrawFrame();
        }

        internal void Display(PetMessage current, int waiting, bool urgentTask)
        {
            if (failed || IsDisposed || busy) return;
            if (awaitingIntro || Entering)
            {
                // A real reminder always wins. Periodic refreshes must not probe the
                // still-empty landing spot or bring up a second copy of the pet.
                if (current == null) return;
                ClearEntrance();
            }
            double t = Now;
            bool changed = current != message;
            bool repaint = changed || queued != waiting || !Visible || WindowState == FormWindowState.Minimized ||
                (IsHandleCreated && !IsWindowVisible(Handle));
            if (!touching)
            {
                var work = Screen.FromPoint(at).WorkingArea;
                if (work != area)
                {
                    area = work;
                    anchor = at = Constrain(at,catSize,area);
                    SetPose(CatPose.Idle,0);
                    repaint = true;
                }
            }
            message = current;
            queued = waiting;
            if (changed)
            {
                hot = pressed = PetAction.None;
                expires = t + 19;
                if (current != null)
                {
                    occluded = false;
                    SetPose(current.Urgent ? CatPose.Urgent : CatPose.Notify, 3.1);
                }
                else if (pose != CatPose.Celebrate) SetPose(CatPose.Idle,0);
            }
            if (message != null)
            {
                if (hovering || touching || pressed != PetAction.None) expires = Math.Max(expires,t+10);
                if (t >= expires)
                {
                    if (Invoked != null) Invoked(message,PetAction.None);
                    return;
                }
                string content = message.Title + "\n" + message.Detail + message.Urgent + message.DelayMinutes;
                if (details != content) { details = content; repaint = true; }
            }
            else if (Visible && IsHandleCreated)
            {
                // Probe the coat rather than a transparent corner of the window.
                if (InSidebar && !touching) RestoreLayer();
                bool covered = WindowOverCoat() != Handle;
                if (occluded && !covered) repaint = true;
                occluded = covered;
            }
            if (urgentTask && current == null && !touching && (!urgent || t >= nextUrgency) && pose == CatPose.Idle)
            {
                SetPose(CatPose.Urgent, 2.5);
                nextUrgency = t + (activity == 2 ? 95 : activity == 1 ? 225 : 600);
                repaint = true;
            }
            urgent = urgentTask;
            if (!animated && pose != CatPose.Idle && t >= start + duration && current == null)
            {
                SetPose(CatPose.Idle,0);
                repaint = true;
            }
            if (repaint) DrawFrame();
            Rate();
        }

        private void Rate()
        {
            if (IsDisposed || Disposing || failed) return;
            frames.Enabled = animated && !awaitingIntro && Visible &&
                (Entering || !occluded || hovering || touching || message != null);
        }

        private void SetPose(CatPose value, double length)
        {
            double now = Now;
            var lead = animated && lastFrame>=0 && pose != CatPose.Idle && now<start+duration ?
                KittenFilm.ReturnFrom(lastFrame) : null;
            // Line up the last recovery frame and the new action on one clock.
            double delay=lead==null ? 0 : Math.Round(lead.Length*ReturnTime*KittenStrip.Fps)/KittenStrip.Fps;
            returning = delay==0 ? null : new KittenStrip(delay,t=>lead[(int)(t*lead.Length/delay)]);
            pose = value;
            returnStart = now;
            start = now + delay;
            duration = length;
            float unit = Math.Min(catSize.Width/(float)Calico.Width,catSize.Height/(float)Calico.Height);
            strip = animated ? KittenStrip.Action(value,length,Math.Abs(walkTo-walkFrom)/unit) : null;
            if (pose == CatPose.Idle)
            {
                double span = activity == 0 ? 105 : activity == 1 ? 35 : 13;
                nextBehavior = start + span * (.68 + .80 * random.NextDouble());
            }
            Rate();
            frames.Resync();
        }

        internal void Celebrate()
        {
            if (Entering || awaitingIntro) ClearEntrance();
            SetPose(CatPose.Celebrate,1.55);
            DrawFrame();
        }

        internal void PlayAction(CatPose value)
        {
            if (!CanPlay || touching) return;
            double length = CatActivities.Seconds(value);
            occluded = false;
            SetPose(value,length);
            DrawFrame();
        }

        private void ChooseBehavior()
        {
            CatPose choice = activities.Next(random,activity,locked || InSidebar);
            if (choice == CatPose.Walk || choice == CatPose.Run)
            {
                int reach = Px(activity == 1 ? 92 : 186);
                walkFrom = at.X;
                walkTo = Constrain(new Point(anchor.X + random.Next(-reach,reach+1), at.Y),catSize,area).X;
                if (Math.Abs(walkFrom-walkTo) > Px(34))
                {
                    faceRight = walkTo > walkFrom;
                    bool running = choice == CatPose.Run;
                    SetPose(choice, .51 + Math.Max(running ? .45 : .73, Math.Abs(walkTo-walkFrom)/(scale*(running ? 185 : 92))));
                    return;
                }
                // A short stride near a screen edge would look like skating.
                choice = activities.Next(random,activity,locked || InSidebar);
                if (choice == CatPose.Walk || choice == CatPose.Run) choice = CatPose.Stretch;
            }
            SetPose(choice,CatActivities.Seconds(choice));
        }

        private CatSample FrameAt(double t)
        {
            if (!animated) return new CatSample(KittenFilm.Frame(pose,0,0,duration,0,false));
            if (returning!=null && t<start)
                return returning.At(t-returnStart);
            return strip.At(t-start);
        }

        private void Advance()
        {
            if (busy || failed || !animated || !Visible || IsDisposed) return;
            double t = Now;
            if (Entering)
            {
                if (!Motion.Reduce && t-launched<entrance.Duration &&
                    KittenStrip.Tick(t-launched)==KittenStrip.Tick(elapsed)) return;
                elapsed = t-launched>=entrance.Duration ? entrance.Duration :
                    KittenStrip.Tick(t-launched)/(double)KittenStrip.Fps;
                if (elapsed>=PortalFold.End) ReleaseFold();
                if (elapsed>=entrance.Duration || Motion.Reduce)
                {
                    // Only adopt the new facing after landing. A skipped or
                    // interrupted jump must preserve the existing touch zones.
                    if (elapsed>=entrance.Duration) faceRight = entrance.Right;
                    FinishEntrance();
                }
                else DrawFrame();
                return;
            }
            if (!InSidebar && !touching && (pose == CatPose.Walk || pose == CatPose.Run))
            {
                double seconds=KittenStrip.Tick(t-start)/(double)KittenStrip.Fps;
                float k = KittenFilm.Travel((float)Math.Min(1,seconds/duration),duration);
                at.X = (int)Math.Round(walkFrom + (walkTo-walkFrom)*k);
            }
            if (returning != null && t>=start) returning = null;
            if (pose != CatPose.Idle && t >= start+duration)
            {
                if (pose == CatPose.Celebrate && message != null) SetPose(CatPose.Notify,2.3);
                else SetPose(CatPose.Idle,0);
            }
            if (pose == CatPose.Idle && !hovering && !touching && message == null && t >= nextBehavior) ChooseBehavior();
            if (lastSample != FrameAt(t).Id || (!InSidebar && at.X != Left+cat.Left)) DrawFrame();
        }

        private void DrawFrame()
        {
            if (IsDisposed || Disposing || busy || failed || first || awaitingIntro) return;
            busy = true;
            bool retry = false;
            try
            {
                var body = Entering ? new Rectangle(entrance.Location(elapsed),catSize) : CurrentBody();
                var total = Entering ? entrance.Surface(elapsed) : body;
                if (fold != null) total = Rectangle.Union(fold.Surface(elapsed),total);
                bubble = Rectangle.Empty;
                if (message != null)
                {
                    var size = new Size(Px(NoticeBubble.Width),Px(NoticeBubble.Height));
                    var work = InSidebar ? Screen.FromRectangle(body).WorkingArea : area;
                    bubbleAbove = body.Top-work.Top >= size.Height+Px(6);
                    int y = bubbleAbove ? body.Top-size.Height-Px(2) : body.Bottom+Px(4);
                    var point = Constrain(new Point(body.X+body.Width/2-size.Width/2,y),size,work);
                    bubble = new Rectangle(point,size);
                    total = Rectangle.Union(body,bubble);
                    bubble.Offset(-total.X,-total.Y);
                }
                cat = new Rectangle(body.X-total.X,body.Y-total.Y,body.Width,body.Height);
                if (!IsHandleCreated) Bounds = total;
                bool raise = Entering || message != null;
                if (TopMost != raise) TopMost = raise;
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                if (Visible && !IsWindowVisible(Handle)) Hide();
                // Moving Bounds first lets DWM display the previous bitmap at
                // the new origin. Commit the pixels, size and position together.
                if (!surface.Draw(Handle,total.Size,g => PaintFrame(g,total.Location),total.Location))
                    throw new InvalidOperationException("无法绘制" + Brand.Pet + "。");
                // UpdateLayeredWindow may omit WM_WINDOWPOSCHANGED. Refresh the
                // WinForms coordinates for dragging, hit testing and starlight.
                if (Bounds != total) UpdateBounds();
                if (!Visible) Show();
                if (!IsWindowVisible(Handle))
                    throw new InvalidOperationException("无法显示" + Brand.Pet + "。");
            }
            catch (Exception error)
            {
                // A failed large transition surface should never disable reminders
                // or leave an invisible input layer stretched across the display.
                if (Entering)
                {
                    ClearEntrance();
                    SetPose(CatPose.Idle,0);
                    retry = true;
                }
                else
                {
                    failed = true;
                    frames.Stop();
                    Hide();
                    if (Failed != null) Failed(error);
                }
            }
            finally { busy = false; }
            if (retry) DrawFrame();
        }

        private void PaintFrame(Graphics g, Point origin)
        {
            if (Entering)
            {
                if (fold != null)
                {
                    var state = g.Save();
                    g.TranslateTransform(-origin.X,-origin.Y);
                    fold.Paint(g,elapsed);
                    g.Restore(state);
                }
                g.TranslateTransform(cat.Left,cat.Top);
                entrance.Paint(g,elapsed);
                return;
            }
            var sample = FrameAt(Now);
            lastFrame = sample.Key;
            lastSample = sample.Id;
            Calico.PaintSample(g,cat,sample,faceRight);
            if (message == null) return;
            float tail = (cat.X + cat.Width * .5f - bubble.X) * NoticeBubble.Width / bubble.Width;
            NoticeBubble.Paint(g,bubble,bubbleAbove,tail,message,queued,light,hot,pressed);
        }

        private PetAction Hit(Point point)
        {
            if (message == null || !bubble.Contains(point)) return PetAction.None;
            return NoticeBubble.Hit(new PointF((point.X-bubble.X)*(float)NoticeBubble.Width/bubble.Width,
                (point.Y-bubble.Y)*(float)NoticeBubble.Height/bubble.Height),message);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            if (Entering || awaitingIntro) return;
            hovering = true;
            if (busy || failed) return;
            if (message == null && !touching && animated && pose == CatPose.Idle && Now>=start)
                SetPose(CatPose.Curious,CatActivities.Seconds(CatPose.Curious));
            Rate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovering = false;
            hot = PetAction.None;
            if (!touching) pressed = PetAction.None;
            if (!animated || message != null) DrawFrame();
            Rate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (Entering || awaitingIntro) return;
            if (e.Button == MouseButtons.Right)
            {
                if (ContextRequested != null) ContextRequested();
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            pressed = Hit(e.Location);
            if (pressed != PetAction.None)
            {
                Capture = true;
                DrawFrame();
                return;
            }
            if (!cat.Contains(e.Location)) return;
            if (e.Clicks > 1)
            {
                if (OpenRequested != null) OpenRequested();
                return;
            }
            touching = true;
            moved = false;
            tap = CatActivities.Touch((e.X-cat.Left)/(float)cat.Width,(e.Y-cat.Top)/(float)cat.Height,faceRight);
            beforeDrag = InSidebar ? perch.Location : at;
            startDrag = PointToScreen(e.Location);
            Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (busy || failed) return;
            var current = Hit(e.Location);
            bool changed = hot != current;
            hot = current;
            if (touching && !locked && message==null && e.Button == MouseButtons.Left)
            {
                var pt = PointToScreen(e.Location);
                var delta = new Size(pt.X-startDrag.X,pt.Y-startDrag.Y);
                if (!moved && Math.Abs(delta.Width)+Math.Abs(delta.Height) < Px(5)) return;
                if (!moved && CanPlay) SetPose(CatPose.Carry,double.PositiveInfinity);
                moved = true;
                var work = Screen.FromPoint(pt).WorkingArea;
                if (InSidebar)
                    held = new Rectangle(Constrain(beforeDrag+delta,perch.Size,work),perch.Size);
                else
                {
                    area = work;
                    at = Constrain(beforeDrag+delta,catSize,area);
                }
                changed = true;
            }
            if (changed) DrawFrame();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            var action = pressed;
            pressed = PetAction.None;
            bool pet = touching && !moved && message == null && cat.Contains(e.Location);
            ReleaseGrip();
            Capture = false;
            if (pet)
            {
                if (animated) PlayAction(tap);
                else { SetPose(CatPose.Pat,1.5); DrawFrame(); }
            }
            else if (action != PetAction.None && Hit(e.Location) == action && Invoked != null)
                Invoked(message,action);
            else DrawFrame();
        }

        private void ReleaseGrip()
        {
            bool dropped = touching && moved;
            touching = moved = false;
            if (!dropped) return;
            if (InSidebar)
            {
                // A tug on the sidebar cat is play, not a change of desktop home.
                if (animated && message==null && Motion.Enabled && held!=perch)
                    BeginTrip(Route(held,perch,false,false));
                else
                {
                    if (pose==CatPose.Carry) SetPose(CatPose.Idle,0);
                    DrawFrame();
                }
                held = Rectangle.Empty;
                return;
            }
            anchor = at;
            automaticHome = false;
            if (pose == CatPose.Carry) SetPose(CatPose.Idle,0);
            if (PositionSaved != null) PositionSaved(at);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (Capture || (!moved && (Control.MouseButtons & MouseButtons.Left) == 0)) return;
            ReleaseGrip();
            pressed = PetAction.None;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ReleaseFold();
                frames.Dispose();
                surface.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
