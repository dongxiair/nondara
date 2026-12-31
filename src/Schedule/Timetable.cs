using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace nondara
{
    internal sealed partial class MainWindow
    {
        private sealed class LessonRow
        {
            internal int Number, Start, End, Top, Height;
        }

        private sealed class WeekCell
        {
            internal int Column, First, Last;
            internal List<Course> Items;
        }

        // Position classes on the configured bell schedule. Extra start times from
        // older spreadsheets get a time label and never acquire a false period.
        private void ShowTimetable(DateTime monday, List<Course> items)
        {
            int width = Ui.Units(weekBoard.Width);
            int height = Ui.Units(weekBoard.Height);
            int gutter = width >= 880 ? 53 : 46;
            int tile = width >= 830 ? 108 : 102;
            int header = 70;
            var body = Ui.Panel(Ui.Back);
            body.AutoScroll = true;
            Ui.MatchScrollBar(body);
            Ui.Place(weekBoard, body, 0, header, width, height - header);
            var term = store.Data.Term;
            var rows = new List<LessonRow>();
            if (monday >= term.Monday() && monday <= term.End())
                rows.AddRange(term.Periods.Select((period,i) => new LessonRow {
                    Number = i+1, Start = period.Start, End = period.End }));
            foreach (var item in items)
                if (!rows.Any(r => r.Number > 0 ? item.StartMinute >= r.Start && item.StartMinute < r.End : r.Start == item.StartMinute))
                    rows.Add(new LessonRow { Start = item.StartMinute, End = item.EndMinute });
            rows.Sort((a,b) => a.Start.CompareTo(b.Start));
            foreach (var row in rows) row.Height = Math.Max(56,Math.Min(77,(height-header-1)/rows.Count));
            var cells = new List<WeekCell>();
            var conflicts = new HashSet<string>();
            foreach (var group in items.GroupBy(c => c.Weekday))
            {
                Course latest = null;
                foreach (var item in group.OrderBy(c => c.StartMinute))
                {
                    if (latest != null && item.StartMinute < latest.EndMinute)
                    {
                        conflicts.Add(latest.Id);
                        conflicts.Add(item.Id);
                    }
                    if (latest == null || item.EndMinute > latest.EndMinute) latest = item;
                }
            }
            foreach (var day in items.GroupBy(c => c.Weekday))
            {
                int next = rows.Count;
                foreach (var cluster in day.GroupBy(c => rows.FindLastIndex(r => r.Start <= c.StartMinute)).OrderByDescending(c => c.Key))
                {
                    int first = cluster.Key;
                    int until = cluster.Max(c => c.EndMinute);
                    int last = Math.Min(next-1, rows.FindLastIndex(r => r.Start < until));
                    var packed = cluster.OrderBy(c => c.StartMinute).ToList();
                    cells.Add(new WeekCell { Column = day.Key-1, First = first, Last = last, Items = packed });
                    int span = last-first+1;
                    int one = tile + (packed.Any(c => conflicts.Contains(c.Id)) ? 23 : 0) + 4;
                    int minimum = (one*packed.Count+span-1)/span;
                    for (int k=first; k<=last; k++) rows[k].Height = Math.Max(rows[k].Height, minimum);
                    next = first;
                }
            }
            int needed = 0;
            foreach (var row in rows) { row.Top = needed; needed += row.Height; }
            if (items.Count > 0 && needed > height-header) width -= Ui.ScrollWidth+2;
            int columnWidth = width - gutter;
            for (int col = 0; col < 7; col++)
            {
                if ((DateTime.MaxValue.Date - monday).Days < col) continue;
                var date = monday.AddDays(col);
                int left = gutter + col * columnWidth / 7;
                int right = gutter + (col + 1) * columnWidth / 7;
                var day = new TimetableDay(date, selectedDay.Date == date);
                day.Click += delegate
                {
                    selectedDay = date;
                    if (calendarFilter == 1) calendarFilter = 0;
                    Navigate("calendar");
                };
                Ui.Place(weekBoard, day, left + 2, 0, right - left - 4, 62);
            }
            if (items.Count == 0)
            {
                ShowEmptyCourses(body, width);
                return;
            }
            body.Paint += (sender,e) =>
            {
                var g = e.Graphics;
                var state = g.Save();
                g.TranslateTransform(0,body.AutoScrollPosition.Y);
                Ui.BeginDraw(g,body.ClientSize);
                int offset = Ui.Units(-body.AutoScrollPosition.Y);
                using (var edge = new Pen(Ui.Blend(Ui.Back, Ui.Border, .68f)))
                foreach (var row in rows)
                {
                    if (row.Top+row.Height < offset) continue;
                    if (row.Top > offset + height) break;
                    g.DrawLine(edge, 0, row.Top, width, row.Top);
                    int y = row.Top + row.Height/2 - offset;
                    Ui.DrawText(g,row.Number == 0 ? "•" : row.Number.ToString("00"),Ui.Pixels(17,FontStyle.Bold,Ui.NumberFace),
                        Ui.Ink, new Rectangle(0,y-22,gutter-2,23),TextFormatFlags.HorizontalCenter);
                    Ui.DrawText(g,Course.TimeLabel(row.Start),Ui.Pixels(13,FontStyle.Regular,Ui.NumberFace),
                        Ui.Muted, new Rectangle(0,y+1,gutter-2,20),TextFormatFlags.HorizontalCenter);
                }
                g.Restore(state);
            };
            body.Scroll += delegate { body.Invalidate(); };
            foreach (var cell in cells)
            {
                int col = cell.Column;
                int left = gutter + col * columnWidth / 7;
                int right = gutter + (col+1) * columnWidth / 7;
                int top = rows[cell.First].Top;
                int total = rows[cell.Last].Top + rows[cell.Last].Height - top;
                for (int i=0; i<cell.Items.Count; i++)
                {
                    var course = cell.Items[i];
                    var block = new ClassButton(course,conflicts.Contains(course.Id),Math.Min(240,(cell.First+col)*16));
                    block.Click += delegate { EditCourse(course,monday.AddDays(course.Weekday-1)); };
                    int y = top + total*i/cell.Items.Count;
                    Ui.Place(body,block,left+2,y+3,right-left-4,Math.Min(168,total/cell.Items.Count-6));
                }
            }
            body.AutoScrollMinSize = Ui.DeviceSize(0,needed);
        }
    }

    internal sealed class TimetableDay : MotionButton
    {
        private readonly DateTime day;
        private readonly bool current;

        internal TimetableDay(DateTime day, bool current)
        {
            this.day = day;
            this.current = current;
            AccessibleName = "查看 " + Course.DateKey(day) + " 日历";
        }

        protected override void PaintFace(Graphics g, RectangleF r, Size s)
        {
            bool today = day == DateTime.Today;
            if (today || current || Hover.Value > 0)
                Ui.Fill(g, r, 12, Ui.Blend(Ui.Back, Ui.Highlight, today ? .95 : current ? .5 : .4f * Hover.Value));
            Ui.DrawText(g, day.ToString("ddd", System.Globalization.CultureInfo.GetCultureInfo("zh-CN")),
                Ui.Pixels(15), today ? Ui.Accent : Ui.Muted, new Rectangle(0, 3, s.Width, 22), TextFormatFlags.HorizontalCenter);
            Ui.DrawText(g, day.Day.ToString(), Ui.Pixels(25, FontStyle.Bold, Ui.NumberFace),
                today ? Ui.Accent : Ui.Ink, new Rectangle(0, 24, s.Width, 34), TextFormatFlags.HorizontalCenter);
        }
    }

    internal sealed class ClassButton : MotionButton
    {
        private readonly Course course;
        private readonly bool overlap;
        private readonly Motion enter;
        private readonly ToolTip hint = new ToolTip { InitialDelay = 300, ReshowDelay = 150 };
        internal ClassButton(Course course, bool overlap, int delay)
        {
            this.course = course;
            this.overlap = overlap;
            Text = course.Name;
            AccessibleName = course.Name + " " + course.Hours() + (overlap ? " 时间重叠" : "");
            hint.SetToolTip(this, course.Name + "  " + course.Hours() + Environment.NewLine + AgendaButton.Details(course)
                + (overlap ? Environment.NewLine + "与其他课程时间重叠" : ""));
            enter = new Motion(this, 1);
            HandleCreated += delegate { enter.Animate(0, 1, 235, delay); };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) hint.Dispose();
            base.Dispose(disposing);
        }

        protected override void PaintFace(Graphics g, RectangleF bounds, Size area)
        {
            var tones = new[] { Ui.Accent, Ui.Sky, Ui.Orange, Ui.IsLight ? Ui.Hex("#A34382") : Ui.Hex("#F1A2D4") };
            int hash = 0;
            foreach (char c in course.Name) hash = (hash * 31 + c) & 0x7fff;
            var ink = tones[hash % tones.Length];
            var fill = Ui.Blend(Ui.Surface, ink, (Ui.IsLight ? .105f : .14f) + Hover.Value * .10);
            float pos = 8 * (1 - enter.Value) - Hover.Value;
            bounds.Y += pos;
            Ui.Fill(g, bounds, 11, fill);
            if (Hover.Value > .01) Ui.Outline(g, bounds, 11, Ui.Blend(fill, ink, Hover.Value * .65));
            int y = (int)Math.Round(pos);
            int x = area.Width >= 112 ? 10 : 5;
            int width = area.Width - x * 2;
            int head = area.Width < 96 ? 14 : 16;
            int available = area.Height - (overlap ? 23 : 0);
            int step = Math.Max(22, (available - 28) / 3);
            Ui.DrawText(g, Course.TimeLabel(course.StartMinute) + "–" + Course.TimeLabel(course.EndMinute),
                Ui.Pixels(head, FontStyle.Bold, Ui.NumberFace), ink, new Rectangle(0, y + 6, area.Width, 22),
                TextFormatFlags.HorizontalCenter);
            int titleSize = area.Width < 96 ? 15 : area.Width < 125 ? 16 : 17;
            Ui.DrawText(g, course.Name, Ui.Pixels(titleSize, FontStyle.Bold), Ui.Ink,
                new Rectangle(x, y + 6 + step, width, 23));
            var detailFont = Ui.Pixels(area.Width >= 112 && available >= 108 ? 15 : 14);
            Ui.DrawText(g, course.Place(), detailFont, Ui.Muted, new Rectangle(x, y + 6 + 2 * step, width, 21));
            Ui.DrawText(g, course.Teacher, detailFont, ink, new Rectangle(x, y + available - 25, width, 20));
            if (overlap)
            {
                Ui.Icon(g, Glyph.Alert, x, y + available, 16, Ui.Red);
                Ui.DrawText(g, "时间重叠", Ui.Pixels(13), Ui.Red, new Rectangle(x + 18, y + available - 3, area.Width - x - 19, 21));
            }
        }
    }
}
