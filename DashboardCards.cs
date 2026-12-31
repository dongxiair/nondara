using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace nondara
{
    internal sealed class TaskRow : Control
    {
        private readonly TaskItem task;
        private readonly bool card;
        private readonly bool selectable;
        private readonly Func<DateTime, string> dateFormat;
        private readonly Motion entry, hover, highlight, mark, press;
        private bool selected, pressing, pressingCheck;
        private string lastReading;
        private DateTime now = DateTime.UtcNow;
        internal event Action Open, Preview;
        internal event Action<bool> Selection;
        internal string TaskId { get { return task.Id; } }

        internal TaskRow(TaskItem task, bool card, bool selectable, bool selected, bool highlighted,
            Func<DateTime, string> dateFormat, int delay)
        {
            this.task = task;
            this.card = card;
            this.selectable = selectable;
            this.selected = selected;
            this.dateFormat = dateFormat;
            mark = new Motion(this,selected ? 1 : 0);
            press = new Motion(this);
            entry = new Motion(this, 1);
            hover = new Motion(this);
            highlight = new Motion(this, highlighted ? 1 : 0);
            if (delay >= 0) HandleCreated += delegate { entry.Animate(0, 1, 245, delay); };
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Ui.Back;
            Cursor = Cursors.Hand;
            AccessibleName = task.Title;
            AccessibleRole = AccessibleRole.PushButton;
            TabStop = true;
        }

        internal void Highlight(bool active) { highlight.To(active ? 1 : 0, 210); }

        internal void RefreshReading(DateTime utc)
        {
            var read = Dial.Read(task, utc);
            string key = read.Display + "|" + read.Status + "|" + read.Urgency;
            now = utc;
            if (key == lastReading) return;
            lastReading = key;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { hover.To(1); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover.To(0); press.To(0); base.OnMouseLeave(e); }
        protected override void OnMouseHover(EventArgs e)
        {
            base.OnMouseHover(e);
            if (Preview != null) Preview();
        }
        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            if (Preview != null && ShowFocusCues) Preview();
            Invalidate();
        }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            pressing = true;
            pressingCheck = OverCheck(e.Location);
            press.To(1,75);
            Capture = true;
        }

        private bool OverCheck(Point p)
        {
            return selectable && (card ? Ui.DeviceRect(new Rectangle(0,0,43,40)) :
                new Rectangle(0,0,Ui.Px(46),Height)).Contains(p);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture) { pressing=false; press.To(0); }
            base.OnMouseCaptureChanged(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!pressing || e.Button!=MouseButtons.Left) return;
            pressing = Capture = false;
            press.To(0);
            if (!ClientRectangle.Contains(e.Location) || pressingCheck!=OverCheck(e.Location)) return;
            if (pressingCheck) Toggle();
            else if (Open != null) Open();
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Enter || keyData == Keys.Space || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space)
            {
                if (selectable) Toggle();
                else if (Preview != null) Preview();
                e.Handled = true;
            }
            if (e.KeyCode == Keys.Enter && Open != null) { Open(); e.Handled = true; }
            base.OnKeyDown(e);
        }

        private void Toggle()
        {
            selected = !selected;
            mark.Animate(mark.Value,selected ? 1 : 0,185,0,true);
            if (Selection != null) Selection(selected);
            Invalidate();
        }

        private static void DrawRemaining(Graphics g, DialReading read, Color color, Rectangle bounds, bool alignRight)
        {
            string[] parts = { (read.Status == "overdue" ? "+" : "") + read.Value, read.Unit, read.Minor, read.MinorUnit };
            var digit = Ui.Typeface(TextRole.Countdown);
            var unit = Ui.Typeface(TextRole.Unit);
            var widths = new int[4];
            int total = 0;
            for (int i = 0; i < parts.Length; i++)
            {
                int pixels = TextRenderer.MeasureText(g, parts[i], i % 2 == 0 ? digit : unit, Size.Empty,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
                widths[i] = (int)Math.Ceiling(pixels / Ui.Scale) + 1;
                total += widths[i];
            }
            if (total + 8 > bounds.Width)
            {
                Ui.DrawText(g, read.Display, Ui.Typeface(TextRole.Body), color, bounds,
                    alignRight ? TextFormatFlags.Right : TextFormatFlags.Left);
                return;
            }
            int left = alignRight ? bounds.Right - total - 8 : bounds.Left;
            for (int i = 0; i < parts.Length; i++)
            {
                bool numeric = i % 2 == 0;
                Ui.DrawText(g, parts[i], numeric ? digit : unit, color,
                    new Rectangle(left, bounds.Top + (numeric ? 0 : 2), widths[i], bounds.Height));
                left += widths[i] + (i == 1 ? 6 : 1);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var area = Ui.BeginDraw(g, ClientSize);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float show = entry.Value;
            int dy = (int)Math.Round((1 - show) * 8);
            int dx = (int)Math.Round(hover.Value * 3);
            var bounds = new RectangleF(1, 1 + dy, area.Width - 2, area.Height - 2);
            float focus = Focused && ShowFocusCues ? 1 : Math.Max(mark.Value,highlight.Value);
            Color resting = card ? Ui.Surface : Ui.Back;
            Color surface = Ui.Blend(resting, Ui.Field, hover.Value*.46f+press.Value*.42f);
            surface = Ui.Blend(Ui.Back, Ui.Blend(surface, Ui.Highlight, focus * .74), show);
            if (card || hover.Value > 0 || focus > 0) Ui.Fill(g, bounds, 12, surface);
            if (!card)
            {
                float rule = show * (1 - Math.Max(focus, hover.Value));
                if (rule > 0)
                    using (var pen = new Pen(Ui.Blend(Ui.Back, Ui.Border, .58 * rule)))
                        g.DrawLine(pen, 14, bounds.Bottom, bounds.Right - 15, bounds.Bottom);
                if (focus > 0)
                    Ui.Fill(g, new RectangleF(1, bounds.Top + (bounds.Height - 27*focus) / 2, 3, 27*focus),
                        1.5f, Ui.Blend(surface, Ui.Accent, focus));
            }
            if (Focused && ShowFocusCues) Ui.Outline(g, bounds, 12, Ui.Accent, 1.4f);
            else if (card) Ui.Outline(g, bounds, 12, Ui.Blend(Ui.Back, Ui.Blend(Ui.Border, Ui.FocusBorder,
                Math.Max(focus, hover.Value * .7)), show * .7));

            var read = Dial.Read(task, now);
            bool closed = task.CompletedUtc.HasValue || task.DeletedUtc.HasValue;
            Color tone = Ui.Blend(Ui.Back, closed ? Ui.Muted : Ui.Urgency(task, now), show);
            Color ink = Ui.Blend(Ui.Back, Ui.Ink, show);
            Color muted = Ui.Blend(Ui.Back, Ui.Muted, show);
            string category = String.IsNullOrWhiteSpace(task.Category) ? "未分类" : task.Category;
            string status = read.UntilStart ? "距开始" : Ui.State(task, now);
            string target = dateFormat(read.TargetUtc);
            string countdown = read.Display;
            if (read.Status == "done") countdown = dateFormat(task.CompletedUtc.Value);
            if (read.Status == "trash") countdown = dateFormat(task.DeletedUtc.Value);
            int mid = area.Height / 2 + dy;
            if (selectable)
            {
                var check = new Rectangle(16, card ? 14 + dy : mid - 9, 18, 18);
                Ui.TickBox(g,check,surface,Ui.Blend(muted,Ui.Accent,hover.Value),mark.Value);
            }
            else
            {
                var level = new Rectangle(17 + dx, mid - 17, 36, 34);
                Ui.Fill(g, level, 10, Ui.Blend(surface, tone, .12));
                Ui.DrawText(g, "P" + task.Priority, Ui.Pixels(14, FontStyle.Bold, "Segoe UI"), tone, level, TextFormatFlags.HorizontalCenter);
            }
            if (card)
            {
                Ui.DrawText(g, category + "  ·  P" + task.Priority, Ui.Typeface(TextRole.Auxiliary), muted, new Rectangle(45, 10 + dy, area.Width - 61, 25));
                Ui.DrawText(g, task.Title, Ui.Typeface(TextRole.Task), ink, new Rectangle(16 + dx, 43 + dy, area.Width - 35, 27));
                var valueBounds = new Rectangle(16, 74 + dy, area.Width - 32, 34);
                if (closed) Ui.DrawText(g, countdown, Ui.Typeface(TextRole.Input), tone, valueBounds);
                else DrawRemaining(g, read, tone, valueBounds, false);
                Ui.DrawText(g, read.UntilStart ? target + " 开始" : status + "  ·  " + target,
                    Ui.Typeface(TextRole.Auxiliary), read.UntilStart ? tone : muted, new Rectangle(16, 114 + dy, area.Width - 32, 22));
                if (read.HasProgress)
                {
                    Ui.Fill(g, new RectangleF(17, 141 + dy, area.Width - 34, 3), 1.5f, Ui.Blend(surface, tone, .15));
                    float length = (float)read.Progress * (area.Width - 34) * show;
                    if (length > 1) Ui.Fill(g, new RectangleF(17, 141 + dy, length, 3), 1.5f, tone);
                }
                return;
            }
            int x = (selectable ? 51 : 68) + dx;
            int right = area.Width - 19 - (HasChildren ? 87 : 0);
            int countdownWidth = closed ? 155 : area.Width > 450 ? 173 : 142;
            int nameWidth = right - countdownWidth - x - 9;
            string group = (selectable ? "P" + task.Priority + "   ·   " : "") + category;
            string meta = task.CompletedUtc.HasValue && !task.DeletedUtc.HasValue ? "P" + task.Priority + "   ·   截止 " + target :
                closed ? group + "   ·   " + target :
                target + (read.UntilStart ? " 开始" : " 截止") + "   ·   " + group;
            Ui.DrawText(g, task.Title, Ui.Typeface(TextRole.Task), ink, new Rectangle(x, mid - 25, nameWidth, 26));
            Ui.DrawText(g, meta, Ui.Pixels(15), muted, new Rectangle(x, mid + 3, nameWidth, 21));
            var readingBounds = new Rectangle(right - countdownWidth, mid - 25, countdownWidth, 27);
            if (closed) Ui.DrawText(g, countdown, Ui.Pixels(17, FontStyle.Regular, "Segoe UI Semibold"), tone, readingBounds, TextFormatFlags.Right);
            else DrawRemaining(g, read, tone, readingBounds, true);
            Ui.DrawText(g, status, Ui.Pixels(15), read.UntilStart || read.Status == "overdue" ? tone : muted,
                new Rectangle(right - countdownWidth, mid + 3, countdownWidth, 21), TextFormatFlags.Right);
        }
    }

    internal sealed class PreviewCard : MotionButton
    {
        private readonly DateTime exampleNow = DateTime.UtcNow;
        private readonly TaskItem example;
        private readonly Motion sweep;
        private AppData settings;
        private string readingKey;
        private Bitmap sky;
        private readonly Timer motionPreview = new Timer();
        private long previewStartedAt, previewStopsAt;
        private readonly System.Diagnostics.Stopwatch previewTime = new System.Diagnostics.Stopwatch();
        private bool entering;
        internal TaskItem Task { get; private set; }

        internal PreviewCard(bool entering)
        {
            this.entering = entering;
            sweep = new Motion(this, 1);
            motionPreview.Tick += delegate
            {
                if (!Visible || previewTime.ElapsedMilliseconds >= previewStopsAt || !Motion.Enabled) StopPreview();
                else Invalidate();
            };
            example = new TaskItem {
                Title = "任务倒计时", Category = "组件示例",
                StartUtc = exampleNow.AddDays(-2.5), DueUtc = exampleNow.AddDays(4.5),
                Notes = ""
            };
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            if (settings == null || settings.DialMotion == 0 || settings.ReduceMotion ||
                !(WidgetFace.IsOrbit(Task) || settings.DialText.HasGold) || !Motion.Enabled) return;
            motionPreview.Interval = settings.DialMotion == 1 ? 100 : 62;
            previewStartedAt = previewTime.ElapsedMilliseconds;
            previewStopsAt = previewStartedAt + (WidgetFace.IsOrbit(Task) ? 6500 : GoldSparkles.PreviewDuration);
            previewTime.Start();
            motionPreview.Start();
        }

        private void StopPreview()
        {
            motionPreview.Stop();
            previewTime.Stop();
            if (settings!=null && settings.DialText.HasGold) Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e) { StopPreview(); base.OnMouseLeave(e); }

        internal void Display(TaskItem task, AppData data)
        {
            if (settings == data && Task == task) return;
            if (entering || settings != null) sweep.Animate(0, 1, data.DialMotion == 0 ? 0 : entering ? 430 : 320);
            StopPreview();
            previewTime.Reset();
            entering = false;
            Task = task;
            readingKey = null;
            settings = data;
            Enabled = task != null;
            AccessibleName = task == null ? "桌面组件示例" : "打开任务 · " + task.Title;
            Invalidate();
        }

        internal void RefreshReading(DateTime now)
        {
            if (Task == null) return;
            string key = WidgetFace.ReadingKey(Dial.Read(Task, now, settings));
            if (key == readingKey) return;
            readingKey = key;
            Invalidate();
        }

        protected override void PaintFace(Graphics g, RectangleF bounds, Size area)
        {
            if (settings == null || Width < 2 || Height < 2) return;
            if (sky == null || sky.Size != Size)
            {
                if (sky != null) sky.Dispose();
                sky = PreviewSky.Create(Size, WidgetFace.ThemeIsLight(settings.Theme));
            }
            var state = g.Save();
            g.ResetTransform();
            g.DrawImageUnscaled(sky, 0, 0);
            g.Restore(state);
            TaskItem item = Task ?? example;
            DialReading reading = Dial.Read(item, Task == null ? exampleNow : DateTime.UtcNow, settings);
            long elapsed = previewTime.ElapsedMilliseconds;
            WidgetFace.Paint(g, new Rectangle(Point.Empty, area), item, reading, settings.Theme,
                area.Height < 242, settings, settings.WidgetOpacity, sweep.Value, true, Hover.Value, elapsed/1000d,
                highlightTime:previewTime.IsRunning ? (elapsed-previewStartedAt)/1000d : 0);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) motionPreview.Dispose();
            if (disposing && sky != null) { sky.Dispose(); sky = null; }
            base.Dispose(disposing);
        }
    }

    internal static class DemoData
    {
        internal static void Seed(Store store, bool desktop)
        {
            DateTime now = DateTime.UtcNow;
            var examples = new[] {
                Example("发布前检查", "产品 / 发布", "发布,检查", 0, now.AddHours(-1.8), now.AddHours(-.7), "检查打包文件和发行说明。"),
                Example("提交项目提案", "工作 / 项目", "提案,本周", 1, now.AddHours(-20), now.AddHours(4.8), "确认流程图、项目预算与交付节点。"),
                Example("准备周会材料", "工作 / 例会", "沟通", 2, now.AddHours(-10), now.AddHours(19.2), "整理当前阻碍和下周安排。"),
                Example("完成设计交接", "设计 / 协作", "设计,交接", 1, now.AddDays(-3), now.AddHours(46.4), "检查切图、组件规格和验收口径。"),
                Example("读完本月选书", "个人 / 学习", "阅读", 3, now.AddDays(-5), now.AddDays(6.4), "记录三条阅读笔记。"),
                Example("整理桌面工作区", "个人 / 整理", "归档", 3, now.AddDays(-3), now.AddDays(-1), "归档旧文件，并整理常用资料。")
            };
            examples[5].CompletedUtc = now.AddHours(-27);
            foreach (var task in examples) task.Desktop = desktop || task.Priority == 1;
            store.Change(data =>
            {
                foreach (var task in examples)
                    if (!data.Tasks.Any(t => t.Title == task.Title)) data.Tasks.Add(task);
            });
        }

        internal static void SeedCourses(Store store)
        {
            var monday = Course.Monday(DateTime.Today).AddDays(-28);
            var classes = new List<Course>();
            Action<string, int, int, int, string, string, string> add = (name, day, start, end, week, place, teacher) =>
                classes.Add(new Course {
                    Name = name, FirstMonday = Course.DateKey(monday), Weekday = day,
                    StartMinute = start, EndMinute = end, Weeks = CourseSheet.ParseWeeks(week),
                    Location = place, Teacher = teacher
                });
            add("高等数学", 1, 480, 580, "1-16", "明德楼 201", "林老师");
            add("英语写作", 1, 840, 935, "1-16单", "文科楼 306", "周老师");
            add("设计基础", 2, 600, 695, "1-16", "美术馆 102", "陈老师");
            add("数据结构", 3, 480, 580, "1-16", "信息楼 302", "许老师");
            add("摄影实践", 3, 855, 950, "3-13单", "艺术楼 101", "方老师");
            add("视觉设计史", 4, 840, 930, "1-14", "博学楼 205", "章老师");
            add("高等数学", 5, 600, 695, "1-16", "明德楼 201", "林老师");
            add("建筑速写", 6, 885, 980, "1-8", "图书馆南门", "方老师");
            add("电影赏析", 7, 1110, 1210, "3、5、7、9", "报告厅", "秦老师");
            store.Change(d =>
            {
                if (d.Courses.Count == 0)
                {
                    d.Term = AcademicTerm.Create(monday,16);
                    d.Term.Name = "示例学期";
                    foreach (var item in classes) { d.Term.MatchPeriods(item); d.Term.Assign(item); }
                }
                d.ImportCourses(classes);
            });
        }

        private static TaskItem Example(string title, string category, string tags, int priority, DateTime start, DateTime due, string notes)
        {
            return new TaskItem {
                Id = Guid.NewGuid().ToString("N"), Title = title, Category = category.Replace(" / ", "/"), Tags = tags,
                Priority = priority, StartUtc = start, DueUtc = due, CreatedUtc = start, Notes = notes, Type = "deadline",
                Unit = "auto", Repeat = "none", RepeatTrigger = "complete", Mute = true
            };
        }
    }
}
