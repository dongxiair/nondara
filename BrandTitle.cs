using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace nondara
{
    // The 12 closed contours from 未央-墨蓝.svg, in its original drawing units.
    // Quadratics are expressed as cubic Beziers. No installed font is needed.
    internal static class BrandLettering
    {
        private sealed class Stroke
        {
            internal readonly GraphicsPath Shape;
            internal readonly float From, To, X, JointX, JointY;
            internal readonly float Across, Down;

            internal Stroke(float x, float from, float to, float jointX, float jointY, params float[] points)
            {
                X = x;
                From = from;
                To = to;
                JointX = jointX;
                JointY = jointY;
                Shape = VectorInk.Curve(points);
                Shape.CloseFigure();
                // The short axis keeps its pen width as a long stroke grows.
                var box = Shape.GetBounds();
                Across = Math.Min(1, 34 / box.Width);
                Down = Math.Min(1, 34 / box.Height);
            }
        }

        private static readonly Stroke[] Strokes = {
            // Trunk
            new Stroke(-227, 0f, 0.45f, 0, 260, -17,20,
                -17,-6,17,-6,17,19, 14,140,14,372,18,532,
                18,550.667f,12,560,0,560, -12,560,-18,550.667f,-18,532,
                -15,365,-15,144,-17,20),
            // Bud
            new Stroke(-227, 0.54f, 0.96f, 0, 145, -101,53,
                -103,39,-93,32,-84,36, -77,39,-75,46,-74,58,
                -70,108,-57,125,0,126, 56,125,72,105,75,56,
                76,41,82,33,92,35, 101,36,105,45,103,58,
                99,128,76,155,0,157, -80,155,-98,127,-101,53),
            // Bough
            new Stroke(-227, 0.1f, 0.56f, 0, 220, -169,109,
                -172,90,-153,82,-145,100, -133,139,-129,180,-79,197,
                -57,204,-29,206,0,206, 121,206,127,156,145,102,
                152,82,172,89,170,106, 158,198,117,237,0,238,
                -117,236,-153,205,-169,109),
            // RootL
            new Stroke(-227, 0.08f, 0.45f, 0, 260, -2,246,
                -105,288,-134,379,-143,457, -145,478,-135,486,-124,483,
                -116,481,-113,470,-112,455, -101,363,-73,307,6,274),
            // RootR
            new Stroke(-227, 0.12f, 0.48f, 0, 260, 2,246,
                102,283,136,381,144,453, 146,475,139,485,127,484,
                118,483,114,473,112,455, 101,363,71,307,-6,274),
            // Middle
            new Stroke(191, 0.25f, 0.51f, 0, 120, -17,19,
                -17,-6,18,-6,18,19, 15,91,15,151,15,210,
                15,210,-15,210,-15,210, -15,142,-15,90,-17,19),
            // Cross
            new Stroke(191, 0.12f, 0.47f, 0, 120, -115,105,
                -50,107,46,106,115,104, 115,104,115,135,115,135,
                47,132,-49,133,-115,135),
            // EndL
            new Stroke(191, 0.39f, 0.61f, -115, 120, -130,55,
                -132,33,-102,29,-100,52, -96,103,-99,150,-110,191,
                -114,207,-124,215,-134,210, -140,207,-141,198,-139,189,
                -129,143,-128,97,-130,55),
            // EndR
            new Stroke(191, 0.41f, 0.63f, 115, 120, 130,53,
                131,29,101,30,100,51, 96,103,98,147,109,190,
                113,206,124,214,133,209, 141,205,139,194,137,185,
                129,149,127,98,130,53),
            // Arms
            new Stroke(191, 0.48f, 0.83f, 0, 213, -15,197,
                -15,202.333f,-18.667f,208,-26,214, -78,254,-133,279,-189,301,
                -215,311,-199,340,-175,332, -107,309,-39,266,0,234,
                42,268,108,307,176,332, 202,341,214,309,189,301,
                127,279,65,247,25,213, 18.333f,207.667f,15,202.333f,15,197),
            // LegL
            new Stroke(191, 0.61f, 0.97f, -70, 256, -85,260,
                -81,375,-91,448,-123,527, -136,560,-105,574,-90,540,
                -55,456,-52,355,-55,247),
            // LegR
            new Stroke(191, 0.64f, 1f, 70, 256, 85,260,
                81,373,93,446,125,528, 137,559,106,574,92,540,
                58,458,52,352,55,247)
        };

        internal static float Ease(float t, float a, float b)
        {
            float u = Math.Max(0, Math.Min(1, (t-a)/(b-a)));
            return u*u*(3-2*u);
        }

        internal static Color Ink { get { return Ui.IsLight ? Ui.Hex("#19243A") : Ui.Hex("#F3F0E9"); } }

        // The strokes grow from their junctions. The short upper branch of 未
        // unfolds last, after the silhouette of 木 has settled.
        internal static void Paint(Graphics g, float cx, float cy, float height, float entry, float ripple = 1)
        {
            var saved = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(cx, cy);
            g.ScaleTransform(height / 560, height / 560);
            g.TranslateTransform(0, -280);
            var ink = Ink;
            var accent = Ui.IsLight ? Ui.Hex("#C76D35") : Ui.Hex("#FFC482");
            using (var brush = new SolidBrush(ink))
            foreach (var stroke in Strokes)
            {
                float open = Ease(entry, stroke.From, stroke.To);
                if (open == 0) continue;
                var state = g.Save();
                float delay = stroke.From * .7f;
                float wave = Ease(ripple, delay, delay+.23f) * (1-Ease(ripple, delay+.23f, delay+.54f));
                g.TranslateTransform(stroke.X, -14*wave);
                if (open < 1)
                {
                    g.TranslateTransform(stroke.JointX, stroke.JointY);
                    g.ScaleTransform(open+(1-open)*stroke.Across, open+(1-open)*stroke.Down);
                    g.TranslateTransform(-stroke.JointX, -stroke.JointY);
                }
                var tint = Ui.Blend(ink, accent, .54f*(1-open) + .62f*wave);
                brush.Color = Color.FromArgb((int)(255*Ease(open,0,.18f)), tint);
                g.FillPath(brush, stroke.Shape);
                g.Restore(state);
            }
            g.Restore(saved);
        }
    }

    internal sealed class BrandTitle : Control
    {
        private readonly Bitmap artwork;
        private readonly Motion ripple;
        // Shared with the last frame of StartupIntro, in device pixels.
        internal static Rectangle Clock { get { return Ui.DeviceRect(new Rectangle(44, 23, 42, 42)); } }
        internal static Rectangle Seal { get { return Ui.DeviceRect(new Rectangle(101, 21, 65, 46)); } }

        internal BrandTitle(Bitmap artwork)
        {
            this.artwork = artwork;
            BackColor = Ui.Side;
            DoubleBuffered = ResizeRedraw = true;
            AccessibleName = Brand.Name;
            AccessibleRole = AccessibleRole.StaticText;
            ripple = new Motion(this, 1);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            if (ripple.Value >= 1 && Motion.Enabled) ripple.Animate(0, 1, 750, linear: true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(artwork, Clock);
            var seal = Seal;
            BrandLettering.Paint(g, seal.X + seal.Width*.5f, seal.Y + seal.Height*.5f,
                seal.Height, 1, ripple.Value);
        }
    }
}
