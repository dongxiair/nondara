using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace nondara
{
    internal sealed class ViewSwitch : Control
    {
        private readonly string[] labels;
        private readonly Motion slide, press;
        private readonly Motion[] warmth, tint;
        private readonly Action<int> change;
        private int hover = -1;
        internal int Selected { get; private set; }

        internal ViewSwitch(string name, string[] labels, int selected, Action<int> change)
        {
            BackColor = Ui.Back;
            this.labels = labels;
            this.change = change;
            Selected = selected;
            AccessibleRole = AccessibleRole.PageTabList;
            AccessibleName = name;
            AccessibleDescription = String.Join("、", labels);
            Text = labels[Selected];
            DoubleBuffered = TabStop = true;
            Cursor = Cursors.Hand;
            slide = new Motion(this,selected);
            press = new Motion(this);
            warmth = new Motion[labels.Length];
            tint = new Motion[labels.Length];
            for (int i=0;i<labels.Length;i++)
            {
                warmth[i] = new Motion(this);
                tint[i] = new Motion(this,i==selected ? 1 : 0);
            }
            MouseDown += (s,e) => { if (e.Button == MouseButtons.Left) press.To(1,80); };
            MouseUp += delegate { press.To(0,150); };
            MouseCaptureChanged += delegate { if (!Capture) press.To(0,150); };
        }

        internal void Choose(int index)
        {
            if (index >= labels.Length || index < 0 || index == Selected) return;
            tint[Selected].To(0,180);
            Selected = index;
            tint[index].To(1,215);
            Text = labels[Selected];
            slide.To(index,255);
            change(index);
        }

        protected override bool IsInputKey(Keys key) { return key == Keys.Left || key == Keys.Right || base.IsInputKey(key); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right)
            {
                Choose(Selected + (e.KeyCode == Keys.Left ? -1 : 1));
                e.Handled = true;
            }
        }

        private int At(int x)
        {
            int n = (x-Ui.Px(4))*labels.Length/Math.Max(1,Width-Ui.Px(8));
            return Math.Max(0,Math.Min(labels.Length-1,n));
        }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location)) Choose(At(e.X));
        }
        private void HoverPart(int index)
        {
            if (hover == index) return;
            if (hover>=0) warmth[hover].To(0,170);
            hover = index;
            if (hover>=0) warmth[hover].To(1,130);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            HoverPart(ClientRectangle.Contains(e.Location) ? At(e.X) : -1);
        }
        protected override void OnMouseLeave(EventArgs e)
        {
            HoverPart(-1);
            press.To(0,150);
            base.OnMouseLeave(e);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnMouseWheel(MouseEventArgs e) { Ui.ScrollPage(this, e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Size s = Ui.BeginDraw(g, ClientSize);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Ui.Fill(g, new RectangleF(1, 1, s.Width - 2, s.Height - 2), 11, Ui.Field);
            float width = (s.Width - 8f) / labels.Length;
            for (int i=0;i<labels.Length;i++)
            {
                float strength = warmth[i].Value*(1-tint[i].Value);
                if (strength>0)
                    Ui.Fill(g,new RectangleF(4+i*width,4,width,s.Height-8),8,Ui.Blend(Ui.Field,Ui.Accent,.09*strength));
            }
            // The leading edge arrives a little ahead of the trailing edge.
            float gap = Selected-slide.Value;
            float length = Math.Min(10,Math.Abs(gap)*width*.36f);
            length = Math.Min(length,Math.Max(0,Math.Min(slide.Value,labels.Length-1-slide.Value)*width));
            float inset = press.Value;
            var thumb = new RectangleF(4+slide.Value*width-(gap<0 ? length : 0)+inset,4+inset,
                width+length-inset*2,s.Height-8-inset*2);
            Ui.Fill(g,thumb,8,Ui.IsLight ? Ui.Surface : Ui.Highlight);
            Ui.Outline(g,thumb,8,Ui.Blend(Ui.Border,Ui.Accent,.26+.25*press.Value));
            for (int i = 0; i < labels.Length; i++)
            {
                int x = (int)(4 + i * width);
                bool keyed = labels[i] == "任务" || labels[i] == "课程";
                bool chart = labels[i] == "甘特图";
                bool layout = chart || labels[i] == "列表" || labels[i] == "卡片";
                var ink = Ui.Blend(Ui.Blend(Ui.Muted,Ui.Ink,warmth[i].Value),Ui.Accent,tint[i].Value);
                if (keyed) MonthBoard.Mark(g, labels[i] == "任务", x + (int)(width / 2) - 18, s.Height / 2);
                if (layout) Ui.Icon(g, chart ? Glyph.Gantt : labels[i] == "列表" ? Glyph.Tasks : Glyph.Home,
                    x + width / 2 - (chart ? 35 : 27), s.Height / 2 - 8, 16, ink);
                Ui.DrawText(g, labels[i], Ui.Pixels(16, i == Selected ? FontStyle.Bold : FontStyle.Regular), ink,
                    new Rectangle(x + (layout ? 11 : keyed ? 8 : 0), 0, (int)width, s.Height), TextFormatFlags.HorizontalCenter);
            }
            if (Focused && ShowFocusCues)
                Ui.Outline(g, new RectangleF(1, 1, s.Width - 2, s.Height - 2), 11, Ui.FocusBorder);
        }
    }

    internal sealed class AgendaEntry
    {
        internal TaskItem Task;
        internal Course Class;
        internal DateTime At;
        internal string Title { get { return Task == null ? Class.Name : Task.Title; } }
        internal Color Tone { get { return Task == null ? Ui.Accent : Ui.Orange; } }

        internal static Dictionary<DateTime, List<AgendaEntry>> Between(AppData data, DateTime from, DateTime through, int filter)
        {
            var items = new List<AgendaEntry>();
            if (filter != 2)
            {
                foreach (var task in data.Tasks)
                {
                    if (task.DeletedUtc.HasValue || task.CompletedUtc.HasValue) continue;
                    DateTime local = task.DueUtc.ToLocalTime();
                    if (local.Date >= from && local.Date <= through)
                        items.Add(new AgendaEntry { Task = task, At = local });
                }
            }
            if (filter != 1)
            {
                foreach (var course in data.Courses)
                    foreach (var day in course.Dates(from, through))
                        items.Add(new AgendaEntry { Class = course, At = day.AddMinutes(course.StartMinute) });
            }
            return items.OrderBy(x => x.At).ThenBy(x => x.Title).GroupBy(x => x.At.Date).ToDictionary(g => g.Key, g => g.ToList());
        }
    }

    internal sealed class MonthBoard : Control
    {
        private const int Header = 38;
        private readonly Motion slide, select, hoverMotion;
        private readonly Action<DateTime> pick;
        private int hover = -1, rows;
        private DateTime first, active;
        private Dictionary<DateTime, List<AgendaEntry>> entries;
        internal int Filter { get; private set; }

        internal MonthBoard(Action<DateTime> pick)
        {
            BackColor = Ui.Back;
            DoubleBuffered = TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.Table;
            Name = "MonthBoard";
            this.pick = pick;
            slide = new Motion(this);
            select = new Motion(this);
            hoverMotion = new Motion(this);
        }

        internal void Display(DateTime day, AppData data, int filter, bool reload)
        {
            var month = day.Date.AddDays(1 - day.Day);
            var start = Course.Monday(month);
            if (entries == null || month.Month != active.Month || month.Year != active.Year || filter != Filter || reload)
            {
                rows = Math.Max(5, (DateTime.DaysInMonth(month.Year, month.Month) + (month - start).Days + 6) / 7);
                first = start;
                var max = Math.Min(rows * 7 - 1, (DateTime.MaxValue.Date - first).Days);
                entries = AgendaEntry.Between(data, first, first.AddDays(max), filter);
                Filter = filter;
                slide.Animate(day < active ? -10 : 10, 0, 200);
                hover = -1;
            }
            active = day.Date;
            AccessibleName = "日历 " + Course.DateKey(active);
            select.Animate(0, 1, 185);
            Invalidate();
        }

        internal List<AgendaEntry> Entries(DateTime day)
        {
            List<AgendaEntry> result;
            return entries.TryGetValue(day.Date, out result) ? result : new List<AgendaEntry>();
        }

        private int Hit(Point point)
        {
            int header = Ui.Px(Header);
            if (point.Y < header || !ClientRectangle.Contains(point)) return -1;
            return (point.Y - header) * rows / (Height - header) * 7 + point.X * 7 / Width;
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int index = Hit(e.Location);
            if (e.Button == MouseButtons.Left && index >= 0 && index <= (DateTime.MaxValue.Date - first).Days)
                pick(first.AddDays(index));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int index = Hit(e.Location);
            if (hover == index) return;
            hover = index;
            hoverMotion.Animate(0, 1, 130);
        }

        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override bool IsInputKey(Keys key)
        {
            return key == Keys.Home || key == Keys.PageUp || key == Keys.PageDown ||
                (key >= Keys.Left && key <= Keys.Down) || base.IsInputKey(key);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            DateTime next = active;
            try
            {
                switch (e.KeyCode)
                {
                    case Keys.Home: next = DateTime.Today; break;
                    case Keys.PageUp: next = active.AddMonths(-1); break;
                    case Keys.PageDown: next = active.AddMonths(1); break;
                    case Keys.Left: next = active.AddDays(-1); break;
                    case Keys.Right: next = active.AddDays(1); break;
                    case Keys.Up: next = active.AddDays(-7); break;
                    case Keys.Down: next = active.AddDays(7); break;
                    default: return;
                }
            }
            catch (ArgumentOutOfRangeException) { return; }
            e.Handled = true;
            pick(next);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (entries == null) return;
            var g = e.Graphics;
            Size size = Ui.BeginDraw(g, ClientSize);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Ui.Fill(g, new RectangleF(0, 0, size.Width, size.Height), 15, Ui.Surface);
            for (int i = 0; i < 7; i++)
            {
                int x = i * size.Width / 7;
                Ui.DrawText(g, Course.DayLabel(i + 1), Ui.Typeface(TextRole.Auxiliary), i >= 5 ? Ui.Accent : Ui.Muted,
                    new Rectangle(x, 1, (i + 1) * size.Width / 7 - x, Header - 1), TextFormatFlags.HorizontalCenter);
            }
            DateTime today = DateTime.Today;
            var line = Ui.Blend(Ui.Border, Ui.Surface, .45);
            using (var pen = new Pen(line))
            for (int row = 0; row < rows; row++)
            {
                int top = Header + row * (size.Height - Header) / rows;
                int height = Header + (row + 1) * (size.Height - Header) / rows - top;
                g.DrawLine(pen, 10, top, size.Width - 10, top);
                for (int col = 0; col < 7; col++)
                {
                    int i = row * 7 + col;
                    if (i > (DateTime.MaxValue.Date - first).Days) break;
                    DateTime day = first.AddDays(i);
                    int left = col * size.Width / 7 + (int)Math.Round(slide.Value);
                    int w = (col + 1) * size.Width / 7 - col * size.Width / 7;
                    bool chosen = day == active;
                    bool now = day == today;
                    if (chosen || hover == i)
                    {
                        var r = new RectangleF(left + 3, top + 3, w - 6, height - 6);
                        Ui.Fill(g, r, 10, Ui.Blend(Ui.Surface, Ui.Highlight, chosen ? .6f + .4f * select.Value : hoverMotion.Value * .46));
                        if (chosen) Ui.Outline(g, r, 10, Focused && ShowFocusCues ? Ui.Accent : Ui.FocusBorder);
                    }
                    int numCenter = left + w / 2;
                    if (now) Ui.FillAccent(g, new RectangleF(numCenter - 14, top + 6, 28, 28), 14);
                    Ui.DrawText(g, day.Day.ToString(), Ui.Pixels(18, now || chosen ? FontStyle.Bold : FontStyle.Regular, Ui.NumberFace),
                        now ? Ui.OnAccent : chosen ? Ui.Accent : day.Month == active.Month ? Ui.Ink : Ui.Dim,
                        new Rectangle(left, top + 6, w, 28), TextFormatFlags.HorizontalCenter);
                    List<AgendaEntry> daily;
                    if (entries.TryGetValue(day, out daily)) PaintEntries(g, daily, new Rectangle(left, top + 36, w, height - 40));
                }
            }
        }

        private static void PaintEntries(Graphics g, List<AgendaEntry> list, Rectangle rect)
        {
            int lines = Math.Min(3, rect.Height / 22);
            if (rect.Width >= 81 && lines >= list.Count)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var item = list[i];
                    int y = rect.Y + i * 22;
                    Mark(g, item.Task != null, rect.Left + 13, y + 11);
                    Ui.DrawText(g, item.Title, Ui.Pixels(14), item.Tone, new Rectangle(rect.X + 22, y, rect.Width - 30, 22));
                }
                return;
            }
            int tasks = list.Count(c => c.Task != null);
            int classes = list.Count - tasks;
            int center = rect.Left + rect.Width / 2, mid = rect.Top + Math.Min(13, rect.Height / 2);
            bool both = tasks > 0 && classes > 0;
            int x = center - (both ? 25 : 11);
            if (tasks > 0) DrawCount(g, true, x, mid, tasks);
            if (classes > 0) DrawCount(g, false, both ? center + 3 : x, mid, classes);
        }

        private static void DrawCount(Graphics g, bool task, int x, int y, int count)
        {
            Mark(g, task, x + 4, y);
            Ui.DrawText(g, count > 9 ? "9+" : count.ToString(), Ui.Pixels(14, FontStyle.Bold, Ui.NumberFace),
                task ? Ui.Orange : Ui.Accent, new Rectangle(x + 10, y - 10, 18, 20));
        }

        internal static void Mark(Graphics g, bool task, int x, int y)
        {
            if (task) Ui.Fill(g, new RectangleF(x - 4, y - 4, 8, 8), 4, Ui.Orange);
            else Ui.Fill(g, new RectangleF(x - 4, y - 5, 8, 10), 2, Ui.Accent);
        }
    }

    internal sealed class AgendaButton : MotionButton
    {
        private readonly AgendaEntry item;
        private readonly Motion enter;
        private readonly bool wide;

        internal AgendaButton(AgendaEntry item, bool wide, int order)
        {
            this.item = item;
            this.wide = wide;
            Text = item.Title;
            AccessibleName = item.Title + " " + (item.Task != null ? item.At.ToString("HH:mm:ss") : item.Class.Hours());
            enter = new Motion(this, 1);
            if (order < 8) HandleCreated += delegate { enter.Animate(0, 1, 195, 22 * order); };
        }

        protected override void PaintFace(Graphics g, RectangleF r, Size size)
        {
            bool task = item.Task != null;
            var tone = item.Tone;
            var lesson = item.Class;
            int inset = (int)Math.Round((1 - enter.Value) * 9 + Hover.Value * 3);
            var fill = Ui.Blend(Ui.Surface, Ui.Highlight, Hover.Value * .61);
            Ui.Fill(g, r, 11, fill);
            int left = 15 + inset;
            if (wide)
            {
                Ui.DrawText(g, Course.DayLabel(lesson.Weekday), Ui.Pixels(17, FontStyle.Bold), tone, new Rectangle(left, 9, 70, 24));
                Ui.DrawText(g, lesson.Hours(), Ui.Typeface(TextRole.Body), Ui.Muted, new Rectangle(left, 38, 142, 24));
                Ui.DrawText(g, item.Title, Ui.Typeface(TextRole.Task), Ui.Ink, new Rectangle(left + 149, 8, size.Width - 350, 26));
                Ui.DrawText(g, Details(lesson), Ui.Typeface(TextRole.Body), Ui.Muted, new Rectangle(left + 149, 38, size.Width - 350, 24));
                Ui.DrawText(g, lesson.WeekLabel() + " 周", Ui.Typeface(TextRole.Body), tone,
                    new Rectangle(size.Width - 185, 9, 161, 24), TextFormatFlags.Right);
                Ui.DrawText(g, lesson.FirstMonday + " 起", Ui.Typeface(TextRole.Auxiliary), Ui.Muted,
                    new Rectangle(size.Width - 185, 38, 161, 24), TextFormatFlags.Right);
                return;
            }
            Ui.Icon(g, task ? Glyph.Clock : Glyph.Book, left, 13, 17, tone);
            string time = task ? item.At.ToString("HH:mm") + " 截止" : lesson.Hours();
            Ui.DrawText(g, time, Ui.Pixels(15, FontStyle.Bold), tone, new Rectangle(left + 25, 7, size.Width - left - 36, 28));
            Ui.DrawText(g, item.Title, Ui.Typeface(TextRole.Task), Ui.Ink, new Rectangle(left, 34, size.Width - left - 12, 27));
            string meta = task ? "P" + item.Task.Priority + (String.IsNullOrEmpty(item.Task.Category) ? "" : "  ·  " + item.Task.Category) : Details(lesson);
            Ui.DrawText(g, meta, Ui.Typeface(TextRole.Auxiliary), Ui.Muted, new Rectangle(left, 62, size.Width - left - 12, 23));
        }

        internal static string Details(Course lesson)
        {
            return String.Join("  ·  ", new[] { lesson.Place(), lesson.Teacher }.Where(x => !String.IsNullOrEmpty(x)));
        }
    }
}
