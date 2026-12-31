using System;
using System.Drawing;

namespace nondara
{
    // The sidebar slot, the work area and the pet window all use screen pixels.
    // The actual pet stays anchored at home. Only the painted window travels.
    internal sealed class CatEntrance
    {
        internal const double Takeoff = .46;
        internal readonly double Depart, Touchdown, Duration;
        internal readonly bool Walking;
        internal readonly Size Size;
        internal readonly bool Right;
        private readonly Point start, end;
        private readonly Size fromSize, toSize;
        private readonly float stride;
        private readonly Hop[] hops;
        internal int HopCount { get { return hops == null ? 0 : hops.Length; } }
        internal double Contact(int hop) { return hops[hop].Land; }

        // Each support has a front-paw contact and a hind-paw takeoff. The
        // body keeps travelling between those two poses over a fixed light.
        private sealed class Hop
        {
            internal Point Push, Catch;
            internal double Launch, Land, Lift;
            internal PawLight Light;
            internal Rectangle LitArea;
        }
        private readonly double stepStart, stepLength, settle, ready;
        private readonly bool airborne;
        private readonly int seated;
        private readonly int[] gather;
        private readonly bool facing;
        private readonly KittenStrip strip;

        // The perched pet and the first jump cel share a baseline, including
        // when the manager zoom and the desktop scale do not match.
        internal static Rectangle PerchBounds(Rectangle slot, Size size)
        {
            float ratio = Math.Min(1,Math.Min(slot.Width/(float)size.Width,slot.Height/(float)size.Height));
            int w = Math.Max(1,(int)Math.Round(size.Width*ratio));
            int h = Math.Max(1,(int)Math.Round(size.Height*ratio));
            return new Rectangle(slot.Left+(slot.Width-w)/2,slot.Bottom-h,w,h);
        }

        internal CatEntrance(Rectangle slot, Rectangle home, int ceiling, int previous = 0, bool mirrored = false)
            : this(PerchBounds(slot,home.Size),home,home.Size,ceiling,previous,mirrored,true,true) { }

        // Anchor both ends at the paws. The drawing can change size continuously
        // without reallocating the native surface on every frame of a jump.
        private static Point Origin(Rectangle body, Size canvas)
        {
            return new Point(body.Left-(canvas.Width-body.Width)/2,body.Bottom-canvas.Height);
        }

