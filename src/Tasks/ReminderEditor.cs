using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace nondara
{
    internal static class ReminderEditor
    {
        internal static readonly string[] Methods = { "center", "system", "sound", "both" };
        private static readonly string[] Policies = { "once", "repeat", "daily" };

        // All changes stay in a copy until OK. Keep IDs of unchanged rules so
        // previously delivered events cannot fire again when a preset is edited.
        internal static ReminderPlan Edit(Form owner, string title, ReminderPlan source, bool preset)
        {
            var plan = source.Clone();
            using (var dialog = new SimpleDialog(title, 540, 470, preset ? 140 : 0))
            {
                var active = new SwitchBox("启用提醒", !preset || plan.Enabled) { AutoSize = true };
                Ui.Place(dialog, active, 394, 12, 124, 30);
                active.Visible = preset;
                var method = Ui.Select(Methods.Select(ReminderPlan.MethodLabel).ToArray(), Math.Max(0, Array.IndexOf(Methods, plan.Method)));
                dialog.AddField("提醒方式", method, 52);

                var count = Ui.Text("", 9, Ui.Ink, true);
                Ui.Place(dialog, count, 22, 111, 314, 31);
                var deadline = new SwitchBox("截止时提醒", plan.Rules.Any(r => r.Mode == "offset" && r.Value == 0)) { AutoSize = true };
                Ui.Place(dialog, deadline, 361, 111, 157, 31);
                var list = new ListBox {
                    BackColor = Ui.Field, ForeColor = Ui.Ink, BorderStyle = BorderStyle.None,
                    Font = Ui.Typeface(TextRole.Body), IntegralHeight = false, AccessibleName = "提前提醒列表"
                };
                list.DrawMode = DrawMode.OwnerDrawFixed;
                list.ItemHeight = Ui.Px(28);
                list.DrawItem += delegate(object sender, DrawItemEventArgs e)
                {
                    if (e.Index < 0) return;
                    bool selected = (e.State & DrawItemState.Selected) != 0;
                    using (var brush = new SolidBrush(selected ? Ui.Highlight : Ui.Field)) e.Graphics.FillRectangle(brush, e.Bounds);
                    TextRenderer.DrawText(e.Graphics, list.Items[e.Index].ToString(), list.Font, e.Bounds,
                        selected ? Ui.Accent : Ui.Ink, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                        TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                };
                Ui.RoundField(dialog, list, 22, 149, 382, 117);
                var remove = Ui.Button("移除", null);
                Ui.Place(dialog, remove, 416, 149, 102, 34);
                var amount = new SafeNumber { Minimum = 1, Maximum = 5256000, Value = 15, AccessibleName = "提前数值" };
                var units = Ui.Select(new[] { "分钟", "小时", "天" }, 0);
                units.AccessibleName = "提前单位";
                int[] factors = { 1, 60, 1440 };
                units.SelectedIndexChanged += delegate { amount.Maximum = 5256000 / factors[units.SelectedIndex]; };
                Ui.Place(dialog, Ui.Text("提前", 9, Ui.Muted), 22, 279, 51, 30);
                Ui.RoundField(dialog, amount, 78, 279, 145, 32);
                Ui.Place(dialog, units, 236, 279, 168, 30);
                var add = Ui.Button("添加", null);
                Ui.Place(dialog, add, 416, 276, 102, 35);
                var feedback = Ui.Text("", 8.5f, Ui.Red);
                Ui.Place(dialog, feedback, 22, 311, 496, 24);

                var policy = Ui.Select(new[] { "不重复", "按间隔重复", "每天定时提醒" },
                    Math.Max(0, Array.IndexOf(Policies, ReminderPlan.Policy(plan.Overdue))));
                policy.AccessibleName = "逾期后";
                Ui.Place(dialog, Ui.Text("逾期后", 9, Ui.Muted), 22, 338, 220, 25);
                Ui.Place(dialog, policy, 22, 366, 216, 32);
                var interval = new SafeNumber { Minimum = 1, Maximum = 8760, Value = Math.Max(1, Math.Min(8760, plan.IntervalHours)), AccessibleName = "逾期间隔小时" };
                var hour = new SafeNumber { Maximum = 23, Value = Math.Max(0, Math.Min(23, plan.DigestHour)), AccessibleName = "每天提醒小时" };
                var detail = Ui.Text("", 9, Ui.Muted);
                Ui.Place(dialog, detail, 258, 338, 260, 25);
                var intervalBox = Ui.RoundField(dialog, interval, 258, 366, 260, 32);
                var hourBox = Ui.RoundField(dialog, hour, 258, 366, 260, 32);

                Action refresh = delegate
                {
                    plan.Enabled = !preset || active.Checked;
                    plan.Method = Methods[method.SelectedIndex];
                    plan.Overdue = Policies[policy.SelectedIndex];
                    plan.IntervalHours = (int)interval.Value;
                    plan.DigestHour = (int)hour.Value;
                    count.Text = "提醒时点  ·  " + plan.Rules.Count + " 次";
                    detail.Text = policy.SelectedIndex == 1 ? "间隔小时数" : policy.SelectedIndex == 2 ? "每天几点（24 小时制）" : "";
                    intervalBox.Visible = policy.SelectedIndex == 1;
                    hourBox.Visible = policy.SelectedIndex == 2;
                    foreach (var control in new Control[] { method, deadline, list, amount, units, add, policy, interval, hour })
                        control.Enabled = plan.Enabled;
                    remove.Enabled = plan.Enabled && list.SelectedIndex >= 0;
                };
                Action populate = delegate
                {
                    list.Items.Clear();
                    foreach (var rule in plan.Rules.OrderByDescending(r => r.Value))
                        if (rule.Mode != "offset" || rule.Value != 0) list.Items.Add(new RuleItem(rule));
                    if (list.Items.Count > 0) list.SelectedIndex = 0;
                    feedback.Text = "";
                    refresh();
                };
                Func<double, ReminderRule> offset = minutes => source.Rules.FirstOrDefault(r => r.Mode == "offset" && r.Value == minutes)
                    ?? new ReminderRule { Value = minutes, Id = "offset-" + minutes.ToString(System.Globalization.CultureInfo.InvariantCulture) };
                deadline.CheckedChanged += delegate
                {
                    plan.Rules.RemoveAll(r => r.Mode == "offset" && r.Value == 0);
                    if (deadline.Checked) plan.Rules.Add(offset(0));
                    refresh();
                };
                add.Click += delegate
                {
                    double minutes = (double)amount.Value * factors[units.SelectedIndex];
                    if (plan.Rules.Any(r => r.Mode == "offset" && r.Value == minutes))
                    {
                        feedback.Text = "这个时间已添加。";
                        return;
                    }
                    plan.Rules.Add(offset(minutes));
                    populate();
                };
                remove.Click += delegate
                {
                    var selected = list.SelectedItem as RuleItem;
                    if (selected != null) plan.Rules.Remove(selected.Rule);
                    populate();
                };
                list.SelectedIndexChanged += delegate { remove.Enabled = list.SelectedIndex >= 0; };
                active.CheckedChanged += delegate { refresh(); };
                method.SelectedIndexChanged += delegate { refresh(); };
                policy.SelectedIndexChanged += delegate { refresh(); };
                interval.ValueChanged += delegate { refresh(); };
                hour.ValueChanged += delegate { refresh(); };
                populate();
                dialog.ValidateChoice = delegate
                {
                    refresh();
                    return plan.Enabled && plan.Rules.Count == 0 && plan.Overdue == "once"
                        ? "请添加提醒时点或选择逾期提醒。" : null;
                };
                return dialog.ShowDialog(owner) == DialogResult.OK ? plan : null;
            }
        }

        private sealed class RuleItem
        {
            internal readonly ReminderRule Rule;
            internal RuleItem(ReminderRule rule) { Rule = rule; }
            public override string ToString() { return "  " + ReminderPlan.RuleLabel(Rule); }
        }
    }
}
