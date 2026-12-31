using System;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace nondara
{
    internal static class LedgerPaint
    {
        [STAThread]
        public static int Main()
        {
            int zoom = Ui.Zoom;
            try
            {
                foreach (int scale in new[] { 100, 125, 180, 250 })
                {
                    Ui.Zoom = scale;
                    foreach (var value in new[] { "−¥123,451,553.51", "¥123,457,953.51", "−¥92,233,720,368,547,758.07" })
                    {
                        var font = LedgerArt.AmountFont(value, 26, 201);
                        if (LedgerArt.TextWidth(value, font) > 201) throw new Exception("Clipped monthly amount " + value);
                    }
                    foreach (long large in new[] { 12345678901L, 10000000L, 100000L, Int64.MaxValue })
                    {
                        var entries = new[] { large, 47800, 32760, 18540, 10450, 6900, 1 }
                            .Select((fen, i) => new LedgerEntry { Category = i.ToString(), Fen = fen }).ToArray();
                        using (var parent = LedgerChart.Create(entries, false, 242, 335))
                        {
                            var chart = parent.Controls.OfType<LedgerChart>().Single();
                            var draw = (Motion)typeof(LedgerChart).GetField("draw", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(chart);
                            var paint = typeof(LedgerChart).GetMethod("OnPaint", BindingFlags.Instance | BindingFlags.NonPublic);
                            using (var image = new Bitmap(chart.Width, chart.Height))
                            {
                                foreach (float progress in new[] { 1f, 0f, .00001f, .003f, .124f, .925f, .99999f })
                                using (var g = Graphics.FromImage(image))
                                using (var args = new PaintEventArgs(g, chart.ClientRectangle))
                                {
                                    draw.Animate(progress, progress, 0);
                                    paint.Invoke(chart, new object[] { args });
                                }
                            }
                        }
                    }
                }
                Console.WriteLine("PASS ledger chart tiny shares across 4 zoom levels and 7 animation phases");
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
            finally { Ui.Zoom = zoom; }
        }
    }
}
