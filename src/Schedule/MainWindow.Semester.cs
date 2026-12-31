using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace nondara
{
    internal sealed partial class MainWindow
    {
        private void EditTerm()
        {
            var term = store.Data.Term.Clone();
            var start = term.Start();
            var end = term.End();
            var legacy = store.Data.Courses.Count(c => String.IsNullOrEmpty(c.TermId) && c.TermStart() == term.Monday());
            using (var editor = new SimpleDialog("课表设置", 628, 592, 362))
            {
                ((Button)editor.AcceptButton).Text = "保存";
                var name = Ui.Input(term.Name);
                ClassField(editor, name, "学期名称", 22, 53, 206);
                var startButton = new ActionButton(term.StartDate, ButtonStyle.Normal, Glyph.Calendar) { AccessibleName = "学期开始日期" };
                var endButton = new ActionButton(term.EndDate, ButtonStyle.Normal, Glyph.Calendar) { AccessibleName = "学期结束日期" };
                Ui.Place(editor, Ui.Text("学期开始日期", 9, Ui.Muted), 242, 53, 171, 23);
                Ui.Place(editor, Ui.Text("学期结束日期", 9, Ui.Muted), 430, 53, 170, 23);
                Ui.Place(editor, startButton, 242, 79, 174, 37);
                Ui.Place(editor, endButton, 430, 79, 176, 37);

                var weeks = ClassNumber("总教学周数", 1, 53, term.WeekCount);
                var count = ClassNumber("每日节数", 1, 1440, term.Periods.Count);
                ClassField(editor, weeks, "总教学周数", 22, 127, 118);
                ClassField(editor, count, "每日节数", 158, 127, 118);
                var notify = new SwitchBox("课前提醒", store.Data.CourseReminders);
                Ui.Place(editor, notify, 304, 152, 124, 37);
                var lead = ClassNumber("提前分钟", 0, 1440, store.Data.CourseLeadMinutes);
                ClassField(editor, lead, "提前分钟", 450, 127, 156);
                notify.CheckedChanged += delegate { lead.Enabled = notify.Checked; };
                lead.Enabled = notify.Checked;

                bool syncing = false;
                Action setEnd = delegate
                {
                    editor.ClearValidation();
                    var monday = Course.Monday(start);
                    int delta = (int)weeks.Value * 7 - 1;
                    if ((DateTime.MaxValue.Date - monday).Days < delta)
                    {
                        editor.ShowValidation("学期超出日历范围。");
                        return;
                    }
                    end = monday.AddDays(delta);
                    endButton.Text = Course.DateKey(end);
                };
                startButton.Click += delegate
                {
                    var date = PickDay(editor, start, "学期开始日期", false);
                    if (!date.HasValue || date.Value == start) return;
                    start = date.Value;
                    startButton.Text = Course.DateKey(start);
                    setEnd();
                };
                endButton.Click += delegate
                {
                    var date = PickDay(editor, end, "学期结束日期", false);
                    if (!date.HasValue) return;
                    int total = AcademicTerm.WeeksBetween(start, date.Value);
                    if (total < 1 || total > 53)
                    {
                        editor.ShowValidation("结束日期须在开始日期之后且不超过 53 周。");
                        return;
                    }
                    editor.ClearValidation();
                    end = date.Value;
                    endButton.Text = Course.DateKey(end);
                    syncing = true;
                    weeks.Value = total;
                    syncing = false;
                };
                weeks.ValueChanged += delegate { if (!syncing) setEnd(); };

                var preserve = new SwitchBox("保留现有课程，另开新学期", false);
                if (store.Data.Courses.Any(c => c.TermId == term.Id))
                    Ui.Place(editor, preserve, 336, 10, 276, 32);
                var bind = new SwitchBox("同步调整同期开课的 " + legacy + " 条旧课程", false);
                if (legacy > 0) Ui.Place(editor, bind, 22, 549, 351, 34);
                preserve.CheckedChanged += delegate { bind.Checked = false; bind.Enabled = !preserve.Checked; };

                Ui.Place(editor, Ui.Text("节次", 10, Ui.Ink, true), 22, 207, 76, 33);
                Ui.Place(editor, Ui.Text("开始时间", 9, Ui.Muted), 128, 207, 150, 33);
                Ui.Place(editor, Ui.Text("结束时间", 9, Ui.Muted), 371, 207, 113, 33);
                var previous = new ActionButton("", ButtonStyle.Quiet, Glyph.Back) { AccessibleName = "上一组节次" };
                var next = new ActionButton("", ButtonStyle.Quiet, Glyph.Next) { AccessibleName = "下一组节次" };
                var pageLabel = Ui.Text("", 9, Ui.Muted);
                pageLabel.TextAlign = ContentAlignment.MiddleCenter;
                Ui.Place(editor, previous, 478, 207, 30, 32);
                Ui.Place(editor, pageLabel, 509, 207, 66, 32);
                Ui.Place(editor, next, 576, 207, 30, 32);
                var rows = Ui.Panel(Ui.Back);
                Ui.Place(editor, rows, 22, 247, 584, 265);
                var values = term.Periods.Select(p => new[] { Course.TimeLabel(p.Start), Course.TimeLabel(p.End) }).ToList();
                const int pageSize = 6;
                int group = 0;
                Action refresh = delegate
                {
                    int total = (int)count.Value;
                    while (values.Count < total)
                    {
                        int begin = 1440;
                        try { begin = CourseSheet.ParseMinute(values.Last()[1], true) + 10; } catch (FormatException) { }
                        values.Add(begin <= 1395 ? new[] { Course.TimeLabel(begin), Course.TimeLabel(begin + 45) } : new[] { "", "" });
                    }
                    group = Math.Max(0, Math.Min(group, (total - 1) / pageSize));
                    int offset = group * pageSize;
                    previous.Enabled = group > 0;
                    next.Enabled = offset + pageSize < total;
                    pageLabel.Text = (group + 1) + "/" + ((total + pageSize - 1) / pageSize);
                    rows.SuspendLayout();
                    foreach (var item in rows.Controls.Cast<Control>().ToArray()) item.Dispose();
                    for (int i = offset; i < Math.Min(total, offset + pageSize); i++)
                    {
                        var pair = values[i];
                        int y = (i - offset) * 44;
                        string label = "第 " + (i + 1) + " 节";
                        Ui.Place(rows, Ui.Text(label, 9, Ui.Ink), 0, y, 104, 37);
                        var first = CourseTime(editor, rows, label + "开始时间", pair[0], 106, y, false);
                        var last = CourseTime(editor, rows, label + "结束时间", pair[1], 349, y, true);
                        first.TextChanged += delegate { pair[0] = first.Text; editor.ClearValidation(); };
                        last.TextChanged += delegate { pair[1] = last.Text; editor.ClearValidation(); };
                    }
                    rows.ResumeLayout();
                };
                previous.Click += delegate { group--; refresh(); };
                next.Click += delegate { group++; refresh(); };
                count.ValueChanged += delegate { editor.ClearValidation(); refresh(); };
                refresh();
                editor.ValidateChoice = delegate
                {
                    int row = -1;
                    try
                    {
                        var proposed = term.Clone();
                        if (preserve.Checked) proposed.Id = Guid.NewGuid().ToString("N");
                        proposed.Name = name.Text;
                        proposed.StartDate = Course.DateKey(start);
                        proposed.EndDate = Course.DateKey(end);
                        proposed.WeekCount = (int)weeks.Value;
                        proposed.Periods.Clear();
                        for (int i = 0; i < count.Value; i++)
                        {
                            row = i;
                            int from = CourseSheet.ParseMinute(values[i][0]), to = CourseSheet.ParseMinute(values[i][1], true);
                            if (from >= to) throw new FormatException("结束时间须晚于开始时间。");
                            if (i > 0 && from < proposed.Periods.Last().End) throw new FormatException("不能早于上一节的结束时间。");
                            proposed.Periods.Add(new LessonPeriod(from, to));
                        }
                        row = -1;
                        store.Change(d =>
                        {
                            d.ApplyTerm(proposed, bind.Checked);
                            d.CourseReminders = notify.Checked;
                            d.CourseLeadMinutes = (int)lead.Value;
                        });
                        return null;
                    }
                    catch (FormatException e)
                    {
                        if (row < 0) return e.Message;
                        group = row / pageSize;
                        refresh();
                        return "第 " + (row + 1) + " 节 · " + e.Message;
                    }
                    catch (Exception e) { store.Log(e); return "保存失败，请重试。"; }
                };
                if (editor.ShowDialog(this) != DialogResult.OK) return;
                if (selectedDay < start || selectedDay > end) selectedDay = DateTime.Today >= start && DateTime.Today <= end ? DateTime.Today : start;
                Render();
                SetFlash("课表设置已保存。");
            }
        }
    }
}
