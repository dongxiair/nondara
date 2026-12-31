using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace nondara
{
    // Shared by the timeline and archive. There is no editing or save path.
    internal sealed class TaskViewer : Form
    {
        private readonly Panel content;
        private readonly int width;
        private int y = 8;

        internal TaskViewer(TaskItem task, AppData data)
        {
            Text = task.CompletedUtc.HasValue ? "归档详情" : "任务预览";
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ShowInTaskbar = MaximizeBox = MinimizeBox = false;
            BackColor = Ui.Back;
            ForeColor = Ui.Ink;
            Font = Ui.Typeface(TextRole.Body);
            ClientSize = Ui.DeviceSize(562, 556);
            HandleCreated += delegate { Ui.StyleTitleBar(this); };
            Load += delegate { if (Owner != null) Icon = Owner.Icon; };
            var bottom = Ui.Panel(Ui.Side);
            var close = Ui.Button("关闭", Close, true);
            Ui.Place(bottom, close, 438, 13, 100, 36);
            AcceptButton = CancelButton = close;
            Ui.Place(this, bottom, 0, 494, 562, 62);
            content = Ui.Panel(Ui.Back);
            content.AutoScroll = true;
            Ui.MatchScrollBar(content);
            Ui.Place(this, content, 0, 0, 562, 494);
            width = 562 - Ui.ScrollWidth - 51;
            var now = DateTime.UtcNow;
            var state = task.CompletedUtc.HasValue ? "已完成    " + Stamp(task.CompletedUtc.Value) : Ui.State(task, now);
            var status = Ui.Text(state, 10, !task.CompletedUtc.HasValue && task.DueUtc < now ? Ui.Red : Ui.Accent, true);
            Ui.Place(content, status, 25, y + 6, width, 28);
            y += 42;
            AddText(task.Title, Ui.Typeface(TextRole.Page), Ui.Ink, 0);
            if (!String.IsNullOrWhiteSpace(task.Notes))
                AddText(task.Notes, Ui.Typeface(TextRole.Input), Ui.Muted, 0);
            y += 7;
            var line = Ui.Panel(Ui.Border);
            Ui.Place(content, line, 25, y, width, 1);
            y += 16;
            AddValue("开始时间", Stamp(task.StartUtc));
            AddValue("截止时间", Stamp(task.DueUtc));
            AddValue("任务类型", task.Type == "repeat" ? Frequency(task.Repeat) : task.Type == "event" ? "定时事件" :
                task.Type == "goal" ? "长期目标" : "普通截止任务");
            AddValue("优先级", "P" + task.Priority);
            AddValue("分类", String.IsNullOrWhiteSpace(task.Category) ? "未分类" : task.Category);
            AddValue("标签", String.Join("  ·  ", AppData.TagNames(task.Tags)));
            var plan = data.PlanFor(task);
            AddValue("提醒方式", plan.Enabled ? ReminderPlan.MethodLabel(plan.Method) : "已关闭");
            if (plan.Enabled)
            {
                AddValue("提醒时点", plan.Schedule());
                if (plan.Overdue == "repeat") AddValue("逾期提醒", "每 " + plan.IntervalHours + " 小时");
                if (plan.Overdue == "daily") AddValue("逾期提醒", "每日 " + plan.DigestHour.ToString("00") + ":00");
            }
            content.AutoScrollMinSize = Ui.DeviceSize(0, y + 14);
        }

        private static string Stamp(DateTime date) { return date.ToLocalTime().ToString("yyyy-MM-dd  HH:mm:ss"); }
        private static string Frequency(string value)
        {
            switch (value)
            {
                case "daily": return "每日重复";
                case "weekly": return "每周重复";
                case "monthly": return "每月重复";
                case "yearly": return "每年重复";
                default: return "周期任务";
            }
        }

        private void AddValue(string name, string value)
        {
            if (String.IsNullOrWhiteSpace(value)) return;
            Ui.Place(content, Ui.Text(name, 9, Ui.Dim), 25, y, 96, 24);
            AddText(value, Ui.Typeface(TextRole.Body), Ui.Ink, 104);
        }

        private void AddText(string value, Font face, Color color, int x)
        {
            var label = Ui.Text(value, 9, color);
            label.Font = face;
            label.TextAlign = ContentAlignment.TopLeft;
            label.AutoEllipsis = false;
            int height = Ui.Units(TextRenderer.MeasureText(value, face, new Size(Ui.Px(width - x - 8), Int32.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height) + 5;
            Ui.Place(content, label, 25 + x, y, width - x, Math.Max(24, height));
            y += Math.Max(24, height) + 10;
        }
    }
}
