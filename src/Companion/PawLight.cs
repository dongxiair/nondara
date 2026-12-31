using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace nondara
{
    // A single contact in desktop coordinates, timed by the same clock as the
    // whole-body drawings. There are no particle timers or extra windows.
    internal sealed class PawLight
    {
        internal readonly Rectangle Bounds;
        private readonly double contact, life;
        private readonly float x, y, unit, direction, tilt;
        private readonly bool last;

        internal PawLight(Rectangle body, bool right, double contact, double life, int step, bool last)
        {
            this.contact = contact;
            this.life = life;
            this.last = last;
            direction = right ? 1 : -1;
            tilt = step%2==0 ? -7 : 9;
            float s = Math.Min(body.Width/(float)Calico.Width,body.Height/(float)Calico.Height);
            // Front pads of leap cel 10 meet the ground at (66,179).
            x = body.Left+body.Width*.5f+direction*38*s;
            y = body.Bottom-13*s;
            unit = s*(last ? .68f : 1);
            Bounds = Rectangle.FromLTRB((int)Math.Floor(x-105*unit)-2,(int)Math.Floor(y-72*unit)-2,
                (int)Math.Ceiling(x+105*unit)+2,(int)Math.Ceiling(y+38*unit)+2);
        }

        internal bool Visible(double time) { return time>=contact && time<contact+life; }

        private static float Ease(float t)
        {
            t = Math.Max(0,Math.Min(1,t));
            return t*t*(3-2*t);
        }

        private static Color Tint(float strength, int r, int g, int b)
        {
            return Color.FromArgb((int)(255*Math.Min(1,Math.Max(0,strength))),r,g,b);
        }

        private static void Spark(Graphics g, float x, float y, float radius, float angle, float strength, bool gold)
        {
            if (radius<.4f || strength<.01f) return;
            var state = g.Save();
            g.TranslateTransform(x,y);
            g.RotateTransform(angle);
            // The fine coloured rim keeps the white point visible on light UI.
            VectorInk.Star(g,Tint(.58f*strength,83,65,146),0,0,radius+2.1f);
            VectorInk.Star(g,gold ? Tint(strength,255,192,99) : Tint(strength,153,175,255),0,0,radius);
            VectorInk.Star(g,Tint(strength,255,252,230),0,0,radius*.73f);
            g.Restore(state);
        }

        internal void Paint(Graphics g, Point origin, double time)
        {
            float t = (float)((time-contact)/life);
            float flash = (.32f+.68f*Ease(t/.13f))*(1-Ease((t-.24f)/.76f));
            float spread = 1-(1-t)*(1-t)*(1-t);
            float drift = 1-(1-t)*(1-t);
            var state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(x-origin.X,y-origin.Y);
            g.ScaleTransform(unit*direction,unit);

            // A short, tapered pool of light flattens under the paw, then
            // separates into two fine arcs and a few drifting points.
            float reach = 19+70*spread;
            using (var pool = new GraphicsPath())
            {
                pool.AddEllipse(-reach,-16,2*reach,33);
                using (var wash = new PathGradientBrush(pool))
                {
                    wash.CenterColor = Tint(.67f*flash,255,205,137);
                    wash.SurroundColors = new[] { Color.FromArgb(0,179,153,255) };
                    g.FillPath(wash,pool);
                }
            }
            VectorInk.Fill(g,Tint(.95f*flash,255,241,192),-reach,0,
                -reach*.4f,-1,-9,-2,0,-4,10,-2,reach*.5f,-1,reach,0,
                reach*.5f,1,12,2,0,4,-8,2,-reach*.5f,1,-reach,0);
            float echo = Ease(t/.22f)*(1-Ease((t-.27f)/.52f));
            float h = 4+14*spread;
            VectorInk.Stroke(g,Tint(.90f*echo,194,188,255),1.7f,
                -reach,-2,-reach-2,h,-reach*.43f,h,-13,h*.98f);
            VectorInk.Stroke(g,Tint(.96f*echo,255,212,142),1.6f,
                11,h*.72f,reach*.76f,h*.71f,reach,h*.24f,reach,-4);

            float bloom = Ease(t/.18f)*(1-Ease((t-.32f)/.68f));
            Spark(g,0,1,7+19*bloom,tilt*(.2f+drift),flash,true);
            float twinkle = Ease((t-.09f)/.23f)*(1-Ease((t-.42f)/.58f));
            Spark(g,-15-47*drift,-4-27*drift,12*twinkle,-tilt,twinkle,false);
            Spark(g,20+38*drift,-3-16*drift,9*twinkle,tilt*2,twinkle,true);
            Spark(g,-6-18*drift,-5-47*drift,6*twinkle,tilt,twinkle,true);
            VectorInk.Oval(g,Tint(twinkle,230,221,255),-22-60*drift,-9-8*drift,2.5f,2.5f);
            VectorInk.Oval(g,Tint(twinkle,255,228,167),19+53*drift,-1-35*drift,2,2);
            g.Restore(state);
        }
    }
}
