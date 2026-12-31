using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace nondara
{
    // The manager is hidden after the first frame. Its own print, the rim and
    // the kitten are then painted on the same click-through, per-pixel surface.
    internal sealed class PortalFold : IDisposable
    {
        private const double Gather = CatEntrance.Takeoff - .055;
        internal const double End = CatEntrance.Takeoff + .245;
        private readonly Rectangle window, wide, middle, narrow;
        private readonly RectangleF opening;
        private readonly float unit;
        private TextureBrush scene;

        [StructLayout(LayoutKind.Sequential)]
        private struct FrameBounds { internal int Left, Top, Right, Bottom; }

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out FrameBounds bounds, int size);

        internal PortalFold(Form manager, Rectangle perch, CatEntrance jump)
        {
            var client = manager.RectangleToScreen(manager.ClientRectangle);
            // Form.Bounds includes an invisible resize margin. Keep the content
            // anchored to the live client, including on a maximized window.
            const int extendedFrameBounds = 9;
            FrameBounds frame;
            int top = DwmGetWindowAttribute(manager.Handle,extendedFrameBounds,out frame,Marshal.SizeOf(typeof(FrameBounds))) == 0
                ? frame.Top : manager.Top;
            window = Rectangle.FromLTRB(client.Left,Math.Min(top,client.Top),client.Right,client.Bottom);
            unit = Math.Max(.6f,perch.Height/140f);
            float w = perch.Width*1.21f, h = perch.Height*1.28f;
            opening = new RectangleF(perch.Left+(perch.Width-w)/2,perch.Bottom-perch.Height*.52f-h/2,w,h);

            // The native surface only needs three sizes during the fold. Include
            // the airborne kitten until the last glint is gone, even on a left jump.
            var flight = new Rectangle(jump.Location(0),jump.Size);
            for (double t=CatEntrance.Takeoff;t<End;t+=.01)
                flight = Rectangle.Union(flight,new Rectangle(jump.Location(t),jump.Size));
            flight = Rectangle.Union(flight,new Rectangle(jump.Location(End),jump.Size));
            narrow = Rectangle.Union(Rectangle.Inflate(flight,2,2),Cover(.32));
            middle = Rectangle.Union(narrow,Cover(.195));
            wide = Rectangle.Union(middle,window);

            // Printing a whole form draws a legacy non-client frame. Print only
            // the app's own panels, with the same title colors as the live form.
            using (var image = new Bitmap(window.Width,window.Height,PixelFormat.Format32bppRgb))
            {
                int caption = client.Top-window.Top;
                using (var g = Graphics.FromImage(image))
                {
                    g.Clear(Ui.Side);
                    if (caption>0) PaintCaption(g,manager,window.Width,caption);
                }
                for (int i=manager.Controls.Count-1;i>=0;i--)
                {
                    var panel = manager.Controls[i];
                    if (!panel.Visible || panel.Width<=0 || panel.Height<=0) continue;
                    var bounds = panel.Bounds;
                    bounds.Offset(0,caption);
                    panel.DrawToBitmap(image,bounds);
                }
                scene = new TextureBrush(image,WrapMode.TileFlipXY);
            }
        }

        private static void PaintCaption(Graphics g, Form manager, int width, int height)
        {
            int icon = Math.Min(height,SystemInformation.SmallIconSize.Height);
            int pad = (height-icon)/2;
            int button = (int)Math.Round(icon*46/16f);
            if (manager.ShowIcon && manager.Icon!=null)
                g.DrawIcon(manager.Icon,new Rectangle(pad,pad,icon,icon));
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            var flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
            int x = pad+icon+icon/8;
            using (var font = new Font("Segoe UI",icon*.75f,GraphicsUnit.Pixel))
                TextRenderer.DrawText(g,manager.Text,font,new Rectangle(x,0,width-3*button-x,height),
                    Ui.Ink,flags | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (!manager.ControlBox) return;
            string glyphs = manager.WindowState==FormWindowState.Maximized ? "\uE921\uE923\uE8BB" : "\uE921\uE922\uE8BB";
            using (var symbols = new Font("Segoe MDL2 Assets",icon*10/16f,GraphicsUnit.Pixel))
                for (int i=0;i<3;i++)
                    TextRenderer.DrawText(g,glyphs[i].ToString(),symbols,new Rectangle(width-button*(3-i),0,button,height),
                        Ui.Ink,flags | TextFormatFlags.HorizontalCenter);
        }

        internal Rectangle Surface(double seconds)
        {
            return seconds < .195 ? wide : seconds < .32 ? middle : narrow;
        }

        private Rectangle Cover(double t)
        {
            var r = Rectangle.Union(Rectangle.Ceiling(Shape(t)),Rectangle.Ceiling(opening));
            int margin = (int)Math.Ceiling(14*unit);
            return Rectangle.Inflate(r,margin,margin);
        }

        private static float Ease(double t, double a, double b)
        {
            float u = (float)Math.Max(0,Math.Min(1,(t-a)/(b-a)));
            return u*u*(3-2*u);
        }

        private RectangleF Shape(double t)
        {
            // The far side is drawn in a little before the top and bottom.
            // Both axes settle around the same fixed point behind the cat.
            float x = Ease(t,0,Gather-.048), y = Ease(t,.035,Gather);
            var rect = new RectangleF(window.Left+(opening.Left-window.Left)*x,
                window.Top+(opening.Top-window.Top)*y,window.Width+(opening.Width-window.Width)*x,
                window.Height+(opening.Height-window.Height)*y);
            float pinch = Ease(t,CatEntrance.Takeoff-.028,End-.068);
            float seal = Ease(t,CatEntrance.Takeoff+.035,End);
            rect.Inflate(-rect.Width*.484f*pinch,-rect.Height*.498f*seal);
            return rect;
        }

        private GraphicsPath Outline(RectangleF r, float round)
        {
            var path = new GraphicsPath();
            if (round>=1) path.AddEllipse(r);
            else
            {
                float corner = Math.Min(14*unit,Math.Min(r.Width,r.Height));
                float w = corner+(r.Width-corner)*round;
                float h = corner+(r.Height-corner)*round;
                path.AddArc(r.Left,r.Top,w,h,180,90);
                path.AddArc(r.Right-w,r.Top,w,h,270,90);
                path.AddArc(r.Right-w,r.Bottom-h,w,h,0,90);
                path.AddArc(r.Left,r.Bottom-h,w,h,90,90);
                path.CloseFigure();
            }
            return path;
        }

        internal void Paint(Graphics g, double t)
        {
            var rect = Shape(t);
            float round = Ease(t,.055,Gather);
            float tint = Ease(t,.105,Gather);
            float fade = 1-Ease(t,End-.09,End);
            if (rect.Width<1 || rect.Height<1 || fade<=0) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var edge = Outline(rect,round))
            {
                if (scene != null && tint<1)
                {
                    // Sampling the cached client avoids reflowing or resizing live controls.
                    using (var matrix = new Matrix(rect.Width/window.Width,0,0,rect.Height/window.Height,rect.X,rect.Y))
                    {
                        scene.Transform = matrix;
                        g.FillPath(scene,edge);
                    }
                }
                else if (scene!=null) ReleasePrint();

                float depth = scene == null ? 1 : tint;
                Color dusk = Ui.IsLight ? Ui.Hex("#58539E") : Ui.Hex("#302A6F");
                Color dawn = Ui.IsLight ? Ui.Hex("#F1BA96") : Ui.Hex("#A36D93");
                int alpha = (int)(255*depth*fade);
                if (alpha>0)
                    using (var wash = new LinearGradientBrush(rect,Color.FromArgb(alpha,dusk),Color.FromArgb(alpha,dawn),76))
                        g.FillPath(wash,edge);
                float line = tint*fade;
                if (line>0)
                {
                    using (var outer = new Pen(Color.FromArgb((int)(100*line),65,56,132),4.4f*unit))
                    using (var lip = new LinearGradientBrush(rect,Color.FromArgb((int)(245*line),182,187,255),
                        Color.FromArgb((int)(250*line),255,225,179),63))
                    using (var inner = new Pen(lip,2.3f*unit))
                    {
                        g.DrawPath(outer,edge);
                        g.DrawPath(inner,edge);
                    }
                }
            }

            // Two fine crescents peel away from the closing seam and fade.
            float arc = Ease(t,Gather-.018,CatEntrance.Takeoff+.032)*fade;
            // GDI+ can reject a near-zero sweep at the end of the fold.
            // Both pens are already fully transparent at this point.
            if (205*arc<1) return;
            float gap = (4+7*Ease(t,CatEntrance.Takeoff,End))*unit;
            rect.Inflate(gap,gap*.5f);
            using (var light = new Pen(Color.FromArgb((int)(205*arc),255,229,189),1.24f*unit))
            using (var cool = new Pen(Color.FromArgb((int)(190*arc),192,198,255),1.28f*unit))
            {
                light.StartCap = light.EndCap = cool.StartCap = cool.EndCap = LineCap.Round;
                g.DrawArc(light,rect,22,81*arc);
                g.DrawArc(cool,rect,199,75*arc);
            }
        }

        private void ReleasePrint()
        {
            if (scene != null) scene.Dispose();
            scene = null;
        }

        public void Dispose() { ReleasePrint(); }
    }
}
