using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace nondara
{
    // One inline picker is shared by both fields. Its children deal only in local time.
    internal sealed class DateTimePanel : Panel
    {
        internal const int RowHeight = 344;
        private readonly MonthGrid calendar;
        private readonly TimeWheels clock;
        private static readonly int[] Minutes = { 540, 720, 1080, 1439 };
        private readonly ActionButton[] days, presets;
        private readonly Button zeroSeconds, cancel, accept;
        private DateTime value;
        internal event Action<DateTime> Picked;
        internal event Action<bool> Finished;

        internal DateTimePanel()
        {
            BackColor = Ui.Surface;
            DoubleBuffered = true;
            ResizeRedraw = true;
            AccessibleName = "选择日期和时间";
            SuspendLayout();
            calendar = new MonthGrid();
            clock = new TimeWheels();
            Controls.Add(calendar);
            Controls.Add(clock);
            calendar.Picked += date => Choose(date + value.TimeOfDay);
            clock.Picked += time => Choose(value.Date + time);
            clock.GridChanged += delegate { PerformLayout(); };
            presets = new ActionButton[Minutes.Length];
            for (int i = 0; i < Minutes.Length; i++)
            {
                var time = TimeSpan.FromMinutes(Minutes[i]);
                presets[i] = Add(time.ToString(@"hh\:mm"), () => Choose(value.Date + time));
                presets[i].Font = Ui.Pixels(15, FontStyle.Bold, "Segoe UI");
                presets[i].ForeColor = Ui.Accent;
            }
            days = new[] {
                Add("现在", () => Choose(DateTime.Now), ButtonStyle.Link),
                Add("今天", () => Choose(DateTime.Today + value.TimeOfDay)),
                Add("明天", () => Choose(DateTime.Today.AddDays(1) + value.TimeOfDay)),
                Add("后天", () => Choose(DateTime.Today.AddDays(2) + value.TimeOfDay))
            };
            zeroSeconds = Add("秒归零", () => Choose(value.AddSeconds(-value.Second)), ButtonStyle.Link);
            zeroSeconds.Font = Ui.Pixels(15);
            cancel = Add("撤销选择", () => Finished(false), ButtonStyle.Quiet);
            accept = Add("确定", () => Finished(true), ButtonStyle.Primary, Glyph.Check);
            accept.AccessibleName = "确定时间选择";
            ResumeLayout(true);
        }

        private ActionButton Add(string text, Action action, ButtonStyle style = ButtonStyle.Normal, Glyph icon = Glyph.None)
        {
            var button = new ActionButton(text, style, icon) { AccessibleName = text };
            button.Click += delegate { action(); };
            Controls.Add(button);
            return button;
        }

        internal void SetValue(DateTime local, bool reset = false)
        {
            value = DateEntry.WholeSecond(local);
            calendar.SetDate(value.Date, reset);
            clock.SetTime(value.TimeOfDay, reset);
            for (int i=0;i<presets.Length;i++)
                presets[i].SetPicked(value.TimeOfDay==TimeSpan.FromMinutes(Minutes[i]),!reset);
            int delta = (value.Date-DateTime.Today).Days;
            for (int i=1;i<days.Length;i++) days[i].SetPicked(i==delta+1,!reset);
        }

        private void Choose(DateTime local)
        {
            SetValue(local);
            if (Picked != null) Picked(value);
        }

        // Leave enough room for all four time shortcuts even at minimum width.
        private int Split
        {
            get
            {
                int width = Ui.Units(Width);
                return Math.Min((int)(width * .54), Math.Max(230, width - 264));
            }
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (accept == null) return;
            int width = Ui.Units(Width);
            int x = Split + 14;
            int right = width - x - 14;
            calendar.Bounds = Ui.DeviceRect(new Rectangle(12, 10, Math.Max(1, Split - 24), 252));
            clock.Bounds = Ui.DeviceRect(new Rectangle(x, 10, Math.Max(1, right), clock.InGrid ? 252 : 208));
            for (int i = 0; i < presets.Length; i++)
            {
                presets[i].Visible = !clock.InGrid;
                presets[i].Bounds = Ui.DeviceRect(new Rectangle(x + i * right / 4, 226, right / 4 - 2, 34));
            }
            int stride = Math.Max(1, Math.Min(68, (width - 291) / days.Length));
            for (int i = 0; i < days.Length; i++)
                days[i].Bounds = Ui.DeviceRect(new Rectangle(12 + i * stride, 285, stride - 4, 36));
            zeroSeconds.Bounds = Ui.DeviceRect(new Rectangle(12 + days.Length * stride, 285, 70, 36));
            cancel.Bounds = Ui.DeviceRect(new Rectangle(width - 204, 284, 92, 38));
            accept.Bounds = Ui.DeviceRect(new Rectangle(width - 104, 284, 90, 38));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Size area = Ui.BeginDraw(g, ClientSize);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Ui.Back);
            var rect = new RectangleF(1, 1, area.Width - 2, area.Height - 2);
            Ui.Fill(g, rect, 14, Ui.Surface);
            Ui.Outline(g, rect, 14, Ui.Blend(Ui.Border, Ui.FocusBorder, .55));
            using (var pen = new Pen(Ui.Border))
            {
                g.DrawLine(pen, Split, 16, Split, 257);
                g.DrawLine(pen, 15, 272, area.Width - 15, 272);
            }
        }
    }

    internal sealed class MonthGrid : Control
    {
        private const int Prev = -2, Title = -3, Next = -4;
        private DateTime date, month;
        private int hover = -1;
        private bool months;
        private readonly Motion slide, pop, turn, warmth;
        internal event Action<DateTime> Picked;

        internal MonthGrid()
        {
            BackColor = Ui.Surface;
            DoubleBuffered = ResizeRedraw = TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.Table;
            AccessibleDescription = "方向键选择日期，翻页键切换月份，Home 回到今天。";
            slide = new Motion(this);
            pop = new Motion(this);
            turn = new Motion(this);
            warmth = new Motion(this);
        }

        internal void SetDate(DateTime selected, bool reset)
        {
            if (!reset && date == selected) return;
            date = selected;
            month = date.AddDays(1 - date.Day);
            AccessibleName = "日期 " + date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            months = false;
            turn.To(0,reset ? 0 : 165);
            hover = -1;
            pop.Animate(1, 0, 185);
            slide.Animate(0, 0, 0);
            Invalidate();
        }

        private int Offset { get { return ((int)month.DayOfWeek + 6) % 7; } }

        private DateTime? Day(int index)
        {
            long ticks = month.Ticks + (index - Offset) * TimeSpan.TicksPerDay;
            if (ticks < 0 || ticks > DateTime.MaxValue.Ticks) return null;
            return new DateTime(ticks);
        }

        private void Navigate(int step)
        {
            int delta = step * (months ? 12 : 1);
            int index = (month.Year - 1) * 12 + month.Month - 1 + delta;
            if (index < 0 || index >= 9999 * 12) return;
            month = month.AddMonths(delta);
            slide.Animate(step * 11, 0, 160);
            Invalidate();
        }

        private int Hit(Point point)
        {
            int x = Ui.Units(point.X), y = Ui.Units(point.Y), width = Math.Max(1, Ui.Units(Width));
            if (x < 0 || x >= width || y < 0 || y >= 252) return -1;
            if (y < 36) return x < 38 ? Prev : x >= width - 38 ? Next : Title;
            if (months) return (y - 36) / 54 * 3 + x * 3 / width;
            return y < 66 ? -1 : (y - 66) / 31 * 7 + x * 7 / width;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            int hit = Hit(e.Location);
            if (hit == Prev || hit == Next) { Navigate(hit == Prev ? -1 : 1); return; }
            if (hit == Title || (months && hit >= 0))
            {
                if (hit >= 0) month = new DateTime(month.Year, hit + 1, 1);
                months = !months;
                turn.To(months ? 1 : 0,190);
                hover = -1;
                slide.Animate(6, 0, 140);
                Invalidate();
            }
            else if (hit >= 0)
            {
                var day = Day(hit);
                if (day.HasValue) Picked(day.Value);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int hit = Hit(e.Location);
            if (hit != hover) { hover = hit; warmth.Animate(0,1,130); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override bool IsInputKey(Keys key)
        {
            return (key >= Keys.Left && key <= Keys.Down) || key == Keys.Home ||
                key == Keys.PageUp || key == Keys.PageDown || base.IsInputKey(key);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            switch (e.KeyCode)
            {
                case Keys.PageUp: Navigate(-1); break;
                case Keys.PageDown: Navigate(1); break;
                case Keys.Home: Picked(DateTime.Today); break;
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down:
                    int delta = e.KeyCode == Keys.Left ? -1 : e.KeyCode == Keys.Right ? 1 :
                        e.KeyCode == Keys.Up ? -7 : 7;
                    long ticks = date.Ticks + delta * TimeSpan.TicksPerDay;
                    if (ticks >= 0 && ticks <= DateTime.MaxValue.Ticks) Picked(new DateTime(ticks));
                    break;
                default: return;
            }
            e.Handled = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Size size = Ui.BeginDraw(g, ClientSize);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = size.Width;
            var center = TextFormatFlags.HorizontalCenter;
            var over = Ui.Blend(BackColor,Ui.Highlight,warmth.Value);
            if (hover == Title) Ui.Fill(g, new Rectangle(w / 2 - 76, 1, 152, 34), 10, over);
            if (hover == Prev || hover == Next)
                Ui.Fill(g, new Rectangle(hover == Prev ? 0 : w - 36, 1, 36, 34), 10, over);
            Ui.Icon(g, Glyph.Back, 8, 8, 20, hover == Prev ? Ui.Accent : Ui.Muted);
            Ui.Icon(g, Glyph.Next, w - 28, 8, 20, hover == Next ? Ui.Accent : Ui.Muted);
            string heading = months ? month.Year + " 年" : month.Year + " 年 " + month.Month + " 月";
            Ui.DrawText(g, heading, Ui.Pixels(17, FontStyle.Bold), Ui.Ink, new Rectangle(34, 0, w - 85, 36), center);
            Ui.Chevron(g,w/2+58-21*turn.Value,18,14,turn.Value,Ui.Accent);
            if (!months)
            {
                for (int i = 0; i < 7; i++)
                    Ui.DrawText(g, "一二三四五六日"[i].ToString(), Ui.Pixels(14),
                        i >= 5 ? Ui.Accent : Ui.Dim, new Rectangle(i * w / 7, 36, w / 7, 30), center);
            }
            var today = DateTime.Today;
            int columns = months ? 3 : 7, height = months ? 54 : 31;
            for (int i = 0; i < (months ? 12 : 42); i++)
            {
                DateTime? day = months ? new DateTime(month.Year, i + 1, 1) : Day(i);
                if (!day.HasValue) continue;
                var d = day.Value;
                int x = (i % columns) * w / columns + (int)Math.Round(slide.Value);
                int y = (months ? 36 : 66) + i / columns * height;
                var cell = new Rectangle(x, y, w / columns, height);
                bool current = months || d.Month == month.Month;
                bool selected = months ? d.Year == date.Year && d.Month == date.Month : d == date;
                Color ink = !current ? Ui.Blend(Ui.Dim, Ui.Surface, .25) : !months && i % 7 >= 5 ? Ui.Accent : Ui.Ink;
                var marker = Rectangle.Inflate(cell, months ? -5 : -Math.Max(1, (cell.Width - 35) / 2), months ? -6 : -1);
                if (selected)
                {
                    marker.Inflate(-(int)(3 * pop.Value), -(int)(3 * pop.Value));
                    Ui.FillAccent(g, marker, 9);
                    ink = Ui.OnAccent;
                }
                else if (i == hover) Ui.Fill(g,marker,9,over);
                else if (!months && d == today)
                {
                    Ui.Fill(g, new Rectangle(x + cell.Width / 2 - 2, y + 26, 4, 4), 2, Ui.Orange);
                    ink = Ui.Orange;
                }
                Ui.DrawText(g, months ? d.Month + " 月" : d.Day.ToString(),
                    Ui.Pixels(16, selected ? FontStyle.Bold : FontStyle.Regular, months ? Ui.ChineseFace : "Segoe UI"),
                    ink, cell, center);
            }
            if (Focused && ShowFocusCues)
                Ui.Outline(g, new Rectangle(1, 1, w - 2, size.Height - 2), 11, Ui.FocusBorder);
        }
    }
}
