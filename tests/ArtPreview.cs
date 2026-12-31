using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace nondara
{
    internal static class ArtPreview
    {
        private static void CheckEntrance()
        {
            var work = new Rectangle(-1920,-240,1920,1080);
            foreach (int zoom in new[] {100,125,175,250})
            foreach (bool right in new[] {true,false})
            {
                var size = new Size(152*zoom/100,140*zoom/100);
                var slot = new Rectangle(-1450,380,190,zoom==100 ? 182 : 45);
                var target = new Rectangle(new Point(right ? -size.Width : work.Left,right ? work.Bottom-size.Height : work.Top),size);
                var flight = new CatEntrance(slot,target,work.Top);
                var p = flight.Location(0);
                var body = flight.Body(CatEntrance.Takeoff);
                body.Offset(p);
                if (flight.Right!=right || !RectangleF.Inflate(slot,.01f,.01f).Contains(body) ||
                    flight.Location(CatEntrance.Takeoff)!=p || flight.Location(flight.Touchdown)!=target.Location ||
                    flight.Location(flight.Duration)!=target.Location || flight.Body(flight.Duration).Size!=size)
                    throw new InvalidOperationException("Sidebar fit or landing failed at " + zoom);
                var poses = new System.Collections.Generic.HashSet<int>();
                int highest = p.Y;
                for (double time=0;time<=flight.Duration;time+=.01)
                {
                    var next = flight.Location(time);
                    if (next.Y<work.Top || (right ? next.X<p.X : next.X>p.X))
                        throw new InvalidOperationException("Flight goes offscreen or doubles back");
                    highest=Math.Min(highest,next.Y);
                    int cel = flight.Cel(time);
                    if (cel>=KittenFilm.Leap) poses.Add(cel);
                    p = next;
                }
                if (poses.Count!=12 || highest>=flight.Location(0).Y)
                    throw new InvalidOperationException("Expected a complete arc and 12 distinct leap drawings");
                var perch = CatEntrance.PerchBounds(slot,size);
                var back = new CatEntrance(target,perch,size,work.Top,KittenFilm.Sit,right,false,true);
                if (back.ScreenBody(0)!=target || back.ScreenBody(back.Duration)!=perch || back.Walking ||
                    back.Facing(back.Touchdown)==right)
                    throw new InvalidOperationException("Return flight did not line up with the seat at "+zoom);
                var near = perch;
                near.Offset(perch.Width/2,0);
                var steps = new CatEntrance(near,perch,size,work.Top,KittenFilm.Carry+5,false,false,false);
                if (!steps.Walking || steps.ScreenBody(0)!=near || steps.ScreenBody(steps.Duration)!=perch)
                    throw new InvalidOperationException("Step alignment failed at "+zoom);
                int last = near.Left;
                for (double t=0;t<=steps.Duration;t+=.01)
                {
                    var frame = steps.ScreenBody(t);
                    if (frame.Bottom!=perch.Bottom || frame.Left>last || frame.Left<perch.Left)
                        throw new InvalidOperationException("Walk leaves the ground or overshoots");
                    last = frame.Left;
                }
            }
            Console.WriteLine("PASS return jumps and grounded steps at all four scales");
            Console.WriteLine("PASS sidebar geometry, 100/125/175/250% pet scales, narrow gaps, left and right flights and top-edge landings");
        }

        private static void CheckFold()
        {
            // Sub-millisecond samples around the fade used to abort the cat's
            // flight when GDI+ rejected an almost invisible closing arc.
            var perch = new Rectangle(138,-678,297,274);
            var home = new Rectangle(2178,-400,304,280);
            var flight = new CatEntrance(perch,home,-1600);
            using (var window = new System.Windows.Forms.Form {
                ShowInTaskbar=false, FormBorderStyle=System.Windows.Forms.FormBorderStyle.None,
                StartPosition=System.Windows.Forms.FormStartPosition.Manual,
                Bounds=new Rectangle(85,-1553,2124,1398) })
            using (var portal = new PortalFold(window,perch,flight))
            using (var image = new Bitmap(730,622))
            using (var g = Graphics.FromImage(image))
            {
                g.TranslateTransform(-79,935);
                for (int i=0;i<=100;i++) portal.Paint(g,PortalFold.End-i*.00005);
            }
            Console.WriteLine("PASS portal fade completes without cancelling a jump");
        }

        private static void CheckStars()
        {
            foreach (int zoom in new[] {100,125,175,250})
            foreach (int direction in new[] {-1,1})
            {
                var size = new Size(152*zoom/100,140*zoom/100);
                var from = new Rectangle(new Point(-2250,-800),size);
                var to = from;
                foreach (int lengths in new[] {1,2,4,7,13,29})
                {
                    to = from;
                    to.Offset(direction*lengths*size.Width,lengths==1 ? 0 : -size.Height/2);
                    var r = new CatEntrance(from,to,size,-1600,KittenFilm.Sit,false,false,false);
                    if (r.Walking!=(lengths==1) || r.HopCount!=(lengths==1 ? 0 : lengths==2 ? 1 :
                        lengths==4 ? 2 : lengths==7 ? 3 : lengths==13 ? 5 : 7))
                        throw new InvalidOperationException("Incorrect number of steps for "+lengths+" body lengths");
                    if (r.ScreenBody(0)!=from || r.ScreenBody(r.Duration)!=to ||
                        r.Surface(r.Duration)!=to || r.Duration>4.25)
                        throw new InvalidOperationException("Long route did not finish cleanly");
                    for (double t=0;t<r.Duration;t+=.011)
                        if (!r.Surface(t).Contains(r.ScreenBody(t)))
                            throw new InvalidOperationException("The light surface clipped the moving cat");
                    for (int i=0;i<r.HopCount;i++)
                    {
                        double contact = r.Contact(i);
                        if (r.Cel(contact)!=KittenFilm.Leap+10 ||
                            r.Surface(contact-.007).Size!=size || r.Surface(contact+.08).Size==size)
                            throw new InvalidOperationException("Contact is out of phase with the paw drawing");
                        if (i+1==r.HopCount) continue;
                        var station = r.ScreenBody(contact);
                        var loaded = r.ScreenBody(contact+.055);
                        var rebound = r.ScreenBody(contact+.26);
                        if (station.Bottom!=loaded.Bottom || direction*(loaded.X-station.X)<=0 ||
                            rebound.Bottom>=loaded.Bottom || direction*(rebound.X-loaded.X)<=0 ||
                            r.Cel(contact+.055)!=KittenFilm.Leap+11)
                            throw new InvalidOperationException("Missed a compression or push-off at "+
                                zoom+"% step "+i+" of "+r.HopCount);
                        if (lengths!=7) continue;
                        // Sample below the foot, first at impact and then again
                        // after the drawing has moved on to the next arc.
                        int px = station.Left+station.Width/2+(int)Math.Round(direction*station.Width*38/208d);
                        int py = station.Bottom-station.Height/27;
                        foreach (double t in new[] {contact+.085,contact+.245})
                        {
                            var rect = r.Surface(t);
                            using (var image = new Bitmap(rect.Width,rect.Height,PixelFormat.Format32bppPArgb))
                            using (var g = Graphics.FromImage(image))
                            {
                                var origin = r.Location(t);
                                g.TranslateTransform(origin.X-rect.Left,origin.Y-rect.Top);
                                r.Paint(g,t);
                                bool lit = false;
                                for (int x=px-3;x<=px+3;x++)
                                {
                                    var pixel = image.GetPixel(x-rect.Left,py-rect.Top);
                                    lit |= pixel.A>48 && pixel.R>192 && pixel.G>134;
                                }
                                if (!lit) throw new InvalidOperationException("Missing stationary starlight below the paw at "+
                                    zoom+"% step "+i+" time "+t);
                            }
                        }
                    }
                }
            }
            Console.WriteLine("PASS walk, single hop and two to seven bounds in both directions at four scales");
            Console.WriteLine("PASS paw contact, planted rebound, fixed star pixels, surface coverage and cleanup");
        }

        private static void CheckMotion()
        {
            int count = 0, cellWidth = 176, cellHeight = 164;
            using (var image = new Bitmap(208,192,PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(image))
            using (var sheet = new Bitmap(cellWidth*6,cellHeight*KittenFilm.Pages.Length*2))
            using (var proofs = Graphics.FromImage(sheet))
            {
                int[] pixels = new int[image.Width*image.Height];
                var cells = new int[pixels.Length];
                for (int i=0;i<KittenFilm.Pages.Length*KittenFilm.PerPage;i++)
                {
                    g.Clear(Color.Transparent);
                    Calico.PaintFrame(g,new Rectangle(0,0,208,192),i,false);
                    int column = i%6*cellWidth, row = i/6*cellHeight;
                    proofs.FillRectangle((i/12)%2==0 ? Brushes.MidnightBlue : Brushes.AliceBlue,column,row,cellWidth,cellHeight);
                    proofs.DrawImage(image,new Rectangle(column,row,cellWidth,cellHeight));
                    var data = image.LockBits(new Rectangle(Point.Empty,image.Size),ImageLockMode.ReadOnly,image.PixelFormat);
                    try { System.Runtime.InteropServices.Marshal.Copy(data.Scan0,pixels,0,pixels.Length); }
                    finally { image.UnlockBits(data); }
                    var probe = DesktopCat.CoatPoint(image.Size);
                    if (pixels[probe.Y*image.Width+probe.X] >= 0)
                        throw new InvalidOperationException("Occlusion probe outside coat: " + i);
                    int largest = 0, total = 0, outside=0;
                    for(int n=0;n<pixels.Length;n++)
                    {
                        if(pixels[n]>=0) continue;
                        int read = 0, end = 1;
                        pixels[n] = 0;
                        cells[0] = n;
                        while(read < end)
                        {
                            int p = cells[read++];
                            int x = p%208, y=p/208;
                            if(x==0 || y==0 || x==207 || y==191) outside++;
                            for(int j=0;j<4;j++)
                            {
                                int q = p+(j==0 ? -1 : j==1 ? 1 : j==2 ? -208 : 208);
                                if(q>=0 && q<pixels.Length && pixels[q]<0)
                                {
                                    cells[end++] = q;
                                    pixels[q] = 0;
                                }
                            }
                        }
                        largest = Math.Max(largest,end);
                        total += end;
                    }
                    if (largest < 5800 || outside!=0 || total-largest>18)
                        throw new InvalidOperationException(String.Format("Frame {0}: {1} clipped, {2} detached, {3} body",i,outside,total-largest,largest));
                    count++;
                }
                sheet.Save(Path.Combine(Environment.GetEnvironmentVariable("NONDARA_UI_PREVIEWS"),"frames.png"),ImageFormat.Png);
            }
            Console.WriteLine("PASS {0} whole cels with transparent margins",count);
            foreach(CatPose pose in Enum.GetValues(typeof(CatPose)))
            {
                var seen = new System.Collections.Generic.HashSet<int>();
                int held = KittenFilm.Frame(pose,0,0,3,210,false);
                for(int i=0;i<=180;i++)
                {
                    float p = i/180f;
                    double duration = pose==CatPose.Rest ? 10 : 3;
                    int frame = KittenFilm.Frame(pose,p*6,p,duration,210,true);
                    if (frame<0 || frame>=count || KittenFilm.Frame(pose,6*p,p,duration,210,false)!=held)
                        throw new InvalidOperationException("Invalid clip or still for "+pose);
                    seen.Add(frame);
                    foreach(int next in KittenFilm.ReturnFrom(frame))
                        if(next<0 || next>=count) throw new InvalidOperationException("Return clip "+pose);
                }
                if (seen.Count < (pose >= CatPose.Wash ? 12 : 4))
                    throw new InvalidOperationException("Missing motion for "+pose);
            }
            if (KittenFilm.Travel(0,1.2)!=0 || KittenFilm.Travel(.17f,1.2)!=0 ||
                KittenFilm.Travel(.9f,1.2)!=1 || KittenFilm.Travel(1,1.2)!=1)
                throw new InvalidOperationException("Travel outside gait");
            Console.WriteLine("PASS all {0} clips, stills, interruptions and turn timing",Enum.GetValues(typeof(CatPose)).Length);
        }

        private static void CheckActivities()
        {
            var random = new Random(104);
            var schedule = new CatActivities();
            for (int level=0; level<3; level++)
                foreach (bool locked in new[] {true,false})
                {
                    var seen = new System.Collections.Generic.HashSet<CatPose>();
                    CatPose previous = CatPose.Idle;
                    for (int i=0; i<80; i++)
                    {
                        CatPose pose = schedule.Next(random,level,locked);
                        bool moves = pose == CatPose.Walk || pose == CatPose.Run;
                        if (pose == previous || pose == CatPose.Treat || pose == CatPose.Carry ||
                            (moves && (locked || level==0)) || (!moves && CatActivities.Seconds(pose)<=0))
                            throw new InvalidOperationException("Unexpected automatic action " + pose);
                        previous = pose;
                        seen.Add(pose);
                    }
                    if (seen.Count < 6 || (level == 2 && !seen.Contains(CatPose.Dance)))
                        throw new InvalidOperationException("Missing activities for level " + level);
                }
            if (CatActivities.Touch(.16f,.71f,true) != CatPose.Yarn ||
                CatActivities.Touch(.16f,.71f,false) != CatPose.Roll)
                throw new InvalidOperationException("Mirrored hit testing");
            for (int i=5;i<120;i++)
            {
                int held = KittenFilm.Held(i/10d);
                var land = KittenFilm.ReturnFrom(held);
                if (held < KittenFilm.Carry+4 || held > KittenFilm.Carry+7 ||
                    land.Length==0 || land[land.Length-1]!=KittenFilm.Carry+11)
                    throw new InvalidOperationException("Unstable carry");
            }
            Console.WriteLine("PASS activity variety, mirrored touch, locks and landing");
        }

        private static readonly CatPose[] ShortActions = { CatPose.Yarn, CatPose.Treat, CatPose.Wash,
            CatPose.Knead, CatPose.Roll, CatPose.Drink, CatPose.Jump, CatPose.Stretch, CatPose.Dance };
        private static readonly CatPose[] Companions = { CatPose.Read, CatPose.Type, CatPose.Rest };

        private static void CheckRoutines()
        {
            foreach (var group in new[] { ShortActions, Companions, new[] { CatPose.Pat, CatPose.Curious } })
            foreach (var pose in group)
            {
                double duration = CatActivities.Seconds(pose);
                if (duration!=(group==Companions ? 30 : 10))
                    throw new InvalidOperationException("Unexpected activity length for "+pose);
                int previous=-1, changes=0, hops=0, turns=0, lastChange=0;
                for (int ms=0;ms<=duration*1000;ms+=20)
                {
                    double t=ms/1000d;
                    int cel=KittenFilm.Frame(pose,t,(float)(t/duration),duration,0,true);
                    if (cel<0 || cel>=KittenFilm.PerPage*KittenFilm.Pages.Length)
                        throw new InvalidOperationException("Invalid timed cel "+pose);
                    if (t>1.2 && t<29)
                    {
                        if (pose==CatPose.Read && (cel<KittenFilm.Book+3 || cel>KittenFilm.Book+10))
                            throw new InvalidOperationException("Book closed mid-session");
                        if (pose==CatPose.Type && (cel<KittenFilm.Laptop+3 || cel>KittenFilm.Laptop+10))
                            throw new InvalidOperationException("Laptop disappeared mid-session");
                    }
                    if (cel!=previous)
                    {
                        if (cel==KittenFilm.Hop+5) hops++;
                        if (cel==KittenFilm.Book+7) turns++;
                        previous=cel;
                        lastChange=ms;
                        changes++;
                    }
                    if (ms-lastChange>(pose==CatPose.Rest ? 4500 : 1450))
                        throw new InvalidOperationException("Frozen drawing "+pose+" at "+t);
                }
                if (changes<18 || (pose==CatPose.Read && turns<4) || (pose==CatPose.Jump && hops<3))
                    throw new InvalidOperationException("Insufficient action beats for "+pose);
            }
            Console.WriteLine("PASS ten-second play and touch routines, including full-speed individual hops");
            Console.WriteLine("PASS thirty-second reading, typing and naps with sustained props and movement");
        }

        // Window bounds can be constant while the artwork inside pulses.
        // Measure the silhouette itself with no shadow, travel or star pixels.
        private static void CheckFlightScale()
        {
            var size=new Size(208,192);
            var flight=new CatEntrance(new Rectangle(2000,1000,208,192),new Rectangle(0,550,208,192),
                size,0,KittenFilm.Sit,false,false,true);
            var rect=new Rectangle(0,0,152,140);
            var pixels=new int[rect.Width*rect.Height];
            double min=double.MaxValue,max=0,last=0,worst=0,lastX=0,lastY=0,maxShift=0;
            using (var bitmap=new Bitmap(rect.Width,rect.Height,PixelFormat.Format32bppPArgb))
            using (var g=Graphics.FromImage(bitmap))
            for (int i=0;i<=KittenStrip.Tick(flight.Duration);i++)
            {
                double t=i/(double)KittenStrip.Fps;
                g.Clear(Color.Transparent);
                Calico.PaintSample(g,rect,flight.Sample(t),flight.Facing(t),false);
                var data=bitmap.LockBits(rect,ImageLockMode.ReadOnly,bitmap.PixelFormat);
                try { System.Runtime.InteropServices.Marshal.Copy(data.Scan0,pixels,0,pixels.Length); }
                finally { bitmap.UnlockBits(data); }
                double area=0,x=0,y=0;
                for (int k=0;k<pixels.Length;k++)
                {
                    int a=(int)((uint)pixels[k]>>24);
                    area+=a;
                    x+=a*(k%rect.Width);
                    y+=a*(k/rect.Width);
                }
                if (area==0) throw new InvalidOperationException("Blank flight frame "+i);
                x/=area; y/=area;
                if (i>0)
                {
                    worst=Math.Max(worst,Math.Abs(area-last)/area);
                    maxShift=Math.Max(maxShift,Math.Sqrt((x-lastX)*(x-lastX)+(y-lastY)*(y-lastY)));
                }
                min=Math.Min(min,area); max=Math.Max(max,area);
                last=area; lastX=x; lastY=y;
            }
            if (flight.HopCount<3 || min<max*.90 || worst>.06 || maxShift>7)
                throw new InvalidOperationException("Unstable silhouette in consecutive jumps");
            Console.WriteLine("PASS {0} jumps, max change in alpha area {1:P1}, max local shift {2:F2} px",
                flight.HopCount,worst,maxShift);
        }

        private static void CheckPlayback(string root)
        {
            const int w=152,h=140;
            var rect=new Rectangle(0,0,w,h);
            var pixels=new int[w*h];
            var probe=DesktopCat.CoatPoint(rect.Size);
            var cases=new[] {CatPose.Read,CatPose.Type,CatPose.Rest,CatPose.Yarn,CatPose.Dance,
                CatPose.Treat,CatPose.Wash,CatPose.Knead,CatPose.Roll,CatPose.Drink,CatPose.Jump,
                CatPose.Stretch,CatPose.Pat,CatPose.Curious};
            using (var gallery=new Bitmap(w*7,h*cases.Length))
            using (var grid=Graphics.FromImage(gallery))
            using (var bitmap=new Bitmap(w,h,PixelFormat.Format32bppPArgb))
            using (var g=Graphics.FromImage(bitmap))
            {
                grid.Clear(Color.FromArgb(44,48,76));
                int row=0;
                foreach (var pose in cases)
                {
                    double duration=CatActivities.Seconds(pose);
                    var strip=KittenStrip.Action(pose,duration);
                    if (strip.Count!=30*duration) throw new InvalidOperationException("Frame count "+pose);
                    int changes=0,previous=0,lastArea=0;
                    int first=pose==CatPose.Read ? 113 : pose==CatPose.Type ? 47 : pose==CatPose.Yarn ? 83 : 71;
                    for (int i=0;i<strip.Count;i++)
                    {
                        var sample=strip.At(i/30d);
                        if (sample.Id!=strip.At((i+.95)/30d).Id)
                            throw new InvalidOperationException("Unstable sampling "+pose);
                        g.Clear(Color.Transparent);
                        Calico.PaintSample(g,rect,sample,false);
                        if (i>=first && i<first+7) grid.DrawImageUnscaled(bitmap,w*(i-first),h*row);
                        var data=bitmap.LockBits(rect,ImageLockMode.ReadOnly,bitmap.PixelFormat);
                        try { System.Runtime.InteropServices.Marshal.Copy(data.Scan0,pixels,0,pixels.Length); }
                        finally { bitmap.UnlockBits(data); }
                        if (pixels[probe.Y*w+probe.X]>=0)
                            throw new InvalidOperationException("Transparent coat probe for "+pose+" at frame "+i);
                        int area=0;
                        for (int k=0;k<pixels.Length;k++) area+=(int)((uint)pixels[k]>>24);
                        if (i>0 && Math.Abs(area-lastArea)>area*.04)
                            throw new InvalidOperationException("Abrupt size change in "+pose+" at frame "+i);
                        lastArea=area;
                        int hash=17;
                        for (int k=0;k<pixels.Length;k+=7) hash=unchecked(hash*31+pixels[k]);
                        if (i==0 || previous!=hash) changes++;
                        previous=hash;
                    }
                    if (changes!=strip.Count) throw new InvalidOperationException("Repeated frames for "+pose+": "+changes);
                    Console.WriteLine("PASS {0}: {1}/{2} consecutive rendered images change in {3}s",pose,changes,strip.Count,duration);
                    row++;
                }
                gallery.Save(Path.Combine(root,"cat-frames.png"),ImageFormat.Png);
            }
            var carry=KittenStrip.Action(CatPose.Carry,double.PositiveInfinity);
            if (carry.At(.4).Id!=carry.At(3.6).Id || carry.At(10).Id!=carry.At(13.2).Id)
                throw new InvalidOperationException("Carry loop changed");
            var idle=KittenStrip.Action(CatPose.Idle,0);
            if (idle.At(0).Id!=idle.At(5.8).Id) throw new InvalidOperationException("Idle loop changed");
            Console.WriteLine("PASS 30 fps timeline, idle and held loops");
        }

        // Three continuous companion activities above three successive rounds
        // of ordinary play. The GIF and desktop both use real elapsed seconds.
        private static void PlayPreview(string root)
        {
            const int width = 600, height = 416, frames = 30*KittenStrip.Fps;
            var strips=new System.Collections.Generic.Dictionary<CatPose,KittenStrip>();
            foreach (var pose in Companions) strips[pose]=KittenStrip.Action(pose,CatActivities.Seconds(pose));
            foreach (var pose in ShortActions) strips[pose]=KittenStrip.Action(pose,CatActivities.Seconds(pose));
            using (var backdrop = new Bitmap(width,height))
            using (var label = new Font("Microsoft YaHei UI",17,FontStyle.Regular,GraphicsUnit.Pixel))
            using (var timing = new Font("Microsoft YaHei UI",14,FontStyle.Regular,GraphicsUnit.Pixel))
            using (var ink = new SolidBrush(Color.FromArgb(52,44,79)))
            using (var muted = new SolidBrush(Color.FromArgb(97,88,120)))
            using (var center = new StringFormat { Alignment=StringAlignment.Center })
            using (var paper = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0,0,width,height),
                Color.FromArgb(255,247,232),Color.FromArgb(234,231,252),70))
            {
                using (var g = Graphics.FromImage(backdrop)) g.FillRectangle(paper,0,0,width,height);
                var boxes = new Rectangle[frames+1];
                int[] last = {-1,-1,-1,-1,-1,-1};
                Action<Graphics,int> render = (g,frame) =>
                {
                    g.DrawImageUnscaled(backdrop,0,0);
                    g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    double t = frame*30d/frames;
                    int round = Math.Min(2,(int)(t/10));
                    Rectangle dirty=Rectangle.Empty;
                    for (int i=0;i<6;i++)
                    {
                        var pose = i<3 ? Companions[i] : ShortActions[3*round+i-3];
                        double length = CatActivities.Seconds(pose);
                        double elapsed = i<3 ? t : t-10*round;
                        var cel = strips[pose].At(elapsed);
                        int x=100+i%3*200, y=5+i/3*203;
                        var rect = new Rectangle(x-80,y,160,148);
                        Calico.PaintSample(g,rect,cel,false);
                        g.DrawString(CatActivities.Name(pose),label,ink,x,y+147,center);
                        g.DrawString((int)length+" 秒",timing,muted,x,y+171,center);
                        if (last[i]!=cel.Id || frame%(10*KittenStrip.Fps)==0)
                        {
                            var patch = Rectangle.Inflate(rect,2,2);
                            if (frame%(10*KittenStrip.Fps)==0) patch.Height+=48;
                            dirty = dirty.IsEmpty ? patch : Rectangle.Union(dirty,patch);
                        }
                        last[i]=cel.Id;
                    }
                    boxes[frame]=dirty.IsEmpty ? new Rectangle(0,0,1,1) : dirty;
                };
                using (var sample = new Bitmap(width,height))
                {
                    using (var g = Graphics.FromImage(sample)) render(g,127);
                    sample.Save(Path.Combine(root,"cat-play.png"),ImageFormat.Png);
                }
                if (Environment.GetEnvironmentVariable("NONDARA_PLAY")=="1")
                    BrandPreview.Sequence(Path.Combine(root,"cat-play.gif"),width,height,frames-1,29970,3,render,
                        n=>boxes[n]);
            }
        }

        [STAThread]
        private static void Main(string[] args)
        {
            try { RenderAll(args); }
            catch (Exception e)
            {
                while (e!=null)
                {
                    Console.Error.WriteLine(e.GetType().Name+" "+e.Message);
                    e=e.InnerException;
                }
                Environment.ExitCode=1;
            }
        }

        private static void GoldPreview(string root)
        {
            var now=new DateTime(2027,1,4,14,2,0,DateTimeKind.Local).ToUniversalTime();
            var item=new TaskItem { Title="冬日摄影展", Category="创作", Priority=1, StartUtc=now.AddDays(-2),
                DueUtc=now.AddDays(5).AddHours(17), DialStyle="orbit" };
            var data=new AppData { Theme="dark", DialText=new DialTypography {
                NumberFinish="amber", TextColor="#FFFFFF", Scale=115 } };
            var read=Dial.Read(item,now,data);
            var frame=new Rectangle(0,2,380,394);
            var chart=WidgetFace.ChartBounds(frame);
            // As on the desktop, sample the lettering only once per reading.
            var shine=new GoldSparkles();
            using (var sky=PreviewSky.Create(new Size(380,396),false))
            using (var ink=new Bitmap(sky.Width,sky.Height,PixelFormat.Format32bppPArgb))
            {
                using (var g=Graphics.FromImage(ink))
                    WidgetFace.Paint(g,frame,item,read,data.Theme,false,data,letteringOnly:true,cachedGold:shine);
                Action<Graphics,double> render=(g,t)=>
                {
                    g.Clear(Color.FromArgb(20,37,73));
                    g.DrawImageUnscaled(sky,0,0);
                    // Like the font editor, keep the sky and the dial fixed.
                    WidgetFace.PaintOrbit(g,chart,WidgetFace.Accent(item,read,data.Theme),read,1,.8f,0,true);
                    g.DrawImageUnscaled(ink,0,0);
                    shine.Paint(g,t);
                };
                using (var still=new Bitmap(sky.Width,sky.Height))
                using (var g=Graphics.FromImage(still))
                {
                    int changes=0;
                    render(g,0);
                    using (var start=(Bitmap)still.Clone())
                    foreach (double t in new[]{0,.65,.77,1.3,1.52,1.66,2.6})
                    {
                        render(g,t);
                        still.Save(Path.Combine(root,"glint-"+(int)Math.Round(t*100)+".png"),ImageFormat.Png);
                        for (int y=0;y<still.Height;y++)
                        for (int x=0;x<still.Width;x++)
                        {
                            var old=start.GetPixel(x,y);
                            var pixel=still.GetPixel(x,y);
                            if (pixel.ToArgb()==old.ToArgb()) continue;
                            if (t==0 || x<75 || x>330 || y<120 || y>=225)
                                throw new InvalidOperationException("Sparkles shifted or escaped the number band");
                            if (ink.GetPixel(x,y).A==255 && Math.Abs(pixel.B-old.B)>30) changes++;
                        }
                    }
                    if (changes<100) throw new InvalidOperationException("No sparkle on cached digits");
                    Console.WriteLine("PASS repeatable glitter, animated digits and still metadata, title, dates and units");
                    foreach (bool reduced in new[]{false,true})
                    {
                        data.ReduceMotion=reduced;
                        data.DialMotion=reduced ? 2 : 0;
                        Action<double> fixedFace=t=>{
                            g.Clear(Color.Transparent);
                            WidgetFace.Paint(g,frame,item,read,data.Theme,false,data,highlightTime:t);
                        };
                        fixedFace(0);
                        using (var start=(Bitmap)still.Clone())
                        {
                            fixedFace(1.3);
                            for (int y=120;y<225;y++)
                            for (int x=75;x<=330;x++)
                                if (start.GetPixel(x,y).ToArgb()!=still.GetPixel(x,y).ToArgb())
                                    throw new InvalidOperationException("Gold glitter moves with animation disabled");
                        }
                    }
                    data.ReduceMotion=false;
                    data.DialMotion=1;
                    Console.WriteLine("PASS identical static glitter with reduced motion and dial animations off");
                    var watch=System.Diagnostics.Stopwatch.StartNew();
                    for (int i=0;i<240;i++) shine.Paint(g,i*GoldSparkles.PreviewDuration/240000d);
                    Console.WriteLine("PASS cached gold sparkles, 240 active frames: {0:0.000} ms per frame",
                        watch.Elapsed.TotalMilliseconds/240);
                }
                if (Environment.GetEnvironmentVariable("NONDARA_GOLD_PREVIEW")=="1")
                    BrandPreview.Sequence(Path.Combine(root,"dial-gold.gif"),sky.Width,sky.Height,119,
                        GoldSparkles.PreviewDuration-50,5,(g,n)=>render(g,n*.05),n=>new Rectangle(75,120,256,105));
            }
        }

        private static void RenderAll(string[] args)
        {
            string root = Path.GetFullPath(args[0]);
            Directory.CreateDirectory(root);
            Environment.SetEnvironmentVariable("NONDARA_UI_PREVIEWS", root);
            DesktopLayerSmoke.PriorityFaces();
            GoldPreview(root);
            CheckEntrance();
            CheckFlightScale();
            CheckFold();
            CheckStars();
            CheckMotion();
            CheckActivities();
            CheckRoutines();
            CheckPlayback(root);
            PlayPreview(root);
            var now = new DateTime(2027,1,4,14,2,12,DateTimeKind.Local).ToUniversalTime();
            var task = new TaskItem { Title = "完成插画初稿", Category = "创作", Priority = 1, CreatedUtc = now.AddHours(-1),
                StartUtc = now.AddHours(-1), DueUtc = now.AddSeconds(1668) };
            var data = new AppData { Theme = "dark" };
            var note = new PetMessage { Source = new Notice { TaskId = task.Id, Kind = "reminder" } };
            data.Tasks.Add(task);
            const int width = 732, height = 380, frames = 8*KittenStrip.Fps;
            var idle=KittenStrip.Action(CatPose.Idle,0);
            var walk=KittenStrip.Action(CatPose.Walk,2,127*Calico.Width/185f);
            var notify=KittenStrip.Action(CatPose.Notify,3.4);
            var celebrate=KittenStrip.Action(CatPose.Celebrate,1.6);
            using (var sky = PreviewSky.Create(new Size(width,height),false))
            {
                Action<Graphics,int> render = (g,frame) =>
                {
                    g.Clear(Color.FromArgb(20,37,73));
                    g.DrawImageUnscaled(sky,0,0);
                    double t = frame / (double)KittenStrip.Fps;
                    var when = now.AddSeconds((int)t);
                    float hover = (float)Math.Max(0, Math.Min(1,Math.Min((t-1.3)*5,(2.8-t)*5)));
                    WidgetFace.Paint(g,new Rectangle(31,22,320,344),task,Dial.Read(task,when),"dark",false,data,60,1,false,hover,t);
                    var pose = t < 1 ? CatPose.Idle : t < 3 ? CatPose.Walk : t < 6.4 ? CatPose.Notify : CatPose.Celebrate;
                    float x = t <= 1 ? 535 : t >= 3 ? 408 : 535 - 127*KittenFilm.Travel((float)(t-1)/2,2);
                    var sample = t<1 ? idle.At(t) : t<3 ? walk.At(t-1) : t<6.4 ? notify.At(t-3) : celebrate.At(t-6.4);
                    Calico.PaintSample(g,new RectangleF(x,182,185,171),sample,false);
                    if (pose == CatPose.Notify)
                    {
                        note.Update(data, when);
                        NoticeBubble.Paint(g,new RectangleF(380,35,330,143),true,119,note,1,false,
                            t >= 5.8 ? PetAction.Complete : PetAction.None,t >= 6.25 ? PetAction.Complete : PetAction.None);
                    }
                };
                using (var still = new Bitmap(width,height))
                {
                    using (var graphics = Graphics.FromImage(still)) render(graphics,131);
                    still.Save(Path.Combine(root,"companion.png"),ImageFormat.Png);
                }
                if (Environment.GetEnvironmentVariable("NONDARA_ANIMATE") == "1")
                    BrandPreview.Sequence(Path.Combine(root,"companion.gif"),width,height,frames,8000,35,render);
            }
            if (Environment.GetEnvironmentVariable("NONDARA_ANIMATE") == "1")
            {
                // A continuous loop at the desktop playback speed. The first
                // and last exposures match, including the position of the cat.
                KittenStrip sequence=null;
                double lastBegin=-1;
                using (var sky = PreviewSky.Create(new Size(436,310),false))
                    BrandPreview.Sequence(Path.Combine(root,"calico-motion.gif"),436,310,15*KittenStrip.Fps,15000,15,(g,n) =>
                    {
                        double t = n/(double)KittenStrip.Fps;
                        g.Clear(Color.FromArgb(20,37,73));
                        g.DrawImageUnscaled(sky,0,0);
                        CatPose pose;
                        double begin, length;
                        if (t<1.65) { pose=CatPose.Curious; begin=0; length=1.65; }
                        else if (t<4.75) { pose=CatPose.Notify; begin=1.65; length=3.1; }
                        else if (t<6.3) { pose=CatPose.Celebrate; begin=4.75; length=1.55; }
                        else if (t<7.8) { pose=CatPose.Pat; begin=6.3; length=1.50; }
                        else if (t<12.1) { pose=CatPose.Rest; begin=7.8; length=4.3; }
                        else { pose=CatPose.Stretch; begin=12.1; length=2.9; }
                        if (begin!=lastBegin) { sequence=KittenStrip.Action(pose,length); lastBegin=begin; }
                        Calico.PaintSample(g,new RectangleF(62,12,300,277),sequence.At(t-begin),false);
                    });
            }
            using (var test = new Bitmap(300,326,PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(test))
            {
                var chart = WidgetFace.ChartBounds(new Rectangle(0,0,300,326));
                var reading = Dial.Read(task,now);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 240; i++)
                {
                    g.Clear(Color.Transparent);
                    WidgetFace.PaintOrbit(g,chart,Color.SlateBlue,reading,1,.8f,i*.08,false);
                }
                Console.WriteLine("Light orbit, 240 frames: {0:0.00} ms per frame",clock.Elapsed.TotalMilliseconds/240);
                clock.Restart();
                for (int i = 0; i < 240; i++)
                {
                    g.Clear(Color.Transparent);
                    Calico.PaintSample(g,new Rectangle(0,0,152,140),idle.At(i/(double)KittenStrip.Fps),false);
                }
                Console.WriteLine("Idle cat, 240 frames: {0:0.00} ms per frame",clock.Elapsed.TotalMilliseconds/240);
            }
            using (var strip = new Bitmap(1248,1152))
            using (var g = Graphics.FromImage(strip))
            {
                g.Clear(Color.FromArgb(38,42,61));
                var poses = new[] {CatPose.Jump,CatPose.Notify,CatPose.Walk,CatPose.Stretch,CatPose.Rest,CatPose.Run};
                float[] samples = {.04f,.12f,.17f,.22f,.30f,.49f};
                for (int y=0;y<6;y++)
                    for (int x=0;x<6;x++)
                    {
                        float progress = y == 4 ? samples[x]*.32f : y==2 ? samples[x]*.9f : samples[x];
                        var rect = new Rectangle(x*208,y*192,208,192);
                        Calico.Paint(g,rect,poses[y],1.4+progress*2,progress,false,true,160,y==4 ? 12 : 2);
                    }
                strip.Save(Path.Combine(root,"steps.png"),ImageFormat.Png);
            }
            using (var sheet = new Bitmap(960,720))
            using (var g = Graphics.FromImage(sheet))
            {
                for (int i = 0; i < 12; i++)
                {
                    var cell = new Rectangle(i%4*240,i/4*240,240,240);
                    g.FillRectangle(i%2==0 ? Brushes.AliceBlue : Brushes.MidnightBlue,cell);
                    Calico.Paint(g,new RectangleF(cell.X+16,cell.Y+8,208,192), i == 11 ? CatPose.Walk : (CatPose)i,
                        1.7, i == 11 ? .29f : .5f, i==11,true,160, i==7 ? 12 : 2);
                    g.DrawString(i == 11 ? "Step" : ((CatPose)i).ToString(),SystemFonts.MessageBoxFont,
                        i%2 == 0 ? Brushes.MidnightBlue : Brushes.AliceBlue,cell.X+89,cell.Y+202);
                }
                sheet.Save(Path.Combine(root,"calico.png"),ImageFormat.Png);
                g.Clear(Color.AliceBlue);
                for (int i = 0; i < 12; i++)
                    Calico.Paint(g,new RectangleF(i%4*240+16,i/4*240+12,208,192),CatPose.Walk, i*.21, i*.025f,false,true);
                sheet.Save(Path.Combine(root,"gait.png"),ImageFormat.Png);
            }
        }
    }
}