        internal CatEntrance(Rectangle from, Rectangle to, Size canvas, int ceiling, int previous,
            bool mirrored, bool folding, bool forceJump)
        {
            seated = Math.Max(0,previous);
            gather = KittenFilm.ReturnFrom(seated);
            facing = mirrored;
            Size = canvas;
            fromSize = from.Size;
            toSize = to.Size;
            start = Origin(from,canvas);
            end = Origin(to,canvas);
            int dx = end.X-start.X, dy = end.Y-start.Y;
            Right = dx==0 ? mirrored : dx>0;
            double distance = Math.Sqrt((double)dx*dx+(double)dy*dy);
            double width = Math.Max(1,Math.Min(from.Width,to.Width));
            double height = Math.Max(1,Math.Min(from.Height,to.Height));
            airborne = seated>=KittenFilm.Leap+3 && seated<=KittenFilm.Leap+9;
            Walking = !forceJump && !airborne && distance<=width*1.45 &&
                Math.Abs(dy)<=height*.24 && Math.Abs(dy)<=Math.Abs(dx)*.55+3;
            if (Walking)
            {
                stepStart = gather.Length>0 ? Math.Min(.19,.037*gather.Length) : .04;
                stride = (float)(distance*Calico.Width/width);
                stepLength = .51+Math.Max(.42,distance/width*.74);
                Duration = stepStart+stepLength;
                Depart = stepStart+Math.Min(.255,.26*stepLength);
                Touchdown = Duration-(Depart-stepStart);
                strip = new KittenStrip(Duration,WalkCel);
                return;
            }
            ready = airborne || seated==KittenFilm.Sit ? 0 : gather.Length>0 ? .20 : 2d/KittenStrip.Fps;
            Depart = airborne ? 0 : folding ? Takeoff : gather.Length>0 ? .54 : .43;
            // Measure in body lengths, allowing less reach on steep climbs.
            // Very small sidebar gaps should not turn a crossing into a long wait.
            double unit = Math.Max(canvas.Width*.68,(from.Width+to.Width)*.5);
            double span = Math.Sqrt(dx*(double)dx+dy*1.65*dy)/unit;
            int count = Math.Min(7,Math.Max(1,(int)Math.Ceiling(span/2.68)));
            hops = new Hop[count];
            // Reserve complete frames for contact and compression. Put the
            // first front-paw drawing, the change of arc and the star on the
            // same frame, even after several consecutive bounds.
            const int fps=KittenStrip.Fps;
            int support=count>5 ? 5 : 6;
            settle=folding ? .56 : .46;
            int available=(int)((4.24-Depart-settle)*fps)-(count-1)*support;
            int maxFlight=available/count;
            double launch = Depart;
            Point push = start;
            for (int i=0;i<count;i++)
            {
                bool last = i==count-1;
                double u = (i+1d)/count;
                // The intermediate lights form a shallow arch. Staggered
                // spacing and different spring heights break up the cadence.
                double beat = i%2==0 ? 1 : -1;
                double fraction = u + (last ? 0 : beat*.043/count);
                double rise = unit*(.33+beat*.085)*Math.Sin(Math.PI*u);
                int x = start.X+(int)Math.Round(dx*fraction);
                int y = Math.Max(ceiling,start.Y+(int)Math.Round(dy*fraction-rise));
                double bodyWidth = from.Width+(to.Width-from.Width)*Smooth(u,0,1);
                int halfStep = (int)Math.Round(Math.Sign(dx)*Math.Min(bodyWidth*.175,Math.Abs(dx)*.17/count));
                var contact = last ? end : new Point(x-halfStep,y);
                double length = Math.Sqrt(Math.Pow(contact.X-push.X,2)+Math.Pow(contact.Y-push.Y,2));
                double reach = Math.Min(2.8,length/unit);
                double travel=.351+.061*reach+(count>1 ? beat*.017 : 0)+(last ? .02 : 0);
                double lift = unit*(.29+.155*reach+(count>1 ? beat*.054 : 0));
                if (folding && i==0) { lift += unit*.13; travel += .039; }
                if (airborne && i==0) lift *= .26;
                // For a parabola with unequal endpoints the apex is not
                // necessarily halfway. Bound it using available headroom.
                double room = Math.Sqrt(Math.Max(0,push.Y-ceiling))+Math.Sqrt(Math.Max(0,contact.Y-ceiling));
                int ticks=Math.Min(maxFlight,(int)Math.Round(travel*fps));
                var hop = hops[i] = new Hop { Push=push, Catch=contact, Launch=launch,
                    Land=(Math.Round(launch*fps)+ticks)/fps, Lift=Math.Min(lift,room*room*.25) };
                push = new Point(x+halfStep,y);
                launch = hop.Land+support/(double)fps;
            }
            Touchdown = hops[count-1].Land;
            Duration = Touchdown+settle;
            strip = new KittenStrip(Duration,seated,ComposeFlight);

            for (int i=0;i<count;i++)
            {
                var hop = hops[i];
                bool last = i==count-1;
                double life = last ? Math.Min(settle,.39) : Math.Min(.47,hops[i+1].Land-hop.Land-.016);
                hop.Light = new PawLight(ScreenBody(hop.Land),Right,hop.Land,life,i,last);
                // Keep a single small, fixed drawing surface while a light fades
                // behind the moving cat. No per-frame bitmap reallocations.
                var area = Rectangle.Union(new Rectangle(hop.Catch,Size),hop.Light.Bounds);
                if (!last)
                {
                    var next = hops[i+1];
                    var path = Rectangle.Union(new Rectangle(next.Push,Size),new Rectangle(next.Catch,Size));
                    int top = Math.Max(ceiling,path.Top-(int)Math.Ceiling(next.Lift));
                    area = Rectangle.Union(area,Rectangle.FromLTRB(path.Left,top,path.Right,path.Bottom));
                }
                hop.LitArea = area;
            }
        }

        private static float Smooth(double time, double from, double to)
        {
            float t = (float)Math.Max(0,Math.Min(1,(time-from)/(to-from)));
            return t*t*(3-2*t);
        }

        private int HopAt(double time)
        {
            int index = 0;
            while (index+1<hops.Length && time>=hops[index+1].Launch) index++;
            return index;
        }

        private static Point Between(Point from, Point to, double fraction, double lift)
        {
            return new Point((int)Math.Round(from.X+(to.X-from.X)*fraction),
                (int)Math.Round(from.Y+(to.Y-from.Y)*fraction-4*lift*fraction*(1-fraction)));
        }

