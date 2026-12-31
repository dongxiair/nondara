using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace nondara
{
    // Existing finish codes still refer to the same three colour families.
    internal sealed class DialGold
    {
        internal static readonly DialGold[] Finishes = {
            new DialGold("amber","暖金","#FFF3C5","#FFD474","#D79630"),
            new DialGold("champagne","香槟金","#FFF9E2","#EFD9A3","#C3A16A"),
            new DialGold("rose","玫瑰金","#FFEEE6","#FFC2B2","#D68379")
        };

        internal readonly string Code, Name;
        internal readonly Color Light;
        private readonly Color warm, shade;
        private readonly Lazy<Bitmap> grains;

        internal static DialGold Find(string code)
        {
            foreach (var finish in Finishes) if (finish.Code==code) return finish;
            return null;
        }

        private DialGold(string code, string name, string light, string warm, string shade)
        {
            Code=code;
            Name=name;
            Light=Ui.Hex(light);
            this.warm=Ui.Hex(warm);
            this.shade=Ui.Hex(shade);
            grains=new Lazy<Bitmap>(CreateGrains);
        }

        // One small, seamless texture per tint. Its positions stay fixed across
        // frames and countdown updates. Only individual grains change brightness.
        private Bitmap CreateGrains()
        {
            const int side=128;
            var random=new Random(9347);
            var pixels=new int[side*side];
            for (int y=0;y<side;y++)
            for (int x=0;x<side;x++)
            {
                double a=x*(Math.PI*2/side), b=y*(Math.PI*2/side);
                double n=.045+.84*random.NextDouble()+.085*Math.Sin(3*a+2*b)+.06*Math.Sin(7*b-5*a);
                Color c=n<.4 ? WidgetFace.Mix(shade,warm,Math.Max(0,n*2.5)) :
                    n<.81 ? WidgetFace.Mix(warm,Light,(n-.4)/.41) :
                    WidgetFace.Mix(Light,Color.White,Math.Min(1,(n-.81)*8));
                pixels[x+y*side]=c.ToArgb();
            }
            var tile=new Bitmap(side,side,PixelFormat.Format32bppPArgb);
            var bits=tile.LockBits(new Rectangle(0,0,side,side),ImageLockMode.WriteOnly,tile.PixelFormat);
            try { Marshal.Copy(pixels,0,bits.Scan0,pixels.Length); }
            finally { tile.UnlockBits(bits); }
            return tile;
        }

        internal void Paint(Graphics g, GraphicsPath path, RectangleF box, bool detailed)
        {
            // Small labels retain a clean, softly tinted surface.
            if (!detailed)
            {
                using (var face=new LinearGradientBrush(box,Light,warm,85f)) g.FillPath(face,path);
                return;
            }
            using (var sand=new TextureBrush(grains.Value,WrapMode.Tile))
            {
                float scale=Math.Max(1,Math.Min(1.4f,box.Height/58));
                sand.ScaleTransform(scale,scale);
                g.FillPath(sand,path);
            }
            using (var veil=new LinearGradientBrush(box,Color.FromArgb(108,Light),Color.FromArgb(0,Light),72f))
                g.FillPath(veil,path);
        }
    }

    // Fixed points on the glyphs pulse independently. This holds no bitmap or
    // native handles once the outlines have been sampled.
    internal sealed class GoldSparkles
    {
        internal const int PreviewDuration=6000;
        private struct Grain
        {
            internal float X, Y, Radius, Phase, Period, Width, Angle;
            internal bool Star;
        }
        private readonly List<Grain> points=new List<Grain>(160);
        private int stars;

        internal void Add(GraphicsPath path, RectangleF box, bool number)
        {
            if (box.Height<14) return;
            // Sample once per new reading. A mask avoids repeatedly walking
            // complex CJK outlines to find out whether a point is inside.
            var area=Rectangle.Ceiling(RectangleF.Inflate(box,1,1));
            int step=Math.Max(3,(int)Math.Round(box.Height/15));
            var random=new Random(area.X*97+area.Y*53);
            int untilStar=0;
            float size=Math.Min(1.4f,Math.Max(.80f,box.Height/46f));
            float spacing=16*size;
            using (var mask=new Bitmap(area.Width,area.Height,PixelFormat.Format32bppPArgb))
            {
                using (var g=Graphics.FromImage(mask))
                {
                    g.TranslateTransform(-area.X,-area.Y);
                    g.FillPath(Brushes.White,path);
                }
                for (int row=0;row<mask.Height;row+=step)
                for (int col=0;col<mask.Width;col+=step)
                {
                    int x=col+random.Next(step), y=row+random.Next(step);
                    if (x>=mask.Width || y>=mask.Height || mask.GetPixel(x,y).A<210) continue;
                    float px=area.X+x+.5f, py=area.Y+y+.5f;
                    bool star=untilStar--<=0 && !NearStar(px,py,spacing);
                    if (star) untilStar=number ? 13 : 24;
                    float period=star ? 3f : random.Next(2)==0 ? 1.5f : 2f;
                    // Stagger the larger flashes through the cycle, even on a
                    // very narrow digit where only a few points fit.
                    float phase=star ? (stars++*.618034f+.03f)%1 : (float)random.NextDouble();
                    points.Add(new Grain {
                        X=px, Y=py, Star=star,
                        Radius=star ? (float)(size*(6.6+random.NextDouble()*3.6)) : (float)(.65+random.NextDouble()*1.1),
                        Phase=phase*period, Period=period,
                        Angle=star ? (float)(random.NextDouble()*42-21) : 0,
                        Width=(float)((star ? .38 : .22)+random.NextDouble()*.22)
                    });
                }
            }
        }

        private bool NearStar(float x, float y, float distance)
        {
            foreach (var p in points)
                if (p.Star && (p.X-x)*(p.X-x)+(p.Y-y)*(p.Y-y)<distance*distance) return true;
            return false;
        }

        internal void Paint(Graphics g, double seconds)
        {
            if (points.Count==0) return;
            var saved=g.Save();
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using (var brush=new SolidBrush(Color.White))
            foreach (var p in points)
            {
                float age=(float)((seconds+p.Phase)%p.Period);
                float t=Math.Min(age,p.Period-age)/p.Width;
                if (t>=1) continue;
                float power=1-t*t*(3-2*t);
                float r=p.Radius*(.48f+.52f*power);
                var white=Color.FromArgb((int)(255*power),255,255,255);
                if (p.Star)
                {
                    var state=g.Save();
                    g.TranslateTransform(p.X,p.Y);
                    g.RotateTransform(p.Angle);
                    for (int j=3;j>=1;j--)
                    {
                        float h=r*(.1f+.16f*j);
                        brush.Color=Color.FromArgb((int)((100-23*j)*power),255,244,192);
                        g.FillEllipse(brush,-h,-h,2*h,2*h);
                    }
                    VectorInk.Star(g,Color.FromArgb((int)(117*power),255,247,188),0,0,r*1.45f);
                    VectorInk.Star(g,white,0,0,r);
                    g.Restore(state);
                    r*=.18f;
                }
                brush.Color=white;
                g.FillEllipse(brush,p.X-r,p.Y-r,r*2,r*2);
            }
            g.Restore(saved);
        }
    }
}
