using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace nondara
{
    internal sealed partial class MainWindow
    {
        internal BrandTitle PreviewHeader { get { return sidebar.Controls.OfType<BrandTitle>().Single(); } }

        internal StartupIntro PreviewIntro(string theme, bool withPet = true)
        {
            store.Data.Theme = theme;
            Render();
            // Reserve the same perch as a live kitten without opening a desktop window.
            var size = withPet ? Ui.DeviceSize(152, 140) : Size.Empty;
            ArrangeSidebar(size);
            var preview = new StartupIntro(sidebar, main, brandArt, delegate { }) { Size = ClientSize };
            if (withPet) preview.SetCompanion(RectangleToClient(CatLaunchSlot()), size, true, false, () => true);
            preview.CaptureDashboard();
            return preview;
        }
    }

    // Render the real intro with an isolated example window. No desktop capture.
    internal static class BrandPreview
    {
        [STAThread]
        private static void Main(string[] args)
        {
            string root = Path.GetFullPath(args[0]);
            bool travel = args.Length>1 && args[1]=="travel";
            Directory.CreateDirectory(root);
            string directory = Path.Combine(Path.GetTempPath(), "nondara-animation-" + Guid.NewGuid().ToString("N"));
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                var store = new Store(directory);
                DemoData.Seed(store, false);
                DemoData.SeedCourses(store);
                store.Change(d => { d.InterfaceZoom = 100; d.Theme = "dark"; d.ReduceMotion = true; });
                using (var activation = new EventWaitHandle(false, EventResetMode.AutoReset))
                using (var window = new MainWindow(store, activation, true, true))
                {
                    window.SkipStartup = true;
                    window.ShowInTaskbar = false;
                    window.Opacity = 0;
                    window.StartPosition = FormStartPosition.Manual;
                    if (travel) window.FormBorderStyle = FormBorderStyle.None;
                    window.Location = new Point(-20000, -20000);
                    window.ClientSize = new Size(1080, travel ? 760 : 688);
                    window.Show();
                    Application.DoEvents();
                    if (travel) RenderTravel(window,Path.Combine(root,"cat-return.gif"));
                    else
                    {
                        foreach (var theme in new[] { "dark", "light" })
                        {
                            using (var intro = window.PreviewIntro(theme, false)) CheckClock(intro, window.PreviewHeader);
                            using (var intro = window.PreviewIntro(theme))
                            {
                                Render(intro, Path.Combine(root, theme == "dark" ? "brand-dark.gif" : "brand.gif"));
                                CheckClock(intro, window.PreviewHeader);
                            }
                        }
                    }
                    window.ExitImmediately();
                }
                if (travel) return;
                string file = Path.Combine(root, "course-template.xlsx");
                CourseSheet.SaveTemplate(file);
                if (CourseSheet.Load(file, Course.Monday(DateTime.Today)).Count != 3)
                    throw new InvalidDataException("Invalid course template");
                Console.WriteLine("Verified template with three course rows.");
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        // GDI+'s default GIF conversion dithers solid colours. Select the actual
        // scene colours, favouring large flat areas and high-contrast outlines.
        private sealed class Swatch
        {
            internal Color Rgb;
            internal int Count;
            internal double Weight;
            internal int Distance = Int32.MaxValue;
            internal byte Index;
        }

        private static byte[] EncodeFrame(Bitmap bitmap)
        {
            var bounds = new Rectangle(Point.Empty, bitmap.Size);
            var pixels = bitmap.LockBits(bounds, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            var rgba = new int[bitmap.Width * bitmap.Height];
            try { Marshal.Copy(pixels.Scan0, rgba, 0, rgba.Length); }
            finally { bitmap.UnlockBits(pixels); }
            var map = new Dictionary<int, Swatch>();
            foreach (int value in rgba)
            {
                Swatch color;
                if (!map.TryGetValue(value, out color))
                    map.Add(value, color = new Swatch { Rgb = Color.FromArgb(value | (255 << 24)) });
                color.Count++;
            }
            var colors = map.Values.OrderByDescending(c => c.Count).ToArray();
            foreach (var c in colors) c.Weight = Math.Sqrt(c.Count);
            using (var indexed = new Bitmap(bitmap.Width, bitmap.Height, PixelFormat.Format8bppIndexed))
            using (var stream = new MemoryStream())
            {
                var palette = indexed.Palette;
                Color pick = colors[0].Rgb;
                for (int i = 0; i < Math.Min(256, colors.Length); i++)
                {
                    palette.Entries[i] = pick;
                    double best = -1;
                    Color next = pick;
                    foreach (var c in colors)
                    {
                        int r = c.Rgb.R - pick.R, g = c.Rgb.G - pick.G, b = c.Rgb.B - pick.B;
                        int d = 2 * r * r + 3 * g * g + 2 * b * b;
                        if (d < c.Distance) { c.Distance = d; c.Index = (byte)i; }
                        double error = c.Distance * c.Weight;
                        if (error > best) { best = error; next = c.Rgb; }
                    }
                    pick = next;
                }
                indexed.Palette = palette;
                var data = indexed.LockBits(bounds, ImageLockMode.WriteOnly, PixelFormat.Format8bppIndexed);
                try
                {
                    byte[] bytes = new byte[data.Stride * bitmap.Height];
                    for (int y = 0; y < bitmap.Height; y++)
                        for (int x = 0; x < bitmap.Width; x++)
                            bytes[y * data.Stride + x] = map[rgba[y * bitmap.Width + x]].Index;
                    Marshal.Copy(bytes, 0, data.Scan0, bytes.Length);
                }
                finally { indexed.UnlockBits(data); }
                indexed.Save(stream, ImageFormat.Gif);
                return stream.ToArray();
            }
        }

        // Compare the last painted frame with the real control. Drawing the
        // icon twice would darken its anti-aliased edges at the handoff.
        private static void CheckClock(StartupIntro intro, BrandTitle header)
        {
            using (var frame = new Bitmap(intro.Width,intro.Height))
            using (var expected = new Bitmap(header.Width,header.Height))
            using (var g = Graphics.FromImage(frame))
            {
                var stage = new Rectangle(frame.Width/3,0,frame.Width/3,frame.Height/2);
                var target = BrandTitle.Clock;
                Func<int,Rectangle,int> orange = (ms,area) =>
                {
                    intro.PaintFrame(g,ms/(float)intro.Milliseconds);
                    int count = 0;
                    for (int y=area.Top;y<area.Bottom;y+=2)
                        for (int x=area.Left;x<area.Right;x+=2)
                        {
                            var c = frame.GetPixel(x,y);
                            if (c.R > 190 && c.R > c.G+25 && c.G > c.B+25) count++;
                        }
                    return count;
                };
                int pivot = orange(90,stage), waves = orange(490,stage), full = orange(1080,stage);
                if (waves <= pivot+100 || full <= waves+100)
                    throw new InvalidDataException("The clock rim did not unfold.");
                if (orange(intro.Milliseconds,target)<50)
                    throw new InvalidDataException("The clock did not land on the sidebar.");
                header.DrawToBitmap(expected,header.ClientRectangle);
                var logo = Rectangle.Union(target,BrandTitle.Seal);
                for (int y=logo.Top;y<logo.Bottom;y++)
                    for (int x=logo.Left;x<logo.Right;x++)
                        if (frame.GetPixel(x,y)!=expected.GetPixel(x,y))
                            throw new InvalidDataException("The final logo does not match the sidebar at "+x+","+y);
                Console.WriteLine("Verified clock sweep and single landing at {0}ms.",intro.Milliseconds);
            }
        }

        private static void Render(StartupIntro intro, string path)
        {
            int frames = (int)Math.Round(intro.Milliseconds * KittenStrip.Fps / 1000d);
            Sequence(path, intro.Width, intro.Height, frames, intro.Milliseconds, 125,
                (g,n) => intro.PaintFrame(g, (float)n / frames));
        }

        // Demo of the same route and print used by the live layered window.
        // No desktop capture or changes to the user's saved pet position.
        private static void RenderTravel(MainWindow window,string path)
        {
            var size = new Size(152,140);
            var slot = window.CatLaunchSlot();
            var seat = CatEntrance.PerchBounds(slot,size);
            var screen = Rectangle.Inflate(window.Bounds,30,28);
            screen.Width+=182;
            var home = new Rectangle(screen.Right-184,screen.Bottom-162,size.Width,size.Height);
            var drop = seat;
            drop.Offset(164,0);
            var arrive = new CatEntrance(home,seat,size,screen.Top,KittenFilm.Sit,true,false,true);
            var walk = new CatEntrance(drop,seat,size,screen.Top,KittenFilm.Held(.55),false,false,false);
            var leave = new CatEntrance(slot,home,screen.Top);
            var held = KittenStrip.Action(CatPose.Carry,double.PositiveInfinity);
            const float ratio=.7f;
            int w=(int)(screen.Width*ratio),h=(int)(screen.Height*ratio);
            double lift=arrive.Duration+.46,release=lift+.58,close=release+walk.Duration+.48;
            int count=(int)Math.Ceiling((close+leave.Duration)*KittenStrip.Fps);
            var boxes=new Rectangle[count+1];
            using(var sky=PreviewSky.Create(new Size(w+36,h+36),false))
            using(var manager=new Bitmap(window.Width,window.Height))
            using(var portal=new PortalFold(window,seat,leave))
            {
                window.DrawToBitmap(manager,new Rectangle(Point.Empty,manager.Size));
                Sequence(path,w,h,count,10*(int)Math.Round(count*100d/KittenStrip.Fps),75,(g,n)=>
                {
                    double t=n/(double)KittenStrip.Fps;
                    g.DrawImageUnscaled(sky,-18,-18);
                    g.ScaleTransform(ratio,ratio);
                    g.TranslateTransform(-screen.Left,-screen.Top);
                    if (t<close)
                    {
                        using(var border=Ui.Rounded(window.Bounds,12))
                        {
                            var state=g.Save();
                            g.SetClip(border);
                            g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            g.DrawImage(manager,window.Bounds);
                            g.Restore(state);
                        }
                    }
                    else if (t-close<PortalFold.End) portal.Paint(g,t-close);

                    bool carry=t>=lift && t<release;
                    var trip=t<lift ? arrive : t<close ? walk : leave;
                    double time=t<lift ? t : t<close ? t-release : t-close;
                    var origin=trip.Location(time);
                    if (carry)
                    {
                        float f=(float)Math.Min(1,(t-lift)/.5);
                        f=f*f*(3-2*f);
                        origin=new Point(seat.X+(int)((drop.X-seat.X)*f),seat.Y-(int)(Math.Sin(f*Math.PI)*28));
                    }
                    var box=carry ? new Rectangle(origin,size) : trip.Surface(time);
                    if (t>=close && t<close+PortalFold.End) box=screen;
                    boxes[n]=Rectangle.Inflate(Rectangle.Ceiling(new RectangleF((box.X-screen.X)*ratio,(box.Y-screen.Y)*ratio,
                        box.Width*ratio,box.Height*ratio)),3,3);
                    g.TranslateTransform(origin.X,origin.Y);
                    if (carry)
                    {
                        Calico.PaintSample(g,new Rectangle(Point.Empty,size),held.At(t-lift),false);
                        // System cursors are drawn in device coordinates. Keep
                        // this preview pointer in the same space as the paws.
                        var arrow=new Point[]{new Point(79,71),new Point(80,96),new Point(86,90),
                            new Point(93,102),new Point(98,99),new Point(91,87),new Point(101,87)};
                        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        g.FillPolygon(Brushes.White,arrow);
                        using(var pen=new Pen(Color.FromArgb(33,37,54),1.5f)) g.DrawPolygon(pen,arrow);
                    }
                    else trip.Paint(g,time);
                },n=>Rectangle.Union(boxes[n],boxes[n-1]));
            }
        }

        internal static void Sequence(string path, int width, int height, int frames, int milliseconds, int hold,
            Action<Graphics,int> draw, Func<int,Rectangle> changed = null)
        {
            using (var bitmap = new Bitmap(width, height, PixelFormat.Format32bppRgb))
            using (var file = new BinaryWriter(File.Create(path)))
            {
                file.Write(Encoding.ASCII.GetBytes("GIF89a"));
                file.Write((ushort)bitmap.Width);
                file.Write((ushort)bitmap.Height);
                file.Write(new byte[] { 112, 0, 0, 33, 255, 11 });
                file.Write(Encoding.ASCII.GetBytes("NETSCAPE2.0"));
                file.Write(new byte[] { 3, 1, 0, 0, 0 });
                for (int frame = 0; frame <= frames; frame++)
                {
                    using (var graphics = Graphics.FromImage(bitmap))
                        draw(graphics, frame);
                    int delay = frame == frames ? hold : (frame + 1) * milliseconds / (frames * 10)
                        - frame * milliseconds / (frames * 10);
                    var full = new Rectangle(Point.Empty,bitmap.Size);
                    var region = frame==0 || changed==null ? full : Rectangle.Intersect(full,changed(frame));
                    byte[] data;
                    if (region==full) data=EncodeFrame(bitmap);
                    else using (var crop=bitmap.Clone(region,bitmap.PixelFormat)) data=EncodeFrame(crop);
                    // Move the single-frame palette to a local table after the descriptor.
                    int table = 3 << ((data[10] & 7) + 1);
                    int descriptor = 13 + table;
                    if (data[descriptor] == 33 && data[descriptor + 1] == 249) descriptor += 8;
                    if ((data[10] & 128) == 0 || data[descriptor] != 44 || (data[descriptor + 9] & 128) != 0)
                        throw new InvalidDataException("Unrecognized GDI+ frame layout.");
                    file.Write(new byte[] { 33, 249, 4, 4, (byte)delay, 0, 0, 0 });
                    file.Write((byte)44);
                    file.Write((ushort)region.Left);
                    file.Write((ushort)region.Top);
                    file.Write(data, descriptor+5, 4);
                    file.Write((byte)(128 | (data[descriptor + 9] & 64) | (data[10] & 7)));
                    file.Write(data, 13, table);
                    file.Write(data, descriptor + 10, data.Length - descriptor - 11);
                }
                file.Write((byte)59);
            }
            using (var gif = System.Drawing.Image.FromFile(path))
            {
                if (gif.GetFrameCount(FrameDimension.Time) != frames + 1)
                    throw new InvalidDataException("Invalid GIF frame count");
                var delays = gif.GetPropertyItem(0x5100).Value;
                int duration = 0;
                for (int i = 0; i < frames; i++) duration += 10 * BitConverter.ToInt32(delays, i * 4);
                if (duration != milliseconds) throw new InvalidDataException("Invalid GIF timing");
                Console.WriteLine("Verified {0} frames at {1}x{2}, {3}ms + hold ({4:N0} bytes).",
                    frames + 1, gif.Width, gif.Height, duration, new FileInfo(path).Length);
            }
        }
    }
}