        internal Point Location(double time)
        {
            if (time<=Depart) return start;
            if (time>=Touchdown) return end;
            if (Walking) return Between(start,end,(time-Depart)/(Touchdown-Depart),0);
            int i = HopAt(time);
            var hop = hops[i];
            if (time<hop.Land)
                return Between(hop.Push,hop.Catch,(time-hop.Launch)/(hop.Land-hop.Launch),hop.Lift);
            var next = hops[i+1];
            double t = (time-hop.Land)/(next.Launch-hop.Land);
            // Slow down as the shoulders compress, then drive off the back paws.
            return Between(hop.Catch,next.Push,t+.072*Math.Sin(2*Math.PI*t),0);
        }

        private int WalkCel(double time)
        {
            if (time<.022) return seated;
            if (time<stepStart)
                return gather.Length==0 ? seated : gather[Math.Min(gather.Length-1,(int)(time/stepStart*gather.Length))];
            double seconds = time-stepStart;
            return KittenFilm.Frame(CatPose.Walk,seconds,(float)Math.Min(1,seconds/stepLength),stepLength,stride,true);
        }

        private void ComposeFlight(Action<double,int> key)
        {
            const int leap=KittenFilm.Leap;
            if (!airborne)
            {
                for (int i=0;i<gather.Length;i++)
                    key(.16*(i+1)/gather.Length,gather[i]);
                key(ready,KittenFilm.Sit);
                double turn=Depart-ready;
                key(ready+.20*turn,KittenFilm.Run);
                key(ready+.36*turn,KittenFilm.Run+1);
                key(ready+.53*turn,KittenFilm.Run+2);
                key(ready+.66*turn,leap);
                key(ready+.78*turn,leap+1);
            }

            for (int i=0;i<hops.Length;i++)
            {
                var hop=hops[i];
                double t=hop.Launch,d=hop.Land-t;
                if (i>0 || !airborne) key(t,leap+2);
                key(t+.14*d,leap+3);
                key(t+.26*d,leap+4);
                key(t+.40*d,leap+5);
                key(t+.51*d,leap+6);
                key(t+.63*d,leap+7);
                key(t+.76*d,leap+8);
                key(t+.86*d,leap+9);
                key(hop.Land,leap+10);
                if (i+1<hops.Length)
                {
                    key(hop.Land+1d/KittenStrip.Fps,leap+11);
                    key(hop.Land+2d/KittenStrip.Fps,leap+1);
                }
            }
            key(Touchdown+.14*settle,leap+11);
            key(Touchdown+.34*settle,KittenFilm.Run+2);
            key(Touchdown+.59*settle,KittenFilm.Run+1);
            key(Touchdown+.74*settle,KittenFilm.Run);
            key(Touchdown+.97*settle,KittenFilm.Sit);
        }

        internal CatSample Sample(double time) { return strip.At(time); }
        internal int Cel(double time) { return Sample(time).Key; }

        internal RectangleF Body(double time)
        {
            // A compact sidebar may require a different size at one end.
            // Ease to it once over the trip, independently of each stride.
            float scale = Smooth(time,Depart,Touchdown);
            float w = fromSize.Width+(toSize.Width-fromSize.Width)*scale;
            float h = fromSize.Height+(toSize.Height-fromSize.Height)*scale;
            // Match Origin's integer centering even for odd widths on a
            // negative-coordinate display. Rounding twice can shift a pixel.
            int x0 = (Size.Width-fromSize.Width)/2, x1 = (Size.Width-toSize.Width)/2;
            return new RectangleF(x0+(x1-x0)*scale,Size.Height-h,w,h);
        }

        internal Rectangle ScreenBody(double time)
        {
            var r = Body(time);
            r.Offset(Location(time));
            return Rectangle.Round(r);
        }

        internal bool Facing(double time)
        {
            // Change direction while still looking forward. Mirroring a
            // side-on drawing displaces the head by half a body length.
            return time<=0 || time<(Walking ? stepStart : ready) ? facing : Right;
        }

        private Hop LitHop(double time)
        {
            if (!Walking)
                foreach (var hop in hops)
                    if (hop.Light.Visible(time)) return hop;
            return null;
        }

        internal Rectangle Surface(double time)
        {
            var lit = LitHop(time);
            return lit==null ? new Rectangle(Location(time),Size) : lit.LitArea;
        }

        internal void Paint(Graphics g, double time)
        {
            var lit = LitHop(time);
            if (lit!=null) lit.Light.Paint(g,Location(time),time);
            Calico.PaintSample(g,Body(time),Sample(time),Facing(time),Walking || time<Depart || time>=Touchdown);
        }
    }
}
