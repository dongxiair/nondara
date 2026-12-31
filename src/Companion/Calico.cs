using System;
using System.IO;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace nondara
{
    internal sealed class CatPortrait : System.Windows.Forms.Control
    {
        private readonly KittenClock frames;
        private readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
        private double Elapsed { get { return watch.Elapsed.TotalSeconds; } }
        private KittenStrip strip;
        internal readonly System.Windows.Forms.ToolStripDropDown Actions;
        private double duration;
        private int painted = -1;
        internal bool Active
        {
            get { return active; }
            set
            {
                active = value;
                Cursor = active ? System.Windows.Forms.Cursors.Hand : System.Windows.Forms.Cursors.Default;
                if (!active) StopPreview();
            }
        }
        private bool active;
        internal CatPortrait()
        {
            AccessibleName = Brand.Pet + "预览";
            DoubleBuffered = true;
            frames = new KittenClock(this,()=>Elapsed,Advance);
            VisibleChanged += delegate { if (!Visible) StopPreview(); };
            Actions = CatActivities.Menu(Preview);
            Actions.Opening += (s,e) => e.Cancel = !Active || !Motion.Enabled;
            MouseUp += (s,e) =>
            {
                if (e.Button == System.Windows.Forms.MouseButtons.Right) Actions.Show(this,e.Location);
            };
            KeyDown += (s,e) =>
            {
                if (e.KeyCode == System.Windows.Forms.Keys.Apps || (e.Shift && e.KeyCode == System.Windows.Forms.Keys.F10))
                {
                    Actions.Show(this, Width/2, Height/2);
                    e.Handled = true;
                }
            };
            MouseEnter += delegate { if (!frames.Enabled) Preview(CatPose.Curious); };
            MouseClick += (s,e) =>
            {
                if (e.Button == System.Windows.Forms.MouseButtons.Left)
                    Preview(CatActivities.Touch(e.X/(float)Width, e.Y/(float)Height, false));
            };
        }
        private void Preview(CatPose action)
        {
            if (!Active || !Motion.Enabled) return;
            duration = CatActivities.Seconds(action);
            strip = KittenStrip.Action(action,duration);
            watch.Restart();
            frames.Enabled=true;
            frames.Resync();
            Invalidate();
        }
        private void Advance()
        {
            if (!Visible || Motion.Reduce || Elapsed>=duration) StopPreview();
            else if (Frame().Id!=painted) Invalidate();
        }
        private void StopPreview()
        {
            if (!frames.Enabled) return;
            frames.Stop();
            watch.Stop();
            Invalidate();
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { frames.Dispose(); Actions.Dispose(); }
            base.Dispose(disposing);
        }
        private CatSample Frame()
        {
            if (!Active || !frames.Enabled || Elapsed>=duration) return new CatSample(KittenFilm.Sit);
            return strip.At(Elapsed);
        }
        protected override void OnPaint(System.Windows.Forms.PaintEventArgs e)
        {
            e.Graphics.Clear(Parent.BackColor);
            var sample = Frame();
            painted = sample.Id;
            Calico.PaintSample(e.Graphics,ClientRectangle,sample,false);
        }
    }

    internal static partial class Calico
    {
        internal const int Width = 208, Height = 192;
        private static readonly Dictionary<int,long> MotionOffsets = new Dictionary<int,long>();
        private static readonly long[] Offsets = ReadIndex();
        private static readonly Dictionary<int,Bitmap> Cache = new Dictionary<int,Bitmap>();
        private static readonly Queue<int> Loaded = new Queue<int>();

        private static BinaryReader Open()
        {
            return new BinaryReader(typeof(Calico).Assembly.GetManifestResourceStream("nondara.Kitten.pack"));
        }

        private static long[] ReadIndex()
        {
            var offsets = new long[KittenFilm.Pages.Length*KittenFilm.PerPage];
            int n=0;
            using (var file = Open())
            {
                foreach (var page in KittenFilm.Pages)
                {
                    if (file.ReadString()!=page) throw new InvalidDataException("Invalid kitten animation sequence");
                    for (int i=0;i<KittenFilm.PerPage;i++)
                    {
                        offsets[n++] = file.BaseStream.Position;
                        int bytes = file.ReadInt32();
                        file.BaseStream.Seek(bytes,SeekOrigin.Current);
                    }
                }
                int fields=file.ReadInt32();
                for (int i=0;i<fields;i++)
                {
                    int pair=file.ReadInt32();
                    MotionOffsets.Add(pair,file.BaseStream.Position);
                    int bytes=file.ReadInt32();
                    file.BaseStream.Seek(bytes,SeekOrigin.Current);
                }
                if (file.BaseStream.Position != file.BaseStream.Length) throw new InvalidDataException("Invalid animation length");
            }
            return offsets;
        }

        // All drawing occurs on the UI thread. Keep the most recent clips in
        // premultiplied form and leave the remaining PNGs in the executable.
        private static Bitmap Picture(int frame)
        {
            Bitmap result;
            if (Cache.TryGetValue(frame,out result)) return result;
            using (var file = Open())
            {
                file.BaseStream.Position = Offsets[frame];
                using (var bytes = new MemoryStream(file.ReadBytes(file.ReadInt32())))
                using (var tile = new Bitmap(bytes))
                    result = tile.Clone(new Rectangle(Point.Empty,tile.Size),PixelFormat.Format32bppPArgb);
            }
            if (Loaded.Count>=28)
            {
                int oldest = Loaded.Dequeue();
                Cache[oldest].Dispose();
                Cache.Remove(oldest);
            }
            Cache.Add(frame,result);
            Loaded.Enqueue(frame);
            return result;
        }

        internal static void Paint(Graphics g,RectangleF rect,CatPose pose,double seconds,float phase,
            bool right,bool animated,float distance=160,double duration=2)
        {
            PaintFrame(g,rect,KittenFilm.Frame(pose,seconds,phase,duration,distance,animated),right);
        }

        internal static void PaintFrame(Graphics g,RectangleF rect,int frame,bool right,bool grounded = true)
        {
            PaintSample(g,rect,new CatSample(frame),right,grounded);
        }

        private static float Lift(int frame)
        {
            if (frame>=KittenFilm.Hop+4 && frame<=KittenFilm.Hop+8)
                return frame==KittenFilm.Hop+4 || frame==KittenFilm.Hop+8 ? .32f :
                    frame==KittenFilm.Hop+5 ? .64f : 1;
            if (frame>=KittenFilm.Carry+3 && frame<=KittenFilm.Carry+8)
                return frame==KittenFilm.Carry+8 ? .42f : 1;
            return 0;
        }

        internal static void PaintSample(Graphics g,RectangleF rect,CatSample sample,bool right,bool grounded = true)
        {
            if (rect.Width<=0 || rect.Height<=0) return;
            int frame=sample.Key;
            var picture=sample.From==sample.To ? Picture(frame) : Inbetween.PictureAt(sample);
            var state = g.Save();
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            float scale = Math.Min(rect.Width/Width,rect.Height/Height);
            g.TranslateTransform(rect.Left + rect.Width*.5f,rect.Bottom);
            g.ScaleTransform(right ? -scale : scale,scale);
            g.TranslateTransform(-Width*.5f,-Height);
            if (grounded)
            using (var shadow = new GraphicsPath())
            {
                float air=Lift(sample.From)+(Lift(sample.To)-Lift(sample.From))*sample.Weight/CatSample.One;
                shadow.AddEllipse(23+26*air,172,162-52*air,13);
                using (var penumbra = new PathGradientBrush(shadow))
                {
                    penumbra.CenterColor = Color.FromArgb((int)(88-46*air),28,15,44);
                    penumbra.SurroundColors = new[] {Color.FromArgb(0,28,15,44)};
                    g.FillPath(penumbra,shadow);
                }
            }
            g.DrawImage(picture,new Rectangle(0,0,Width,Height),0,0,picture.Width,picture.Height,GraphicsUnit.Pixel);
            g.Restore(state);
        }
    }
}
