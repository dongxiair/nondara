using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace nondara
{
    // The same small drawing vocabulary is used for the dial and the desktop cat.
    // Two coordinates for the origin, followed by cubic Bezier segments.
    internal static class VectorInk
    {
        internal static GraphicsPath Curve(params float[] c)
        {
            var p = new GraphicsPath();
            for (int i = 2; i + 5 < c.Length; i += 6)
                p.AddBezier(c[i-2], c[i-1], c[i], c[i+1], c[i+2], c[i+3], c[i+4], c[i+5]);
            return p;
        }

        internal static void Fill(Graphics g, Color tone, params float[] c)
        {
            using (var p = Curve(c))
            using (var b = new SolidBrush(tone)) g.FillPath(b, p);
        }

        internal static Pen Pen(Color color, float width)
        {
            return new Pen(color, width) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        }

        internal static void Shape(Graphics g, Color fill, Color edge, float width, params float[] c)
        {
            using (var p = Curve(c))
            using (var b = new SolidBrush(fill))
            using (var pen = Pen(edge, width))
            {
                p.CloseFigure();
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }
        }

        internal static void Stroke(Graphics g, Color tone, float width, params float[] c)
        {
            using (var path = Curve(c))
            using (var ink = Pen(tone, width)) g.DrawPath(ink, path);
        }

        internal static void Oval(Graphics g, Color tone, float x, float y, float rx, float ry)
        {
            if (rx <= 0 || ry <= 0) return;
            using (var brush = new SolidBrush(tone)) g.FillEllipse(brush, x - rx, y - ry, 2 * rx, 2 * ry);
        }

        internal static void Star(Graphics g, Color tone, float x, float y, float r)
        {
            Fill(g, tone, x,y-r, x+r*.12f,y-r*.21f,x+r*.23f,y-r*.12f,x+r*.86f,y,
                x+r*.23f,y+r*.12f,x+r*.12f,y+r*.21f,x,y+r,
                x-r*.12f,y+r*.21f,x-r*.23f,y+r*.12f,x-r*.86f,y,
                x-r*.23f,y-r*.12f,x-r*.12f,y-r*.21f,x,y-r);
        }

        internal static float Wave(double x) { return (float)Math.Sin(x); }
    }
}
