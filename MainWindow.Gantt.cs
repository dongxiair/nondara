using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace nondara
{
    internal sealed partial class MainWindow
    {
        private GanttBoard gantt;
        private GanttScale ganttScale = GanttScale.Fit;
        private DateTime ganttDay = DateTime.Today, ganttChange;
        private int ganttStatus, ganttOffset;
        private ActionButton ganttTitle, ganttBack, ganttNext, ganttToday;
        private ViewSwitch ganttZoom;
        private static readonly string[] GanttStates = { "未完成", "全部任务", "进行中", "未开始", "已逾期", "已完成", "今日截止" };

        private void RenderGantt(int width)
        {
            paintedToday = DateTime.Today;
            ganttZoom = new ViewSwitch("甘特图时间范围", new[] { "日", "周", "月", "全览" }, (int)ganttScale, i =>
            {
                ganttScale = (GanttScale)i;
                LoadGantt();
            });
            Ui.Place(main, ganttZoom, width-176, 143, 208, 41);
            int categoryWidth = Math.Min(204, width-540);
            int searchWidth = width - categoryWidth - 277;
            AddSearchField(32, 86, searchWidth, query, value =>
            {
                query = value;
                LoadGantt();
            });

            ganttBack = DateArrow(Glyph.Back, "上一时段", () => MoveGantt(-1));
            ganttNext = DateArrow(Glyph.Next, "下一时段", () => MoveGantt(1));
            ganttTitle = new ActionButton("", ButtonStyle.Quiet, Glyph.Down) { AccessibleName = "甘特图跳转日期" };
            ganttTitle.Click += delegate
            {
                var date = PickDay(this, ganttDay, "跳转日期", false);
                if (date.HasValue) GoToGantt(date.Value);
            };
            ganttToday = Ui.Button("今天", () => GoToGantt(DateTime.Today));
            Ui.Place(main, ganttBack, 32, 145, 35, 36);
            Ui.Place(main, ganttTitle, 70, 143, 238, 40);
            Ui.Place(main, ganttNext, 311, 145, 35, 36);
            Ui.Place(main, ganttToday, 358, 145, 67, 36);

            var categories = store.Data.Categories.Concat(store.Data.Tasks.Where(t => !t.DeletedUtc.HasValue)
                .Select(t => t.Category)).Where(c => !String.IsNullOrWhiteSpace(c)).Distinct().OrderBy(c => c).ToList();
            string[] choices = new[] { "所有分类", "未分类" }.Concat(categories).Distinct().ToArray();
            if (!choices.Contains(categoryFilter)) categoryFilter = "所有分类";
            var category = Ui.Select(choices, Array.IndexOf(choices, categoryFilter));
            category.AccessibleName = "甘特图分类";
            category.SelectedIndexChanged += delegate
            {
                categoryFilter = category.Text;
                LoadGantt();
            };
            Ui.RoundField(main, category, width - 101 - categoryWidth, 86, categoryWidth, 40);
            var status = Ui.Select(GanttStates, ganttStatus);
            status.AccessibleName = "甘特图状态";
            status.SelectedIndexChanged += delegate { ganttStatus = status.SelectedIndex; LoadGantt(); };
            Ui.RoundField(main, status, searchWidth+44, 86, 120, 40);
            var priority = Ui.Select(PriorityOptions, Array.IndexOf(PriorityOptions, priorityFilter));
            priority.AccessibleName = "甘特图优先级";
            priority.SelectedIndexChanged += delegate { priorityFilter = priority.Text; LoadGantt(); };
            Ui.RoundField(main, priority, width-89, 86, 121, 40);

            gantt = new GanttBoard(PreviewGanttTask, day => GoToGantt(day, true));
            Ui.Place(main, gantt, 32, 199, width, Ui.Units(main.Height) - 235);
            LoadGantt(ganttOffset, entering);
        }

        private bool MatchesGantt(TaskItem item, DateTime now)
        {
            if (item.DeletedUtc.HasValue) return false;
            if (!MatchesTaskFilters(item)) return false;
            if (ganttStatus == 0 && item.CompletedUtc.HasValue) return false;
            if (ganttStatus == 6)
            {
                if (item.CompletedUtc.HasValue || item.DueUtc.ToLocalTime().Date != DateTime.Today) return false;
            }
            else if (ganttStatus >= 2 && Ui.State(item, now) != GanttStates[ganttStatus]) return false;
            return String.IsNullOrWhiteSpace(query) ||
                String.Join(" ", item.Title, item.Category, item.Tags, item.Notes)
                    .IndexOf(query.Trim(), StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        private void LoadGantt(int offset = 0, bool animate = true)
        {
            var now = DateTime.UtcNow;
            var tasks = store.Data.Tasks.Where(t => MatchesGantt(t, now))
                .OrderBy(t => t.StartUtc).ThenBy(t => t.DueUtc).ThenBy(t => t.Title).ToList();
            var range = new GanttRange(ganttDay, ganttScale, tasks);
            bool fit = ganttScale == GanttScale.Fit;
            if (fit && (ganttDay < range.First || ganttDay > range.Last))
                ganttDay = DateTime.Today >= range.First && DateTime.Today <= range.Last ? DateTime.Today : range.First;
            ganttTitle.Text = ganttScale == GanttScale.Month ? ganttDay.ToString("yyyy 年 M 月", Chinese) :
                range.Days == 1 ? range.First.ToString("yyyy 年 M 月 d 日", Chinese) :
                range.First.ToString("yyyy.MM.dd") + " – " + range.Last.ToString(range.First.Year == range.Last.Year ? "MM.dd" : "yyyy.MM.dd");
            ganttTitle.Font = Ui.Pixels(17, FontStyle.Bold, range.Days > 1 && ganttScale != GanttScale.Month ? Ui.NumberFace : null);
            ganttTitle.SetBounds(Ui.Px(fit ? 25 : 70), Ui.Px(143), Ui.Px(fit ? 239 : 238), Ui.Px(40));
            ganttToday.Left = Ui.Px(fit ? 276 : 358);
            ganttBack.Visible = ganttNext.Visible = !fit;
            ganttBack.Enabled = range.Shift(ganttDay, -1).HasValue;
            ganttNext.Enabled = range.Shift(ganttDay, 1).HasValue;
            ganttToday.SetPicked(!fit && range.First <= DateTime.Today && range.Last >= DateTime.Today, animate);

            ganttChange = DateTime.MaxValue;
            foreach (var item in store.Data.Tasks.Where(IsOpen))
            {
                if (item.StartUtc > now && item.StartUtc < ganttChange) ganttChange = item.StartUtc;
                if (item.DueUtc > now && item.DueUtc < ganttChange) ganttChange = item.DueUtc;
            }
            gantt.Display(range, tasks.Where(range.Includes).ToList(), offset, animate);
        }

        private void RefreshGanttTime(DateTime now)
        {
            if (gantt.Tracking) return;
            if (paintedToday != DateTime.Today || now >= ganttChange)
            {
                if (ganttDay == paintedToday) ganttDay = DateTime.Today;
                paintedToday = DateTime.Today;
                LoadGantt(gantt.Offset, false);
            }
            else gantt.UpdateTime(now);
        }

        private void MoveGantt(int direction)
        {
            var day = gantt.Range.Shift(ganttDay, direction);
            if (day.HasValue) GoToGantt(day.Value);
        }

        private void GoToGantt(DateTime day, bool detail = false)
        {
            ganttDay = day.Date;
            var scale = detail ? GanttScale.Day : ganttScale == GanttScale.Fit ? GanttScale.Week : ganttScale;
            if (scale != ganttScale) ganttZoom.Choose((int)scale);
            else LoadGantt();
        }

        private void PreviewGanttTask(string id)
        {
            var task = store.Data.Tasks.FirstOrDefault(t => t.Id == id && !t.DeletedUtc.HasValue);
            if (task == null) { LoadGantt(gantt.Offset, false); return; }
            using (var preview = new TaskViewer(task, store.Data)) preview.ShowDialog(this);
        }
    }
}
