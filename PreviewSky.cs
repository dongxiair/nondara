using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace nondara
{
    // A tiny, cached wallpaper behind the translucent widget. Only the preview
    // gets this landscape. Real widgets continue to show the user's desktop.
    internal static class PreviewSky
    {
        internal static Bitmap Create(Size size, bool light)
        {
            var image = new Bitmap(size.Width, size.Height);
            using (var g = Graphics.FromImage(image))
            using (var outline = WidgetFace.Rounded(new Rectangle(Point.Empty, size), Ui.Px(16)))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.SetClip(outline);
                g.ScaleTransform(size.Width / 330f, size.Height / 414f);
                var frame = new Rectangle(0, 0, 330, 414);
                using (var gradient = new LinearGradientBrush(frame, Color.Black, Color.White, 90))
                {
                    gradient.InterpolationColors = new ColorBlend {
                        Positions = new[] { 0f, .40f, .62f, .72f, 1f },
                        Colors = light
                            ? new[] { Ui.Hex("#BDDDFD"), Ui.Hex("#C5EBFF"), Ui.Hex("#FFE2C7"), Ui.Hex("#FFEAD4"), Ui.Hex("#E2EAF6") }
                            : new[] { Ui.Hex("#142549"), Ui.Hex("#365697"), Ui.Hex("#9C80CC"), Ui.Hex("#FFAA87"), Ui.Hex("#395980") }
                    };
                    g.FillRectangle(gradient, frame);
                }
                var random = new Random(37);
                using (var bright = new SolidBrush(Color.FromArgb(225, Color.White)))
                using (var soft = new SolidBrush(Color.FromArgb(132, Color.White)))
                {
                    for (int i = 0; i < 98; i++)
                    {
                        int x = random.Next(330), y = random.Next(270);
                        float r = i % 7 == 0 ? 2.1f : 1.3f;
                        g.FillEllipse(i % 3 == 0 ? bright : soft, x, y, r, r);
                        if (i % 21 == 0)
                        {
                            g.FillEllipse(bright, x - 2, y, 6, 1.2f);
                            g.FillEllipse(bright, x, y - 2, 1.2f, 6);
                        }
                    }
                }
                Ridge(g, light ? "#BCD2F2" : "#4D5384", new[] { 243, 253, 237, 255, 266, 280, 261, 270, 253, 264, 253, 260 });
                Ridge(g, light ? "#A4C8E6" : "#303A64", new[] { 250, 265, 268, 286, 292, 275, 282, 267, 265, 247, 252, 234 });
                Ridge(g, light ? "#C0D6EF" : "#1C2C50", new[] { 256, 271, 275, 290, 292, 303, 293, 299, 278, 271, 264, 250 });
                Ridge(g, light ? "#DFEBF8" : "#0C1A32", new[] { 281, 289, 293, 296, 311, 309, 306, 300, 302, 288, 293, 282 });
            }
            return image;
        }

        private static void Ridge(Graphics g, string color, int[] heights)
        {
            var points = new Point[heights.Length + 2];
            for (int i = 0; i < heights.Length; i++) points[i] = new Point(i * 30, heights[i]);
            points[heights.Length] = new Point(330, 414);
            points[heights.Length + 1] = new Point(0, 414);
            using (var fill = new SolidBrush(Ui.Hex(color))) g.FillPolygon(fill, points);
        }
    }
}
