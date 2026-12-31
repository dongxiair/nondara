using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace nondara
{
    internal static partial class WidgetFace
    {
        // Reuse the stored standard style. No conversion of tasks or placements.
        internal static bool IsOrbit(TaskItem task)
        {
            return task != null && task.DialStyle != "simple" && task.DialStyle != "ticks";
        }

        internal static void PaintOrbit(Graphics g, RectangleF chart, Color accent, DialReading dial,
            float reveal, float weight, double seconds, bool detailed)
        {
            var state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(chart.X + chart.Width / 2, chart.Y + chart.Height / 2);
            g.ScaleTransform(chart.Width / 300, chart.Width / 300);
            const float r = 141;
            var ring = new RectangleF(-r, -r, r*2, r*2);
            var dusk = Color.FromArgb(51, 46, 102);
            var moon = Color.FromArgb(255, 250, 224);
            var pale = Color.FromArgb(195, 232, 255);
            var violet = Mix(Color.FromArgb(144, 141, 250), accent, .21);
            var edge = Mix(accent, moon, .22);
            using (var line = new Pen(Color.FromArgb(dial.UntilStart ? 90 : 61, dusk), 3.1f))
            {
                if (dial.UntilStart) WaitingStroke(line);
                g.DrawEllipse(line,ring);
            }
            using (var line = new Pen(Color.FromArgb(145, pale), 1.45f)) g.DrawEllipse(line,ring);

            // A second, open arc drifts in and out of the track. The true time
            // marker stays geometrically fixed while the line moves around it.
            float drift = (float)Math.Sin(seconds*.82);
            float lag = (float)Math.Sin(seconds*.82-1.3);
            if (detailed)
            {
                using (var arc = new LinearGradientBrush(ring,Color.FromArgb(21,pale),Color.FromArgb(164,violet),26))
                using (var pen = new Pen(arc,1.35f))
                {
                    g.DrawArc(pen,-147+3*lag,-134+3*drift,288,278,95+6*drift,177);
                    g.DrawArc(pen,-139-3*lag,-145+2*drift,286,281,-57,126+7*lag);
                }
            }
            float sweep = 360f * (float)dial.Ring * reveal;
            if (sweep > .01f)
            {
                float width = 3.3f+weight*1.35f;
                using (var ribbon = dial.UntilStart ? null : new LinearGradientBrush(ring,pale,edge,52+drift*12))
                {
                    if (ribbon != null) ribbon.InterpolationColors = new ColorBlend {
                        Positions = new [] { 0f,.38f,.75f,1f },
                        Colors = new [] { pale, violet, Mix(violet,accent,.68), edge }
                    };
                    using (var pen = dial.UntilStart ? new Pen(Mix(accent,pale,.15),width) : new Pen(ribbon,width))
                    {
                        pen.StartCap = pen.EndCap = LineCap.Round;
                        if (dial.UntilStart) WaitingStroke(pen);
                        if (sweep >= 359.97f) g.DrawEllipse(pen,ring);
                        else g.DrawArc(pen,ring,-90,sweep);
                    }
                }
            }
            for (int i=0;i<12;i++)
            {
                double a = i*Math.PI/6;
                float x = r*(float)Math.Sin(a), y = -r*(float)Math.Cos(a);
                if (i%3 == 0)
                {
                    float size = i == 0 ? 7.6f : 4.6f;
                    VectorInk.Star(g,Color.FromArgb(135,dusk),x,y,size+1.9f);
                    VectorInk.Star(g,moon,x,y,size);
                }
                else VectorInk.Oval(g,Color.FromArgb(216,pale),x,y,1.55f,1.55f);
            }
            if (sweep > .01f)
            {
                double a = sweep*Math.PI/180;
                float x = r*(float)Math.Sin(a), y = -r*(float)Math.Cos(a);
                VectorInk.Oval(g,Color.FromArgb(112,dusk),x,y,8.9f,8.9f);
                VectorInk.Oval(g,moon,x,y,7,7);
                VectorInk.Oval(g,accent,x,y,4.4f,4.4f);
            }
            g.Restore(state);
        }
    }
}
