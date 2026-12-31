using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace nondara
{
    internal sealed class TaskEditor : Form
    {
        private sealed class FormGrid : TableLayoutPanel
        {
            internal FormGrid() { DoubleBuffered = true; }
        }

        private static readonly string[] Types = { "deadline", "event", "repeat", "goal" };
        private static readonly string[] Periods = { "daily", "weekly", "monthly", "yearly" };
        private readonly TaskItem task;
        private readonly Panel body;
        private readonly TableLayoutPanel fields;
        private readonly Label validation, duration;
        private readonly TextBox title, notes;
        private readonly Button tags;
        private string[] selectedTags;
        private ReminderPlan customPlan;
        private readonly ComboBox type, priority, category, style, period, repeatTrigger, rules;
        private readonly DateField start, due;
        private readonly DateTimePanel picker;
        private readonly int pickerRow;
        private DateField editing;
        private DateTime originalDate;
        private string originalText;
        private bool dateError;
        private readonly CheckBox desktop, balance, exception;
        internal TaskItem Result { get; private set; }
        internal string Command { get; private set; }

        internal TaskEditor(TaskItem source, AppData settings, bool isNew)
        {
            if (source.CompletedUtc.HasValue) throw new InvalidOperationException("归档任务只读。");
            task = source.Clone();
            Command = "save";
            Text = isNew ? "新建任务" : "任务详情";
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Ui.Back;
            ForeColor = Ui.Ink;
            HandleCreated += delegate { Ui.StyleTitleBar(this); };
            Font = Ui.Font(9);
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = Ui.DeviceSize(724, 762);
            MinimumSize = Ui.DeviceSize(602, 400);
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;

            var layout = new TableLayoutPanel {
                ColumnCount = 1, RowCount = 3, Dock = DockStyle.Fill, Margin = Padding.Empty
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, Ui.Px(68)));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, Ui.Px(68)));
            Controls.Add(layout);
            layout.SuspendLayout();

            var top = new TableLayoutPanel {
                Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = Ui.Spacing(24, 10, 24, 9),
                BackColor = Ui.Side, ColumnCount = 2, RowCount = 1
            };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.Px(203)));
            top.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var heading = Ui.Text(Text, 17, Ui.Ink, true);
            heading.Font = Ui.Typeface(TextRole.Page);
            heading.Dock = DockStyle.Fill;
            heading.Margin = Padding.Empty;
            top.Controls.Add(heading, 0, 0);
            var span = new SurfacePanel(Ui.Surface, 11) { Symbol = Glyph.Clock, Dock = DockStyle.Fill, Margin = Ui.Spacing(0, 4, 0, 4) };
            duration = Ui.Text("", 8.5f, Ui.Muted, true);
            Ui.Place(span, duration, 38, 6, 158, 28);
            top.Controls.Add(span, 1, 0);
            layout.Controls.Add(top, 0, 0);

            var bottom = new TableLayoutPanel {
                Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = Ui.Spacing(20, 2, 20, 12),
                BackColor = Ui.Side, ColumnCount = 2, RowCount = 2
            };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.Px(232)));
            bottom.RowStyles.Add(new RowStyle(SizeType.Absolute, Ui.Px(12)));
            bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            validation = Ui.Text("", 9, Ui.Red);
            validation.Name = "TaskEditorValidation";
            validation.Dock = DockStyle.Fill;
            validation.Margin = Padding.Empty;
            validation.TextChanged += delegate
            {
                int extra = String.IsNullOrEmpty(validation.Text) ? 0 : 18;
                layout.RowStyles[2].Height = Ui.Px(68 + extra);
                bottom.RowStyles[0].Height = Ui.Px(12 + extra);
            };
            bottom.Controls.Add(validation, 0, 0);
            bottom.SetColumnSpan(validation, 2);

            var confirmations = ButtonGroup(FlowDirection.RightToLeft);
            bottom.Controls.Add(confirmations, 1, 1);
            bool deleted = task.DeletedUtc.HasValue;
            var save = AddButton(confirmations, deleted ? "恢复任务" : isNew ? "确认创建" : "保存修改",
                deleted ? (Action)(() => Finish("restore")) : Save, 126, true);
            save.Name = "TaskEditorConfirm";
            var cancel = AddButton(confirmations, "取消", null, 86);
            cancel.Name = "TaskEditorCancel";
            cancel.DialogResult = DialogResult.Cancel;
            AcceptButton = save;
            CancelButton = cancel;

            if (!isNew && !deleted)
            {
                var actions = ButtonGroup(FlowDirection.LeftToRight);
                bottom.Controls.Add(actions, 0, 1);
                AddButton(actions, "复制", () => Finish("copy"), 62);
                AddButton(actions, "移至回收站", () => Finish("delete"), 100);
                AddButton(actions, "标记完成", () => Finish("complete"), 94);
            }
            layout.Controls.Add(bottom, 0, 2);

            body = Ui.Panel(Ui.Back);
            body.Name = "TaskEditorBody";
            body.Dock = DockStyle.Fill;
            body.Margin = Padding.Empty;
            body.AutoScroll = true;
            Ui.MatchScrollBar(body);
            layout.Controls.Add(body, 0, 1);
            fields = new FormGrid {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top,
                Margin = Padding.Empty, Padding = Ui.Spacing(24, 14, 24, 18), ColumnCount = 2, RowCount = 0
            };
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            body.Controls.Add(fields);
            fields.SuspendLayout();

            title = Ui.Input(task.Title);
            AddRow(74, Field("任务名称 *", title));
            notes = Multiline(task.Notes);
            AddRow(98, Field("任务简介", notes, 58));
            start = new DateField("实际开始时间", task.StartUtc);
            due = new DateField("截止时间", task.DueUtc);
            Pair("实际开始时间", start, "截止时间 *", due);
            picker = new DateTimePanel { Visible = false };
            pickerRow = fields.RowCount;
            AddRow(0, picker);
            picker.Margin = Ui.Spacing(0, 0, 0, 10);
            picker.Picked += value => { if (editing != null) editing.Value = value; };
            picker.Finished += FinishDate;
            BindDate(start);
            BindDate(due);
            UpdateDuration();
            type = Ui.Select(new[] { "普通截止任务", "定时事件", "周期任务", "长期目标" }, Index(Types, task.Type));
            AddRow(74, Field("任务类型", type));
            period = Ui.Select(new[] { "每天", "每周", "每月", "每年" }, Index(Periods, task.Repeat));
            repeatTrigger = Ui.Select(new[] { "完成后生成下一期", "截止后生成下一期" }, task.RepeatTrigger == "deadline" ? 1 : 0);
            int repeatRow = fields.RowCount;
            Pair("周期频率", period, "触发模式", repeatTrigger);
            var row = fields.RowStyles[repeatRow];
            bool repeating = type.SelectedIndex == 2;
            row.Height = repeating ? Ui.Px(74) : 0;
            period.Parent.Visible = repeatTrigger.Parent.Visible = repeating;
            Motion expand = null;
            expand = new Motion(fields, repeating ? 1 : 0, delegate
            {
                int height = (int)Math.Round(expand.Value * Ui.Px(74));
                if (row.Height != height) row.Height = height;
            });
            type.SelectedIndexChanged += delegate
            {
                bool show = type.SelectedIndex == 2;
                period.Parent.Visible = repeatTrigger.Parent.Visible = show;
                expand.To(show ? 1 : 0, 160);
            };
            priority = Ui.Select(new[] { "P0  最高", "P1  高", "P2  普通", "P3  较低", "P4  低", "P5  最低" }, task.Priority);
            category = Ui.Catalog(settings.Categories, task.Category, "未分类");
            Pair("优先级", priority, "任务分类", category);
            selectedTags = AppData.TagNames(task.Tags);
            var choices = settings.Tags.Union(selectedTags, StringComparer.OrdinalIgnoreCase).ToList();
            tags = new ActionButton("", ButtonStyle.Normal, Glyph.Add) { TextAlign = ContentAlignment.MiddleLeft };
            tags.Enabled = choices.Count > 0;
            tags.Click += delegate { ChooseTags(choices); };
            RefreshTagLabel();
            AddRow(76, Field("任务标签", tags, 38));

            Head("桌面组件", Glyph.Desktop);
            desktop = Check("在桌面显示", task.Desktop);
            balance = Check("进度条显示剩余比例", task.RemainingProgress);
            style = Ui.Select(new[] { "星轨表盘", "刻度表盘", "简洁表盘" }, task.DialStyle == "simple" ? 2 : task.DialStyle == "ticks" ? 1 : 0);
            var options = new FlowLayoutPanel {
                FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = Ui.Spacing(0, 2, 0, 0)
            };
            options.Controls.Add(desktop);
            options.Controls.Add(balance);
            AddRow(76, Field("表盘样式", style), options);

            Head("提醒", Glyph.Bell);
            customPlan = task.Reminders == null ? null : settings.PlanFor(task).Clone();
            if (customPlan != null) customPlan.Enabled = true;
            rules = Ui.Select(new[] { "使用 P" + task.Priority + " 预设", "单独设置", "关闭提醒" },
                task.Mute ? 2 : task.Reminders == null ? 0 : 1);
            var edit = Ui.Button("调整此任务的提醒", null);
            var editFrame = Ui.Panel(Ui.Back);
            editFrame.Padding = Ui.Spacing(0, 24, 0, 0);
            edit.Dock = DockStyle.Top;
            edit.Height = Ui.Px(37);
            editFrame.Controls.Add(edit);
            AddRow(69, Field("提醒规则", rules), editFrame);
            exception = Check("免打扰期间仍提醒", task.DndException);
            AddRow(40, exception);
            Func<ReminderPlan> selectedPlan = () => rules.SelectedIndex == 1 && customPlan != null
                ? customPlan : settings.Preset(priority.SelectedIndex);
            Action refreshPlan = delegate
            {
                var plan = selectedPlan();
                bool enabled = rules.SelectedIndex != 2 && plan.Enabled;
                exception.Enabled = enabled;
            };
            priority.SelectedIndexChanged += delegate
            {
                rules.Items[0] = "使用 P" + priority.SelectedIndex + " 预设";
                refreshPlan();
            };
            Action adjust = delegate
            {
                var edited = ReminderEditor.Edit(this, "任务提醒", selectedPlan(), false);
                if (edited == null) return;
                customPlan = edited;
                rules.SelectedIndex = 1;
                refreshPlan();
            };
            edit.Click += delegate { adjust(); };
            rules.SelectedIndexChanged += delegate
            {
                if (rules.SelectedIndex == 1 && customPlan == null)
                {
                    customPlan = settings.Preset(priority.SelectedIndex).Clone();
                    customPlan.Enabled = true;
                }
                refreshPlan();
            };
            refreshPlan();
            fields.ResumeLayout(true);
            layout.ResumeLayout(true);
            Shown += delegate { title.Focus(); };
        }

        protected override void OnLoad(EventArgs e)
        {
            if (Owner != null) Icon = Owner.Icon;
            Rectangle area = Screen.FromControl(Owner ?? this).WorkingArea;
            int horizontalFrame = Width - ClientSize.Width;
            int verticalFrame = Height - ClientSize.Height;
            MinimumSize = new Size(Math.Min(MinimumSize.Width, area.Width), Math.Min(MinimumSize.Height, area.Height));
            ClientSize = new Size(Math.Min(ClientSize.Width, area.Width - horizontalFrame),
                Math.Min(ClientSize.Height, area.Height - verticalFrame));
            base.OnLoad(e);
        }

        private void UpdateDuration()
        {
            DateTime first, last;
            bool startValid = start.TryGetValue(out first), dueValid = due.TryGetValue(out last);
            if (!startValid || !dueValid)
            {
                bool typing = !startValid && start.Typing || !dueValid && due.Typing;
                duration.Text = typing ? "正在输入时间…" : "请检查日期时间";
                duration.ForeColor = typing ? Ui.Muted : Ui.Red;
                return;
            }
            var span = last - first;
            if (span < TimeSpan.Zero)
            {
                duration.Text = "请检查起止时间";
                duration.ForeColor = Ui.Red;
                return;
            }
            var parts = new List<string>();
            if (span.Days > 0) parts.Add(span.Days + " 天");
            if (span.Hours > 0) parts.Add(span.Hours + " 小时");
            if (span.Minutes > 0) parts.Add(span.Minutes + " 分钟");
            if (parts.Count == 0) parts.Add(span.Seconds + " 秒");
            duration.Text = span.TotalSeconds < 1 ? "即时任务" : "时长  " + String.Join(" ", parts.Take(2));
            duration.ForeColor = Ui.Accent;
        }

        private void Head(string heading, Glyph icon)
        {
            var header = Ui.Panel(Ui.Back);
            header.Paint += delegate(object sender, PaintEventArgs e)
            {
                var area = Ui.BeginDraw(e.Graphics, header.ClientSize);
                Ui.Icon(e.Graphics, icon, 1, 9, 18, Ui.Accent);
                using (var pen = new Pen(Ui.Border))
                    e.Graphics.DrawLine(pen, heading.Length * 18 + 55, 18, area.Width, 18);
            };
            Ui.Place(header, Ui.Text(heading, 10, Ui.Ink, true), 25, 4, heading.Length * 18 + 24, 27);
            AddRow(41, header);
        }

        private static Control Field(string label, Control control, int height = 35)
        {
            var panel = Ui.Panel(Ui.Back);
            var caption = Ui.Text(label, 8.5f, Ui.Muted);
            caption.Dock = DockStyle.Top;
            caption.Height = Ui.Px(26);
            control.AccessibleName = label;
            control.Dock = DockStyle.Top;
            control.Height = Ui.Px(height);
            var text = control as TextBox;
            if (text != null)
            {
                text.BorderStyle = BorderStyle.None;
                var frame = new SurfacePanel(Ui.Field, 8) {
                    Padding = Ui.Spacing(11, 6, 11, 6), Dock = DockStyle.Top, Height = Ui.Px(height)
                };
                if (text.Multiline) text.Dock = DockStyle.Fill;
                frame.Controls.Add(text);
                frame.TrackFocus(text);
                panel.Controls.Add(frame);
            }
            else panel.Controls.Add(control);
            panel.Controls.Add(caption);
            return panel;
        }

        private void AddRow(int height, Control left, Control right = null)
        {
            int row = fields.RowCount++;
            fields.RowStyles.Add(new RowStyle(SizeType.Absolute, Ui.Px(height)));
            left.Dock = DockStyle.Fill;
            left.Margin = right == null ? Padding.Empty : Ui.Spacing(0, 0, 10, 0);
            fields.Controls.Add(left, 0, row);
            if (right == null)
            {
                fields.SetColumnSpan(left, 2);
                return;
            }
            right.Dock = DockStyle.Fill;
            right.Margin = Ui.Spacing(10, 0, 0, 0);
            fields.Controls.Add(right, 1, row);
        }

        private void Pair(string left, Control first, string right, Control second)
        {
            AddRow(74, Field(left, first), Field(right, second));
        }

        private static FlowLayoutPanel ButtonGroup(FlowDirection direction)
        {
            return new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, FlowDirection = direction, WrapContents = false };
        }

        private static Button AddButton(FlowLayoutPanel group, string text, Action action, int width, bool primary = false)
        {
            var button = Ui.Button(text, action, primary);
            button.AccessibleName = text;
            button.Size = Ui.DeviceSize(width, 40);
            button.Margin = group.FlowDirection == FlowDirection.RightToLeft ? Ui.Spacing(8, 0, 0, 0) : Ui.Spacing(0, 0, 8, 0);
            group.Controls.Add(button);
            return button;
        }

        private static int Index(string[] values, string value) { return Math.Max(Array.IndexOf(values, value), 0); }

        private static CheckBox Check(string label, bool value)
        {
            return new SwitchBox(label, value) { AutoSize = true, Margin = Ui.Spacing(3, 3, 3, 3) };
        }

        private static TextBox Multiline(string value)
        {
            var box = Ui.Input(value);
            box.Multiline = true;
            box.ScrollBars = ScrollBars.None;
            box.AcceptsReturn = true;
            return box;
        }

        private void BindDate(DateField field)
        {
            field.OpenRequested += delegate { ToggleDate(field); };
            field.InvalidEntry += UpdateDuration;
            field.Input.Enter += delegate
            {
                if (editing != null && editing != field) ToggleDate(field);
            };
            field.Changed += delegate
            {
                if (dateError) { validation.Text = ""; dateError = false; }
                UpdateDuration();
                DateTime value;
                if (editing == field && field.TryGetValue(out value)) picker.SetValue(value);
            };
        }

        private void ToggleDate(DateField field)
        {
            if (editing == field) { FinishDate(true); return; }
            if (editing != null) editing.Expanded = false;
            editing = field;
            field.Commit();
            originalDate = field.Value;
            originalText = field.Input.Text;
            field.Expanded = true;
            picker.SetValue(field.Value, true);
            fields.SuspendLayout();
            fields.RowStyles[pickerRow].Height = Ui.Px(DateTimePanel.RowHeight);
            picker.Visible = true;
            fields.ResumeLayout(true);
            body.ScrollControlIntoView(picker);
        }

        private void FinishDate(bool accept)
        {
            var field = editing;
            if (field == null) return;
            if (accept && !ReadDate(field)) return;
            editing = null;
            field.Expanded = false;
            if (!accept)
            {
                field.Value = originalDate;
                field.Input.Text = originalText;
                field.Commit();
            }
            field.Input.Focus();
            field.Input.SelectAll();
            fields.SuspendLayout();
            picker.Visible = false;
            fields.RowStyles[pickerRow].Height = 0;
            fields.ResumeLayout(true);
            body.ScrollControlIntoView(field);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.F4 || keyData == (Keys.Alt | Keys.Down))
            {
                var field = start.ContainsFocus ? start : due.ContainsFocus ? due : picker.ContainsFocus ? editing : null;
                if (field != null) { ToggleDate(field); return true; }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (keyData == Keys.Escape && editing != null) { FinishDate(false); return true; }
            if (keyData == Keys.Enter)
            {
                var field = start.Input.Focused ? start : due.Input.Focused ? due : null;
                if (editing != null && (field != null || picker.ContainsFocus && !(ActiveControl is Button)))
                {
                    FinishDate(true);
                    return true;
                }
                if (field != null)
                {
                    if (ReadDate(field)) field.Input.SelectAll();
                    return true;
                }
            }
            return base.ProcessDialogKey(keyData);
        }

        private bool ReadDate(DateField field)
        {
            if (field.Commit()) return true;
            return DateError(field, "请输入有效的" + field.Input.AccessibleName + "，如 2026-12-31 18:56。");
        }

        private bool DateError(DateField field, string message)
        {
            dateError = true;
            validation.Text = message;
            field.Input.Focus();
            field.Input.SelectAll();
            body.ScrollControlIntoView(field);
            return false;
        }

        // Preserve sub-second precision and the original DST offset on untouched tasks.
        private static DateTime ToUtc(DateTime local, DateTime original)
        {
            return DateEntry.WholeSecond(original.ToLocalTime()) == local
                ? original : TimeZoneInfo.ConvertTimeToUtc(local);
        }

        private void RefreshTagLabel()
        {
            tags.Text = !tags.Enabled ? "可在设置中创建标签" :
                selectedTags.Length == 0 ? "选择标签" : String.Join("   ·   ", selectedTags);
        }

        private void ChooseTags(List<string> choices)
        {
            int height = Math.Min(275,Math.Max(65,choices.Count * 25));
            using (var dialog = new SimpleDialog("选择标签",414,height+115))
            {
                var list = new ChoiceList {
                    CheckOnClick = true, BackColor = Ui.Field, ForeColor = Ui.Ink,
                    Font = Ui.Typeface(TextRole.Input), BorderStyle = BorderStyle.None, AccessibleName = "任务标签"
                };
                foreach (var name in choices) list.Items.Add(name, selectedTags.Contains(name, StringComparer.OrdinalIgnoreCase));
                Ui.RoundField(dialog,list,22,58,370,height);
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                selectedTags = list.CheckedItems.Cast<string>().ToArray();
                RefreshTagLabel();
            }
        }

        private void Finish(string command)
        {
            Command = command;
            DialogResult = DialogResult.OK;
        }

        private void Save()
        {
            if (String.IsNullOrWhiteSpace(title.Text)) { validation.Text = "请输入任务名称。"; title.Focus(); return; }
            if (!ReadDate(start) || !ReadDate(due)) return;
            DateTime startTime = start.Value, dueTime = due.Value;
            if (TimeZoneInfo.Local.IsInvalidTime(startTime) || TimeZoneInfo.Local.IsInvalidTime(dueTime))
            {
                DateError(TimeZoneInfo.Local.IsInvalidTime(startTime) ? start : due, "所选本地时刻不存在，请调整日期或时间。");
                return;
            }
            var startUtc = ToUtc(startTime, task.StartUtc);
            var dueUtc = ToUtc(dueTime, task.DueUtc);
            if (dueTime == startTime && dueUtc < startUtc) startUtc = dueUtc;
            if (dueTime < startTime || dueUtc < startUtc) { DateError(due, "截止时间不能早于实际开始时间。"); return; }
            if (dueUtc == DateTime.MinValue) { DateError(due, "截止时间超出了支持的范围。"); return; }
            task.Title = title.Text.Trim();
            task.Category = Ui.CatalogValue(category);
            task.Tags = String.Join(",", selectedTags);
            task.Notes = notes.Text;
            task.Type = Types[type.SelectedIndex];
            task.Priority = priority.SelectedIndex;
            task.DialStyle = style.SelectedIndex == 2 ? "simple" : style.SelectedIndex == 1 ? "ticks" : "standard";
            task.StartUtc = startUtc;
            task.DueUtc = dueUtc;
            task.Desktop = desktop.Checked;
            task.RemainingProgress = balance.Checked;
            task.Repeat = task.Type == "repeat" ? Periods[period.SelectedIndex] : "none";
            task.RepeatTrigger = repeatTrigger.SelectedIndex == 1 ? "deadline" : "complete";
            if (rules.SelectedIndex == 1 && customPlan != null)
            {
                customPlan.Enabled = true;
                customPlan.ApplyTo(task);
            }
            else if (rules.SelectedIndex == 0)
            {
                task.Reminders = null;
                task.Mute = false;
                task.ReminderMethod = "";
                task.OverduePolicy = "once";
            }
            else task.Mute = true;
            task.DndException = exception.Checked;
            Result = task;
            Finish("save");
        }
    }
}
