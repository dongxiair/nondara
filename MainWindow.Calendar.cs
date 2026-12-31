using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace nondara
{
    internal sealed partial class MainWindow
    {
        private MonthBoard monthBoard;
        private Panel agenda, weekBoard;
        private ActionButton monthTitle, weekTitle;
        private WeekChoice thisWeek;
        private Label dayTitle, courseCount, semester;
        private int calendarFilter;
        private bool showCourseList;
        private DateTime paintedToday;
        private ViewSwitch calendarChoice;
        private Control weekNavigation;

        private static ActionButton DateArrow(Glyph symbol, string label, Action click)
        {
            var arrow = new ActionButton("", ButtonStyle.Quiet, symbol) { AccessibleName = label };
            arrow.Click += delegate { click(); };
            return arrow;
        }

        private void RenderCalendar(int width)
        {
            Heading("日历", null, width);
            paintedToday = DateTime.Today;
            var create = Ui.Button("新建任务", CreateOnSelectedDay, true);
            create.Symbol = Glyph.Add;
            Ui.Place(main, create, width - 97, 25, 129, 41);
            var lesson = Ui.Button("添加课程", () => EditCourse(null, selectedDay));
            lesson.Symbol = Glyph.Book;
            Ui.Place(main, lesson, width - 224, 25, 117, 41);
            int detail = Math.Max(203, Math.Min(316, width / 4));
            int grid = width - detail - 21;
            int height = Ui.Units(main.Height) - 176;
            monthTitle = new ActionButton("", ButtonStyle.Quiet, Glyph.Down) { AccessibleName = "跳转到日期" };
            monthTitle.Font = Ui.Pixels(19, FontStyle.Bold);
            monthTitle.Click += delegate
            {
                var value = PickDay(this, selectedDay, "选择日期", false);
                if (value.HasValue) ShowDate(value.Value);
            };
            Ui.Place(main, monthTitle, 27, 86, 179, 40);
            Ui.Place(main, DateArrow(Glyph.Back, "上个月", () => ShiftMonth(-1)), 214, 87, 36, 37);
            Ui.Place(main, DateArrow(Glyph.Next, "下个月", () => ShiftMonth(1)), 253, 87, 36, 37);
            Ui.Place(main, Ui.Button("今天", () => ShowDate(DateTime.Today)), 303, 88, 68, 35);
            calendarChoice = new ViewSwitch("日历内容", new[] { "全部", "任务", "课程" }, calendarFilter, i =>
            {
                calendarFilter = i;
                ShowDate(selectedDay);
            });
            Ui.Place(main, calendarChoice, width - 213, 85, 245, 41);
            monthBoard = new MonthBoard(ShowDate);
            Ui.Place(main, monthBoard, 32, 143, grid, height);
            int detailLeft = 32 + grid + 21;
            dayTitle = Ui.Text("", 12, Ui.Ink, true);
            dayTitle.Font = Ui.Typeface(TextRole.Section);
            Ui.Place(main, dayTitle, detailLeft, 141, detail, 40);
            agenda = Ui.Panel(Ui.Back);
            agenda.Name = "DayAgenda";
            agenda.AutoScroll = true;
            Ui.MatchScrollBar(agenda);
            Ui.Place(main, agenda, detailLeft, 190, detail, height - 47);
            ShowDate(selectedDay);
        }

        private void ShiftMonth(int offset)
        {
            if ((offset < 0 && selectedDay.Year == 1 && selectedDay.Month == 1) ||
                (offset > 0 && selectedDay.Year == 9999 && selectedDay.Month == 12)) return;
            ShowDate(selectedDay.AddMonths(offset));
        }

        private void ShowDate(DateTime day)
        {
            selectedDay = day.Date;
            monthTitle.Text = selectedDay.ToString("yyyy 年 M 月", Chinese);
            monthBoard.Display(selectedDay, store.Data, calendarFilter, false);
            var items = monthBoard.Entries(selectedDay);
            dayTitle.Text = selectedDay.ToString("M 月 d 日   ddd", Chinese);
            agenda.SuspendLayout();
            agenda.AutoScrollPosition = Point.Empty;
            foreach (Control c in agenda.Controls.Cast<Control>().ToArray()) c.Dispose();
            int available = Ui.Units(agenda.Width) - (items.Count * Ui.Px(100) > agenda.Height ? Ui.ScrollWidth + 5 : 0);
            int y = 0;
            foreach (var item in items)
            {
                var entry = new AgendaButton(item, false, y / 100);
                entry.Click += delegate
                {
                    if (item.Task != null) OpenTask(item.Task.Id);
                    else EditCourse(item.Class, selectedDay);
                };
                Ui.Place(agenda, entry, 0, y, available, 92);
                y += 100;
            }
            if (items.Count == 0)
            {
                var empty = Ui.Text(calendarFilter == 1 ? "当天没有截止任务" : calendarFilter == 2 ? "当天没有课程" : "当天没有安排", 10, Ui.Muted);
                Ui.Place(agenda, empty, 0, 7, available, 34);
            }
            agenda.AutoScrollMinSize = Ui.DeviceSize(0, Math.Max(0, y - 8));
            agenda.ResumeLayout(true);
        }

        private void CreateOnSelectedDay()
        {
            DateTime due = selectedDay.AddHours(18);
            if (selectedDay == DateTime.Today && due < DateTime.Now) due = selectedDay.AddHours(23).AddMinutes(59).AddSeconds(59);
            DateTime start = due > DateTime.Now ? DateTime.Now : selectedDay.AddHours(9);
            EditTask(new TaskItem { StartUtc = start.ToUniversalTime(), DueUtc = due.ToUniversalTime() }, true);
        }

        private static DateTime? PickDay(Form owner, DateTime initial, string title, bool monday)
        {
            using (var dialog = new SimpleDialog(title, 386, 367))
            {
                var date = initial;
                var grid = new MonthGrid();
                grid.SetDate(date, true);
                grid.Picked += value => { date = monday ? Course.Monday(value) : value.Date; grid.SetDate(date, false); };
                Ui.Place(dialog, grid, 22, 50, 342, 252);
                if (monday)
                {
                    var current = new ActionButton("本周", ButtonStyle.Link);
                    current.Click += delegate { date = Course.Monday(DateTime.Today); grid.SetDate(date, true); };
                    Ui.Place(dialog, current, 22, 325, 69, 33);
                }
                return dialog.ShowDialog(owner) == DialogResult.OK ? (DateTime?)date : null;
            }
        }

        private void RenderCourses(int width)
        {
            Heading("课程表", null, width);
            paintedToday = DateTime.Today;
            semester = null;
            if (width >= 696)
            {
                semester = Ui.Text(store.Data.Term.Name, 10, Ui.Muted);
                semester.AutoEllipsis = true;
                Ui.Place(main, semester, 182, 29, width - 547, 35);
            }
            var settings = Ui.Button("课表设置", EditTerm);
            settings.Symbol = Glyph.Settings;
            Ui.Place(main, settings, width - 350, 25, 119, 41);
            var add = Ui.Button("添加课程", () => EditCourse(null, selectedDay));
            add.Symbol = Glyph.Add;
            Ui.Place(main, add, width - 221, 25, 117, 41);
            var import = Ui.Button("导入课表", () => ImportCourses(null), true);
            import.Symbol = Glyph.Folder;
            Ui.Place(main, import, width - 94, 25, 126, 41);
            weekNavigation = Ui.Panel(Ui.Back);
            Ui.Place(main, weekNavigation, 32, 85, width - 223, 42);
            courseCount = Ui.Text("", 11, Ui.Muted);
            courseCount.Name = "CourseCount";
            Ui.Place(main, courseCount, 31, 87, 239, 36);
            weekTitle = new ActionButton("", ButtonStyle.Quiet, Glyph.Down) { AccessibleName = "跳转到教学周" };
            weekTitle.Font = Ui.Pixels(18, FontStyle.Bold);
            weekTitle.Click += delegate
            {
                var value = PickDay(this, selectedDay, "选择教学周", false);
                if (value.HasValue) { selectedDay = value.Value; ShowWeek(); }
            };
            Ui.Place(weekNavigation, weekTitle, 0, 0, 256, 41);
            Ui.Place(weekNavigation, DateArrow(Glyph.Back, "上一周", () => ShiftWeek(-7)), 260, 2, 35, 36);
            Ui.Place(weekNavigation, DateArrow(Glyph.Next, "下一周", () => ShiftWeek(7)), 296, 2, 35, 36);
            thisWeek = new WeekChoice(0);
            thisWeek.Click += delegate { selectedDay = DateTime.Today; ShowWeek(); };
            Ui.Place(weekNavigation, thisWeek, 342, 3, 67, 35);
            var choice = new ViewSwitch("课程视图", new[] { "周课表", "课程清单" }, showCourseList ? 1 : 0, i =>
            {
                showCourseList = i == 1;
                ShowWeek();
            });
            Ui.Place(main, choice, width - 177, 85, 209, 41);
            weekBoard = Ui.Panel(Ui.Back);
            weekBoard.Name = "WeekBoard";
            EnableCourseDrop(weekBoard, ImportCourses, active => import.Text = active ? "松开预览" : "导入课表");
            Ui.Place(main, weekBoard, 32, 143, width, Ui.Units(main.Height) - 179);
            ShowWeek();
        }

        private void ShiftWeek(int days)
        {
            long ticks = selectedDay.Ticks + days * TimeSpan.TicksPerDay;
            if (ticks < 0 || ticks > DateTime.MaxValue.Ticks) return;
            selectedDay = selectedDay.AddDays(days);
            ShowWeek();
        }

        private void ShowWeek()
        {
            var start = Course.Monday(selectedDay);
            var end = start.AddDays(Math.Min(6, (DateTime.MaxValue.Date - start).Days));
            weekBoard.SuspendLayout();
            foreach (Control child in weekBoard.Controls.Cast<Control>().ToArray()) child.Dispose();
            thisWeek.Chosen = start == Course.Monday(DateTime.Today);
            weekNavigation.Visible = !showCourseList;
            courseCount.Visible = showCourseList;
            if (semester != null) semester.Visible = !showCourseList && start >= store.Data.Term.Monday() && start <= store.Data.Term.End();
            var all = store.Data.Courses;
            if (showCourseList)
            {
                courseCount.Text = all.Count + " 条课程安排";
                ShowCourseList(all);
            }
            else
            {
                var terms = all.Where(c => c.TermStart() <= end && c.Meeting(c.Weeks.Last()) >= start)
                    .Select(c => c.FirstMonday).Distinct().ToList();
                var label = start.ToString("yyyy.MM.dd") + " – " + end.ToString(start.Year == end.Year ? "MM.dd" : "yyyy.MM.dd");
                var term = store.Data.Term;
                if (start >= term.Monday() && start <= term.End())
                    label = start.ToString("MM.dd") + " – " + end.ToString("MM.dd") + "   第 " + (1 + (start - term.Monday()).Days / 7) + " 周";
                else if (terms.Count == 1)
                {
                    var course = all.First(c => c.FirstMonday == terms[0]);
                    label = start.ToString("MM.dd") + " – " + end.ToString("MM.dd") + "   第 " + course.WeekAt(start) + " 周";
                }
                weekTitle.Text = label;
                var active = all.Where(c => c.Dates(start, end).Any()).OrderBy(c => c.StartMinute).ThenBy(c => c.Name).ToList();
                ShowTimetable(start, active);
            }
            weekBoard.ResumeLayout(true);
        }

        private void ShowCourseList(List<Course> all)
        {
            int width = Ui.Units(weekBoard.Width);
            var scroll = Ui.Panel(Ui.Back);
            scroll.AutoScroll = true;
            Ui.MatchScrollBar(scroll);
            Ui.Place(weekBoard, scroll, 0, 0, width, Ui.Units(weekBoard.Height));
            int y = 0;
            if (all.Count * Ui.Px(81) > weekBoard.Height) width -= Ui.ScrollWidth + 5;
            foreach (var item in all.OrderByDescending(c => c.FirstMonday).ThenBy(c => c.Weekday).ThenBy(c => c.StartMinute))
            {
                var entry = new AgendaButton(new AgendaEntry { Class = item }, true, y / 81);
                entry.Click += delegate { EditCourse(item, selectedDay); };
                Ui.Place(scroll, entry, 0, y, width, 73);
                y += 81;
            }
            if (all.Count == 0) ShowEmptyCourses(scroll, width);
        }

        private void ShowEmptyCourses(Panel host, int width)
        {
            bool noCourses = store.Data.Courses.Count == 0;
            int y = Ui.Units(host.Height) / 2 - 63;
            var empty = Ui.Text(noCourses ? "还没有课程" : "本周没有课程", 13, Ui.Muted);
            empty.TextAlign = ContentAlignment.MiddleCenter;
            Ui.Place(host, empty, 0, y, width, 40);
            if (noCourses)
                Ui.Place(host, Ui.Button("保存课表模板", () => SaveCourseTemplate(this)), (width - 144) / 2, y + 57, 144, 39);
            else
            {
                var dates = store.Data.Courses.SelectMany(c => c.Dates(DateTime.MinValue, DateTime.MaxValue)).ToList();
                if (dates.Count == 0) return;
                var nearest = dates.OrderBy(d => Math.Abs((d - selectedDay).Days)).First();
                Ui.Place(host, Ui.Button("前往 " + nearest.ToString("yyyy.MM.dd"), () =>
                {
                    selectedDay = nearest;
                    ShowWeek();
                }), (width - 194) / 2, y + 57, 194, 39);
            }
        }
    }
}
