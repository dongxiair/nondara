using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace nondara
{
    // Render the application's actual artwork at build time. The installer
    // needs one frame, not a second copy of the pet animation library.
    internal static class SetupArtwork
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Ui.SetLight(true);
            using (var icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath))
            using (var clock = StartupIntro.ReadArtwork(icon))
            using (var image = new Bitmap(1680, 456))
            using (var g = Graphics.FromImage(image))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.ScaleTransform(3, 3);
                var frame = new Rectangle(0, 0, 560, 152);
                using (var sky = new LinearGradientBrush(frame, Ui.Hex("#FFF6E9"), Ui.Hex("#E4E8FF"), 16))
                {
                    sky.InterpolationColors = new ColorBlend {
                        Positions = new float[] { 0, .48f, 1 },
                        Colors = new[] { Ui.Hex("#FFF4E5"), Ui.Hex("#FFF9F5"), Ui.Hex("#E1E6FF") }
                    };
                    g.FillRectangle(sky, frame);
                }
                using (var line = new Pen(Color.FromArgb(137, Color.White), 1.25f))
                {
                    g.DrawBezier(line, 162,164, 320,155, 335,44, 584,35);
                    g.DrawBezier(line, 198,172, 344,143, 371,71, 606,55);
                }
                foreach (var star in new[] {new Point(322,97),new Point(373,48),new Point(506,27),new Point(528,93),new Point(276,55)})
                {
                    int r = star.X == 373 || star.X == 528 ? 6 : 3;
                    int x = star.X, y = star.Y;
                    g.FillPolygon(Brushes.White, new[] {
                        new Point(x,y-r-2), new Point(x+1,y-1), new Point(x+r,y), new Point(x+1,y+1),
                        new Point(x,y+r+2), new Point(x-1,y+1), new Point(x-r,y), new Point(x-1,y-1)
                    });
                }
                g.DrawImage(clock,new Rectangle(33,28,68,68));
                BrandLettering.Paint(g,169,62,70,1);
                Calico.PaintFrame(g,new RectangleF(361,7,173,140),KittenFilm.Wave+6,false);
                image.Save(args[0], ImageFormat.Png);
            }
        }
    }
}
