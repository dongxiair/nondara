using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace nondara
{
    internal static class LedgerArt
    {
        internal static int TextWidth(string value, Font font)
        {
            return (int)Math.Ceiling(TextRenderer.MeasureText(value, font, Size.Empty,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width / Ui.Scale);
        }

        internal static Font AmountFont(string value, int size, int width)
        {
            // The hinted glyph widths do not scale linearly at small sizes.
            Font font;
            do
            {
                font = Ui.Pixels(size, FontStyle.Regular, "Segoe UI Semibold");
                int needed = TextWidth(value, font) + 3;
                if (needed <= width || size <= 10) return font;
                size = Math.Max(10, Math.Min(size - 1, size * width / needed));
            } while (true);
        }

        internal static void Amount(Graphics g, string value, int size, Color color, Rectangle bounds,
            TextFormatFlags alignment = TextFormatFlags.Right)
        {
            var font = AmountFont(value, size, bounds.Width);
            Ui.DrawText(g, value, font, color, bounds, alignment);
        }

        internal static void Mark(Graphics g, int x, int y, int size, bool? income, Color color, Color surface)
        {
            using (var fill = new SolidBrush(Ui.Blend(surface, color, Ui.IsLight ? .105 : .16)))
                g.FillEllipse(fill, x, y, size, size);
            int cx = x + size / 2, cy = y + size / 2;
            if (!income.HasValue) Ui.Icon(g, Glyph.Wallet, cx - 11, cy - 11, 22, color);
            else
            {
                int offset = income.Value ? -6 : 6;
                using (var line = new Pen(color, 2) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    g.DrawLine(line, cx + offset, cy - offset, cx - offset, cy + offset);
                    g.DrawLines(line, new[] { new Point(cx - offset, cy - offset / 2),
                        new Point(cx - offset, cy + offset), new Point(cx + offset / 2, cy + offset) });
                }
            }
        }
    }

    internal sealed class LedgerTotals : Control
    {
        private readonly string[] labels = { "月结余", "月收入", "月支出" };
        private readonly string[] values;

        internal LedgerTotals(LedgerMonth month)
        {
            values = new[] { LedgerEntry.Money(month.Balance), LedgerEntry.Money(month.Income), LedgerEntry.Money(month.Expense) };
            AccessibleName = String.Join("，", labels.Select((label, i) => label + values[i]));
            BackColor = Ui.Back;
            DoubleBuffered = ResizeRedraw = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var size = Ui.BeginDraw(g, ClientSize);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = size.Width / 3, cy = size.Height / 2;
            int gap = w < 258 ? 12 : 22;
            bool stacked = values.Any(v => LedgerArt.TextWidth(v, Ui.Pixels(22, FontStyle.Regular, "Segoe UI Semibold")) + 3 >
                w - 2 * gap - 54);
            for (int i = 0; i < 3; i++)
            {
                int x = w * i;
                if (i > 0)
                    using (var pen = new Pen(Ui.Border)) g.DrawLine(pen, x, cy - 22, x, cy + 22);
                var color = i == 0 ? Ui.Accent : i == 1 ? Ui.Sky : Ui.Orange;
                LedgerArt.Mark(g, x + gap, cy - (stacked ? 35 : 21), stacked ? 30 : 42, i == 0 ? (bool?)null : i == 1, color, Ui.Back);
                int offset = stacked ? 39 : 54;
                var bounds = new Rectangle(x + gap + offset, cy - 33, w - 2 * gap - offset, 24);
                Ui.DrawText(g, labels[i], Ui.Pixels(16), Ui.Muted, bounds);
                if (stacked) { bounds.X -= offset; bounds.Width += offset; }
                bounds.Y += stacked ? 29 : 22;
                bounds.Height = 43;
                LedgerArt.Amount(g, values[i], w < 268 ? 26 : 30, i == 0 ? Ui.Accent : Ui.Ink, bounds, TextFormatFlags.Left);
            }
        }
    }

    internal sealed class LedgerRow : MotionButton
    {
        internal readonly LedgerEntry Entry;
        private readonly string money;
        internal LedgerRow(LedgerEntry entry)
        {
            Entry = entry;
            money = entry.SignedAmount;
            AccessibleName = "编辑账目 " + entry.Day + " " + entry.Category + " " + money + " " + entry.Note;
        }

        protected override void PaintFace(Graphics g, RectangleF bounds, Size area)
        {
            var surface = Ui.Blend(Ui.Surface, Ui.Highlight, Hover.Value * .72 + Press.Value * .24);
            var color = Entry.Income ? Ui.Sky : Ui.Orange;
            Ui.Fill(g, bounds, 11, surface);
            LedgerArt.Mark(g, 14, area.Height / 2 - 17, 34, Entry.Income, color, surface);
            int priceWidth = Math.Min(area.Width / 2, Math.Max(125, money.Length * 12));
            int priceX = area.Width - priceWidth - 36;
            bool note = Entry.Note.Length > 0;
            Ui.DrawText(g, Entry.Category, Ui.Pixels(16, FontStyle.Bold), Ui.Ink,
                new Rectangle(61, note ? 5 : 0, priceX - 68, note ? 26 : area.Height));
            if (note) Ui.DrawText(g, Entry.Note, Ui.Pixels(14), Ui.Muted, new Rectangle(61, 30, priceX - 68, 23));
            LedgerArt.Amount(g, money, 19, color, new Rectangle(priceX, 0, priceWidth, area.Height));
            Ui.Icon(g, Glyph.Edit, area.Width - 26, area.Height / 2 - 8, 16, Ui.Blend(Ui.Border, Ui.Accent, Hover.Value));
        }
    }

    internal sealed class LedgerChart : Control
    {
        private sealed class Slice
        {
            internal string Name;
            internal decimal Amount;
            internal Color Color;
        }

        private readonly Slice[] slices;
        private readonly decimal total;
        private readonly string title, count, money;
        private readonly int moneyWidth;
        private readonly Motion draw;

        private LedgerChart(List<LedgerEntry> entries, bool income)
        {
            title = income ? "收入分布" : "支出分布";
            count = entries.Count + " 笔";
            total = entries.Sum(e => e.Amount);
            Color[] colors = { Ui.Accent, Ui.Sky, Ui.IsLight ? Ui.Hex("#ED9656") : Ui.Orange,
                Ui.IsLight ? Ui.Hex("#DC6992") : Ui.Red, Ui.IsLight ? Ui.Hex("#9984E7") : Ui.FocusBorder,
                Ui.IsLight ? Ui.Hex("#67ACDC") : Ui.Yellow };
            slices = entries.GroupBy(e => e.Category, StringComparer.OrdinalIgnoreCase)
                .Select(group => new Slice { Name = group.Key, Amount = group.Sum(e => e.Amount) })
                .OrderByDescending(group => group.Amount).ToArray();
            for (int i = 0; i < slices.Length; i++)
                slices[i].Color = Ui.Blend(colors[i % colors.Length], Ui.Ink, Math.Min(.62, .22 * (i / colors.Length)));
            money = LedgerEntry.Money(total);
            moneyWidth = LedgerArt.TextWidth(money, Ui.Pixels(13, FontStyle.Regular, "Segoe UI Semibold"));
            AccessibleName = title + " " + count + " " + money;
            BackColor = Ui.Surface;
            DoubleBuffered = ResizeRedraw = true;
            draw = new Motion(this, 1);
            HandleCreated += delegate { draw.Animate(0, 1, 360); };
        }

        internal static Control Create(IEnumerable<LedgerEntry> entries, bool income, int width, int height)
        {
            var panel = new SurfacePanel(Ui.Surface);
            var chart = new LedgerChart(entries.ToList(), income);
            int rowHeight = height < 400 ? 28 : height < 490 ? 32 : 36;
            int top = Math.Min(Math.Min(width - 8, 268), Math.Max(158, height - 30 - chart.slices.Length * rowHeight));
            Ui.Place(panel, chart, 12, 10, width - 24, top);
            var legend = Ui.Panel(Ui.Surface);
            legend.AutoScroll = true;
            Ui.MatchScrollBar(legend);
            int available = height - top - 28;
            Ui.Place(panel, legend, 15, top + 14, width - 30, available);
            int rowWidth = width - 30;
            var items = chart.slices.Select(s => new LegendItem(s, chart.total)).ToArray();
            if (items.Sum(item => item.RowHeight(rowWidth, rowHeight)) > available)
                rowWidth -= Ui.ScrollWidth + 2;
            int y = 0;
            var tip = new ToolTip();
            panel.Disposed += delegate { tip.Dispose(); };
            foreach (var item in items)
            {
                int h = item.RowHeight(rowWidth, rowHeight);
                Ui.Place(legend, item, 0, y, rowWidth, h);
                tip.SetToolTip(item, item.AccessibleName);
                y += h;
            }
            return panel;
        }

        private sealed class LegendItem : Control
        {
            private readonly Slice slice;
            private readonly string percent, money;
            private readonly int nameWidth, amountWidth;

            internal LegendItem(Slice slice, decimal total)
            {
                this.slice = slice;
                decimal part = slice.Amount * 100m / total;
                percent = part < 1 ? "<1%" : part > 99 && part < 100 ? ">99%" : Math.Round(part) + "%";
                money = LedgerEntry.Money(slice.Amount);
                nameWidth = LedgerArt.TextWidth(slice.Name, Ui.Pixels(15));
                amountWidth = LedgerArt.TextWidth(money, Ui.Pixels(15, FontStyle.Regular, "Segoe UI Semibold"));
                AccessibleName = slice.Name + " " + money + " " + percent;
                BackColor = Ui.Surface;
                DoubleBuffered = true;
            }

            internal int RowHeight(int width, int normal)
            {
                return nameWidth + amountWidth + 82 > width ? 50 : normal;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                var size = Ui.BeginDraw(g, ClientSize);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                bool stacked = size.Height >= 48;
                int line = stacked ? 24 : size.Height;
                using (var fill = new SolidBrush(slice.Color)) g.FillEllipse(fill, 4, line / 2 - 5, 10, 10);
                int name = stacked ? size.Width - 73 : Math.Max(nameWidth, Math.Min(size.Width / 3 - 12, size.Width - amountWidth - 80));
                Ui.DrawText(g, slice.Name, Ui.Pixels(15), Ui.Ink, new Rectangle(22, 0, name + 2, line));
                Ui.DrawText(g, percent, Ui.Pixels(14), Ui.Dim, new Rectangle(26 + name, 0, 43, line),
                    stacked ? TextFormatFlags.Right : TextFormatFlags.Left);
                if (stacked) LedgerArt.Amount(g, money, 15, Ui.Ink, new Rectangle(22, 22, size.Width - 26, 23), TextFormatFlags.Left);
                else LedgerArt.Amount(g, money, 15, Ui.Ink, new Rectangle(69 + name, 0, size.Width - 73 - name, line));
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var size = Ui.BeginDraw(g, ClientSize);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Ui.DrawText(g, title, Ui.Pixels(18, FontStyle.Bold), Ui.Ink, new Rectangle(7, 3, size.Width - 14, 32));
            int diameter = Math.Min(size.Width - 27, size.Height - (size.Height < 200 ? 56 : 68));
            bool separate = moneyWidth > diameter * .78f;
            if (separate) diameter -= 24;
            int cx = size.Width / 2, cy = (size.Height + (separate ? 14 : 38)) / 2;
            float stroke = diameter * .105f;
            var ring = new RectangleF(cx - diameter / 2f, cy - diameter / 2f, diameter, diameter);
            using (var pen = new Pen(Ui.Field, stroke)) g.DrawEllipse(pen, ring);
            // GDI+ can report OutOfMemory when a tiny arc's ends round to the
            // same point. Cull only subpixel strokes, never the underlying data.
            double degreesPerPixel = 360.0 / (Math.PI * diameter * Ui.Scale);
            double start = -90;
            foreach (var slice in slices)
            {
                double span = (double)(slice.Amount / total) * 360 * draw.Value;
                double gap = slices.Length == 1 ? 0 : Math.Min(2, span * .08);
                if (span - gap >= degreesPerPixel)
                {
                    using (var pen = new Pen(slice.Color, stroke))
                    {
                        if (360 - span < degreesPerPixel) g.DrawEllipse(pen, ring);
                        else g.DrawArc(pen, ring, (float)(start + gap / 2), (float)(span - gap));
                    }
                }
                start += span;
            }
            int inner = (int)(diameter * .78);
            Ui.DrawText(g, count, Ui.Pixels(15), Ui.Muted, new Rectangle(cx - inner / 2, cy - (separate ? 12 : 27), inner, 23),
                TextFormatFlags.HorizontalCenter);
            var price = separate ? new Rectangle(2, size.Height - 26, size.Width - 4, 26) : new Rectangle(cx - inner / 2, cy - 5, inner, 33);
            LedgerArt.Amount(g, money, separate ? 17 : 21, Ui.Ink, price, TextFormatFlags.HorizontalCenter);
        }
    }
}
