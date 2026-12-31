using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace nondara
{
    // A single cover draws the clock, wordmark and pet. Only after landing
    // does the interactive layered window take over, at the same device pixels.
    internal sealed class StartupIntro : Control
    {
        internal const int Duration = 2800;
        internal int Milliseconds { get { return jump == null ? 1950 : Duration; } }
        private const float Gather = 1.0f;
        private readonly Control sidebar, main;
        private readonly Bitmap artwork; // Owned by MainWindow, shared with BrandTitle.
        private readonly Motion timeline;
        private readonly Action finish;
        private readonly Color honey = Ui.IsLight ? Ui.Hex("#C67935") : Ui.Hex("#FFCA83");
        private Bitmap dashboard;
        private Func<bool> waiting;
        private Rectangle seat;
        private bool facing;
        private CatEntrance jump;
        private KittenStrip look;

        internal StartupIntro(Control sidebar, Control main, Bitmap artwork, Action finish)
        {
            this.sidebar = sidebar;
            this.main = main;
            this.artwork = artwork;
            this.finish = finish;
            timeline = new Motion(this, 0, Advance);
            BackColor = Ui.Back;
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            AccessibleName = Brand.Name + "启动动画，点击或按 Esc 跳过";
            TabStop = false;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Opaque, true);
        }

        // Use the high-resolution frame from the same icon embedded by /win32icon.
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint PrivateExtractIcons(string file, int index, int width, int height,
            out IntPtr icon, IntPtr id, uint count, uint flags);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr handle);

        internal static Bitmap ReadArtwork(Icon fallback)
        {
            IntPtr handle;
            uint count = PrivateExtractIcons(Application.ExecutablePath, 0, 256, 256, out handle, IntPtr.Zero, 1, 0);
            if (count != 1 || handle == IntPtr.Zero) return fallback.ToBitmap();
            try
            {
                using (var icon = Icon.FromHandle(handle)) return icon.ToBitmap();
            }
            finally { DestroyIcon(handle); }
        }

        private float Unit { get { return Math.Min(Ui.Px(166), Math.Min(Height*.224f, Width*.174f)); } }
        private float SealHeight { get { return Unit*.78f; } }
        private float SealY { get { return Height*.5f + Unit*.67f; } }

        private float SealCenter
        {
            get { return Width*.5f + (jump == null ? 0 : (jump.ScreenBody(0).Width + SealHeight*.07f)*.5f); }
        }

        internal void SetCompanion(Rectangle slot, Size natural, bool animate, bool right, Func<bool> stillWaiting)
        {
            if (slot.Width <= 0 || slot.Height <= 0) return;
            seat = CatEntrance.PerchBounds(slot, natural);
            facing = right;
            waiting = stillWaiting;
            if (!animate) return;

            // The artwork starts on the left of the seal, already on its paws.
            // Give the launch and landing a common baseline even at mixed DPI.
            float h = SealHeight;
            float scale = Math.Min(1, h*1.15f / natural.Height);
            int w = (int)Math.Round(natural.Width*scale), bodyHeight = (int)Math.Round(natural.Height*scale);
            int left = (int)Math.Round((Width - h*(1.41f+.07f) - w)*.5f);
            int floor = (int)Math.Round(SealY + h*.5f + bodyHeight*.072f);
            var start = new Rectangle(left, floor-bodyHeight, w, bodyHeight);
            jump = new CatEntrance(start, seat, natural, 0, KittenFilm.Sit, false, false, true);
            look = new KittenStrip(Gather, KittenFilm.Sit, key =>
            {
                key(.10, 1); key(.17, 2); key(.24, 3); key(.31, KittenFilm.Sit);
                key(.43, 4); key(.52, 5); key(.60, 6); key(.68, 7);
                key(.76, 7); key(.83, 6); key(.90, 5); key(.95, 4); key(1, KittenFilm.Sit);
            });
        }

        internal void Play()
        {
            Focus();
            // Present the opening pose first. Preparing all the native controls
            // for the crossfade can otherwise skip the end of the hand sweep.
            Refresh();
            CaptureDashboard();
            timeline.Animate(0, 1, Milliseconds, linear: true);
        }

        private void Advance()
        {
            if (timeline.Value >= 1) finish();
            else Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) finish();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && dashboard != null) dashboard.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            PaintFrame(e.Graphics, timeline.Value);
        }

        internal void PaintFrame(Graphics g, float t)
        {
            if (Width <= 0 || Height <= 0) return;
            float seconds = t * Milliseconds / 1000f;
            float travel = BrandLettering.Ease(seconds, 1.27f, jump == null ? 1.83f : 2.03f);
            // Wait for the lettering to clear the dashboard's title and date.
            float reveal = jump == null ? BrandLettering.Ease(seconds, 1.72f, 1.95f)
                : BrandLettering.Ease(seconds, 1.89f, 2.37f);

            var state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(BackColor);
            if (reveal > 0 && dashboard != null)
            {
                g.DrawImageUnscaled(dashboard, Point.Empty);
                if (jump == null && waiting != null && waiting())
                    Calico.PaintFrame(g,seat,KittenFilm.Sit,facing);
                if (reveal < 1)
                    using (var veil = new SolidBrush(Color.FromArgb((int)(255*(1-reveal)),BackColor)))
                        g.FillRectangle(veil,ClientRectangle);
            }

            // Lift the seal before moving it across the kitten's raised tail.
            PaintClock(g, seconds);
            float h = SealHeight;
            var target = BrandTitle.Seal;
            float bend = .65f*travel*(1-travel);
            float x = SealCenter + (target.Left + target.Width*.5f - SealCenter)*(travel-bend);
            float y = SealY + (target.Top + target.Height*.5f - SealY)*(travel+bend);
            BrandLettering.Paint(g, x, y, h+(target.Height-h)*travel, (seconds-.12f)/.84f);

            if (jump != null && waiting()) PaintJump(g, seconds);
            g.Restore(state);
        }

        private void PaintJump(Graphics g, float seconds)
        {
            if (seconds < Gather)
            {
                Calico.PaintSample(g, jump.ScreenBody(0), look.At(seconds), false);
                return;
            }
            if (seconds >= Duration/1000f-.04f)
            {
                Calico.PaintFrame(g,seat,KittenFilm.Sit,facing);
                return;
            }
            // Use the same route, complete cels and contact lights as the live pet.
            // Sample the body at 30 Hz, but keep its trajectory continuous
            // between drawings even when the display refreshes more often.
            double phase = (seconds-Gather)/(Duration/1000d-Gather-.04);
            double time = phase*jump.Duration;
            Point p = jump.Location(time);
            var saved = g.Save();
            g.TranslateTransform(p.X,p.Y);
            jump.Paint(g,time);
            g.Restore(saved);
        }

        internal void CaptureDashboard()
        {
            if (Width < 1 || Height < 1 || sidebar.Width < 1 || main.Width < 1) return;
            if (dashboard != null) dashboard.Dispose();
            dashboard = new Bitmap(Width, Height, PixelFormat.Format32bppRgb);
            sidebar.DrawToBitmap(dashboard, sidebar.Bounds);
            main.DrawToBitmap(dashboard, main.Bounds);
            // Keep the static header from showing through the travelling artwork.
            var cover = Rectangle.Inflate(Rectangle.Union(BrandTitle.Clock, BrandTitle.Seal), Ui.Px(4), Ui.Px(4));
            using (var surface = Graphics.FromImage(dashboard))
            using (var fill = new SolidBrush(sidebar.BackColor))
                surface.FillRectangle(fill, cover);
        }

        private static PointF Polar(PointF center, float radius, double degrees)
        {
            double angle = degrees*Math.PI/180;
            return new PointF(center.X + radius*(float)Math.Cos(angle), center.Y + radius*(float)Math.Sin(angle));
        }

        private void PaintClock(Graphics g, float seconds)
        {
            var target = BrandTitle.Clock;
            float flight = BrandLettering.Ease(seconds, 1.21f, jump == null ? 1.80f : 1.91f);
            float size = Unit*1.07f*(.88f + .14f*BrandLettering.Ease(seconds,0,.76f)
                - .02f*BrandLettering.Ease(seconds,.76f,1.03f));
            float startY = Height*.5f - Unit*(.54f + .08f*BrandLettering.Ease(seconds,0,.79f));
            float dx = target.Left + target.Width*.5f - Width*.5f;
            float dy = target.Top + target.Height*.5f - startY;
            float x = Width*.5f + dx*flight;
            float y = startY + dy*flight*(1 + .72f*(1-flight));
            size += (target.Width-size)*flight;
            var box = new RectangleF(x-size*.5f, y-size*.5f, size, size);

            var saved = g.Save();
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            float sweep = BrandLettering.Ease(seconds,.02f,.85f);
            if (seconds < 1.27f) PaintMinutes(g, new PointF(x,y), size, seconds, 60*sweep);
            if (seconds < 1.005f) PaintSweep(g, box, seconds, 360*sweep);
            else if (flight < 1) g.DrawImage(artwork, box);
            else g.DrawImage(artwork, target);

            // A small glint catches the sun on the last beat of the hands.
            float glint = BrandLettering.Ease(seconds,.76f,.95f)*(1-BrandLettering.Ease(seconds,.95f,1.16f));
            if (glint > 0)
                VectorInk.Star(g, Color.White, box.Left+size*.925f, box.Top+size*.071f, size*.071f*glint);
            g.Restore(saved);
        }

        // Work in the original 730-unit drawing. Reveal the real waves, rim
        // and sun while keeping the two printed hands out of the moving pair.
        private void PaintSweep(Graphics g, RectangleF box, float seconds, float sweep)
        {
            var state = g.Save();
            g.TranslateTransform(box.X,box.Y);
            g.ScaleTransform(box.Width/730,box.Height/730);
            if (sweep > .2f)
            {
                var clip = g.Save();
                if (sweep < 359.8f)
                    using (var sector = new GraphicsPath())
                    {
                        sector.AddPie(-165,-165,1060,1060,0,sweep);
                        g.SetClip(sector,CombineMode.Intersect);
                    }
                using (var hands = new GraphicsPath())
                {
                    hands.AddPolygon(new[] { new Point(305,110), new Point(471,110), new Point(471,293),
                        new Point(620,372), new Point(620,493), new Point(421,493), new Point(305,395) });
                    g.SetClip(hands,CombineMode.Exclude);
                }
                g.DrawImage(artwork,0,0,730,730);
                g.Restore(clip);
            }

            var hub = new PointF(391,355);
            float length = BrandLettering.Ease(seconds,.07f,.40f);
            float turn = BrandLettering.Ease(seconds,.09f,.87f);
            float settle = 1-BrandLettering.Ease(seconds,.87f,1.005f);
            if (length > 0)
            {
                using (var brush = new LinearGradientBrush(new RectangleF(338,125,242,352),
                    Ui.Hex("#FF9828"),Ui.Hex("#EF5A04"),105))
                using (var pen = new Pen(brush,59) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(pen, hub, Polar(hub,190*length,-90-305*(1-turn)+settle*7));
                    g.DrawLine(pen, hub, Polar(hub,184*length,26-64*(1-turn)+settle*2));
                }
            }
            float radius = 22 + 27*BrandLettering.Ease(seconds,0,.17f) - 8*BrandLettering.Ease(seconds,.17f,.30f);
            var pivot = new RectangleF(hub.X-radius,hub.Y-radius,radius*2,radius*2);
            using (var brush = new LinearGradientBrush(pivot,Ui.Hex("#FFE2A0"),Ui.Hex("#FF994F"),90))
                g.FillEllipse(brush,pivot);
            g.Restore(state);
        }

        private void PaintMinutes(Graphics g, PointF center, float size, float seconds, float beat)
        {
            float fade = 1-BrandLettering.Ease(seconds,.99f,1.27f);
            float r = size*.62f;
            float s = size/165;
            using (var glow = new GraphicsPath())
            {
                float radius = size*1.33f;
                glow.AddEllipse(center.X-radius,center.Y-radius,radius*2,radius*2);
                using (var wash = new PathGradientBrush(glow))
                {
                    wash.CenterColor = Color.FromArgb((int)(fade*(Ui.IsLight ? 24 : 28)),Ui.Hex("#FFAE52"));
                    wash.SurroundColors = new[] { Color.FromArgb(0,Ui.Hex("#FFAE52")) };
                    g.FillPath(wash,glow);
                }
            }
            using (var pen = VectorInk.Pen(honey,s))
                for (int i=0;i<60;i++)
                {
                    bool hour = i%5==0;
                    float lit = BrandLettering.Ease(beat,i-1,i+1);
                    float passing = lit*(1-BrandLettering.Ease(beat,i+1,i+7));
                    pen.Color = Color.FromArgb((int)(fade*((hour ? 86 : 33)+lit*25+passing*120)),
                        Ui.Blend(Ui.Dim,honey,Math.Max(passing,lit*.47f)));
                    pen.Width = s*(hour ? 1.75f : 1.1f);
                    float edge = r+s*((hour ? 8 : 3)+passing*5);
                    g.DrawLine(pen,Polar(center,r,i*6),Polar(center,edge,i*6));
                }

            for (int i=0; i<5; i++)
            {
                float light = (float)Math.Sin(Math.PI*BrandLettering.Ease(seconds,.1f*i,.1f*i+.74f));
                if (light <= 0) continue;
                var point = Polar(center,size*(i%2==0 ? .87f : .99f), 142+i*60);
                VectorInk.Star(g, Color.FromArgb((int)(185*light*fade),i%2==0 ? honey : Ui.Dim),
                    point.X,point.Y,s*(i%2==0 ? 5 : 3));
            }
        }
    }
}
