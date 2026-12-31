using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace nondara
{
    internal static partial class Ui
    {
        // All geometry stays inside the original logical control bounds.
        internal static void Chevron(Graphics g, float cx, float cy, float size, float turn, Color ink)
        {
            var state = g.Save();
            g.TranslateTransform(cx,cy);
            g.RotateTransform(180 * turn);
            Ui.Icon(g,Glyph.Down,-size/2,-size/2,size,ink);
            g.Restore(state);
        }

        internal static void MovingIcon(Graphics g, Glyph symbol, float x, float y, float size, Color ink, float hover)
        {
            float tilt = 0;
            switch (symbol)
            {
                case Glyph.Add: tilt = 90 * hover; break;
                case Glyph.Settings: case Glyph.Sun: tilt = 45 * hover; break;
                case Glyph.Moon: tilt = -16 * hover; break;
                case Glyph.Close: tilt = -90 * hover; break;
                case Glyph.Bell: tilt = 14 * (float)Math.Sin(hover * Math.PI * 2); break;
                case Glyph.Wallet: case Glyph.Book: case Glyph.Calendar: case Glyph.Folder: tilt = -7 * hover; break;
                case Glyph.Next: x += hover * 2; break;
                case Glyph.Back: x -= hover * 2; break;
                case Glyph.Down: y += hover * 2; break;
            }
            if (tilt == 0) { Icon(g,symbol,x,y,size,ink); return; }
            var state = g.Save();
            g.TranslateTransform(x+size/2,y+size/2);
            g.RotateTransform(tilt);
            Icon(g,symbol,-size/2,-size/2,size,ink);
            g.Restore(state);
        }

        internal static void Ripple(Graphics g, RectangleF bounds, PointF origin, float progress, Color tone)
        {
            if (progress >= 1 || bounds.Width < 2 || bounds.Height < 2) return;
            float dx = Math.Max(origin.X-bounds.Left,bounds.Right-origin.X);
            float dy = Math.Max(origin.Y-bounds.Top,bounds.Bottom-origin.Y);
            float radius = 3 + (float)Math.Sqrt(dx*dx+dy*dy) * (1-(1-progress)*(1-progress));
            var state = g.Save();
            using (var clip = Rounded(bounds, 10))
            using (var wave = new SolidBrush(Color.FromArgb((int)(44 * (1-progress)),tone)))
            {
                g.SetClip(clip,CombineMode.Intersect);
                g.FillEllipse(wave,origin.X-radius,origin.Y-radius,radius*2,radius*2);
            }
            g.Restore(state);
        }

        // Draw the short stroke first, then finish the tick with the long stroke.
        internal static void CheckStroke(Graphics g, float cx, float cy, float width, Color color, float amount)
        {
            if (amount <= 0 || width <= 0) return;
            var a = new PointF(cx-width*.5f, cy);
            var b = new PointF(cx-width*.18f,cy+width*.31f);
            var c = new PointF(cx+width*.5f,cy-width*.37f);
            using (var pen = VectorInk.Pen(color,Math.Max(1.25f,width*.185f)))
            {
                float t = Math.Min(1,amount*3);
                g.DrawLine(pen,a,new PointF(a.X+(b.X-a.X)*t,a.Y+(b.Y-a.Y)*t));
                if (amount <= 1f/3) return;
                t = Math.Min(1,(amount-1f/3)*1.5f);
                g.DrawLine(pen,b,new PointF(b.X+(c.X-b.X)*t,b.Y+(c.Y-b.Y)*t));
            }
        }

        internal static void TickBox(Graphics g, RectangleF bounds, Color surface, Color edge, float selected)
        {
            float pulse = 4*selected*(1-selected);
            bounds.Inflate(-pulse,-pulse);
            float radius = Math.Min(5,bounds.Height*.3f);
            var ink = Blend(surface,Accent,Math.Min(1,selected*1.7));
            Fill(g,bounds,radius,ink);
            Outline(g,bounds,radius,Blend(edge,Accent,selected),1.3f);
            CheckStroke(g,bounds.Left+bounds.Width/2,bounds.Top+bounds.Height/2,bounds.Width*.57f,
                OnAccent,(selected-.18f)/.82f);
        }
    }
}
