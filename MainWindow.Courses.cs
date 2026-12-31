using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace nondara
{
    internal sealed partial class MainWindow
    {
        private const string TimetableFilter = "Excel 工作簿 (*.xlsx)|*.xlsx|CSV 表格 (*.csv)|*.csv";

        private static ActionButton WeekStartButton(SimpleDialog dialog, DateTime monday, Action<DateTime> change)
        {
            var control = new ActionButton(Course.DateKey(monday), ButtonStyle.Normal, Glyph.Calendar)
                { AccessibleName = "第一教学周周一" };
            control.Click += delegate
            {
                var chosen = PickDay(dialog, monday, "第一教学周周一", true);
                if (!chosen.HasValue) return;
                monday = chosen.Value;
                change(monday);
                control.Text = Course.DateKey(monday);
            };
            return control;
        }

        private static TextBox CourseTime(SimpleDialog owner, Control host, string label, string initial, int x, int y, bool end)
        {
            var field = Ui.Input(initial);
            field.AccessibleName = label;
                Ui.RoundField(host, field, x, y, 149);
            var clock = new ActionButton("", ButtonStyle.Normal, Glyph.Clock) { AccessibleName = "选择" + label };
            Ui.Place(host, clock, x + 155, y, 43, 37);
            clock.Click += delegate
            {
                using (var pick = new SimpleDialog(label, 324, 389))
                {
                    int value = 480;
                    try { value = CourseSheet.ParseMinute(field.Text, end); } catch (FormatException) { }
                    var wheels = new TimeWheels(false);
                    var reading = Ui.Text(Course.TimeLabel(value), 12, Ui.Accent, true);
                    reading.TextAlign = ContentAlignment.MiddleCenter;
                    wheels.Picked += time => { value = (int)time.TotalMinutes; reading.Text = Course.TimeLabel(value); };
                    wheels.SetTime(TimeSpan.FromMinutes(value), true);
                    Ui.Place(pick, wheels, 22, 52, 280, 245);
                    Ui.Place(pick, reading, 22, 299, 280, 32);
                    if (end)
                    {
                        var midnight = new ActionButton("24:00", ButtonStyle.Link);
                        midnight.Click += delegate { value = 1440; pick.DialogResult = DialogResult.OK; };
                        Ui.Place(pick, midnight, 18, 347, 85, 32);
                    }
                    if (pick.ShowDialog(owner) == DialogResult.OK) field.Text = Course.TimeLabel(value);
                }
            };
            return field;
        }

        private void EditCourse(Course original, DateTime day)
        {
            bool adding = original == null;
            var term = store.Data.Term;
            var value = adding ? new Course {
                Weekday = ((int)day.DayOfWeek + 6) % 7 + 1, FirstMonday = Course.DateKey(term.Monday()),
                TermId = term.Id, StartPeriod = 1, EndPeriod = Math.Min(2, term.Periods.Count)
            } : original.Clone();
            bool linked = value.TermId == term.Id;
            bool fixedTime = !linked || value.StartPeriod == 0;
            int weekCount = linked ? term.WeekCount : Math.Max(term.WeekCount, value.Weeks.Last());
            using (var editor = new SimpleDialog(adding ? "添加课程" : "编辑课程", 598, 527, 310))
            {
                var scope = Ui.Text(linked ? term.Name : "", 9, Ui.Muted);
                scope.TextAlign = ContentAlignment.MiddleRight;
                if (linked) Ui.Place(editor, scope, 238, 12, 338, 29);
                else
                {
                    var anchor = WeekStartButton(editor, value.TermStart(), d => value.FirstMonday = Course.DateKey(d));
                    Ui.Place(editor, anchor, 405, 10, 171, 34);
                    Ui.Place(editor, Ui.Text("第一周周一", 9, Ui.Muted), 300, 12, 102, 29);
                }
                var name = Ui.Input(value.Name);
                var campus = Ui.Input(value.Campus);
                var room = Ui.Input(value.Location);
                var teacher = Ui.Input(value.Teacher);
                ClassField(editor, name, "课程名称", 22, 54, 356);
                ClassField(editor, campus, "教学区", 394, 54, 182);
                ClassField(editor, room, "上课地点", 22, 128, 356);
                ClassField(editor, teacher, "授课教师", 394, 128, 182);
                var weekday = Ui.Select(Enumerable.Range(1, 7).Select(Course.DayLabel).ToArray(), value.Weekday - 1);
                int count = term.Periods.Count;
                var starts = term.Periods.Select((p, i) => "第 " + (i + 1) + " 节   " + Course.TimeLabel(p.Start)).ToList();
                var ends = term.Periods.Select((p, i) => "第 " + (i + 1) + " 节   " + Course.TimeLabel(p.End)).ToList();
                if (fixedTime)
                {
                    starts.Add("原时段   " + Course.TimeLabel(value.StartMinute));
                    ends.Add("原时段   " + Course.TimeLabel(value.EndMinute));
                }
                var first = Ui.Select(starts.ToArray(), fixedTime ? count : value.StartPeriod - 1);
                var last = Ui.Select(ends.ToArray(), fixedTime ? count : value.EndPeriod - 1);
                ClassField(editor, weekday, "星期", 22, 202, 144);
                ClassField(editor, first, "起始节次", 182, 202, 190);
                ClassField(editor, last, "结束节次", 388, 202, 188);
                var weeks = Ui.Panel(Ui.Back);
                weeks.AutoScroll = true;
                weeks.AccessibleName = "教学周";
                Ui.MatchScrollBar(weeks);
                Ui.Place(editor, weeks, 21, 318, 556, 86);
                var options = new List<WeekChoice>();
                var summary = Ui.Text("", 9, Ui.Muted);
                Ui.Place(editor, summary, 22, 410, 554, 32);
                Action refresh = delegate
                {
                    editor.ClearValidation();
                    int dow = weekday.SelectedIndex + 1;
                    foreach (var b in options) b.Enabled = !linked || term.Includes(b.Week, dow);
                    var chosen = options.Where(b => b.Enabled && b.Chosen).Select(b => b.Week).ToList();
                    bool keep = first.SelectedIndex == count;
                    string hours = keep ? value.Hours() : Course.TimeLabel(term.Periods[first.SelectedIndex].Start) +
                        " – " + Course.TimeLabel(term.Periods[last.SelectedIndex].End);
                    summary.Text = hours + "      " + chosen.Count + " 次";
                    if (chosen.Count > 0)
                    {
                        var anchor = value.TermStart();
                        if ((DateTime.MaxValue.Date - anchor).Days < 7 * (chosen.Last() - 1) + dow - 1) return;
                        summary.Text += "      " + Course.DateKey(anchor.AddDays(7 * (chosen.First() - 1) + dow - 1));
                        if (chosen.Count > 1) summary.Text += "  –  " + Course.DateKey(anchor.AddDays(7 * (chosen.Last() - 1) + dow - 1));
                    }
                };
                Ui.Place(editor, Ui.Text("教学周", 10, Ui.Ink, true), 22, 279, 121, 33);
                int column = weekCount > 16 ? 66 : 70;
                for (int i = 0; i < weekCount; i++)
                {
                    var b = new WeekChoice(i + 1) { Chosen = adding || value.Weeks.Contains(i + 1) };
                    b.Click += delegate { b.Chosen = !b.Chosen; refresh(); };
                    Ui.Place(weeks, b, (i % 8) * column, i / 8 * 43, column - 5, 38);
                    options.Add(b);
                }
                string[] captions = { "全选", "清空", "单周", "双周" };
                for (int i = 0; i < captions.Length; i++)
                {
                    int mode = i;
                    var shortcut = new ActionButton(captions[i], ButtonStyle.Link);
                    shortcut.Click += delegate
                    {
                        WeekChoice.Batch(options,mode);
                        refresh();
                    };
                    Ui.Place(editor, shortcut, 316 + 66 * i, 279, 62, 33);
                }
                first.SelectedIndexChanged += delegate
                {
                    if (first.SelectedIndex > last.SelectedIndex || last.SelectedIndex == count) last.SelectedIndex = first.SelectedIndex;
                    refresh();
                };
                last.SelectedIndexChanged += delegate
                {
                    if (last.SelectedIndex < first.SelectedIndex || last.SelectedIndex == count) first.SelectedIndex = last.SelectedIndex;
                    refresh();
                };
                weekday.SelectedIndexChanged += delegate { refresh(); };
                foreach (var field in new[] { name, campus, room, teacher }) field.TextChanged += delegate { editor.ClearValidation(); };
                foreach (var control in editor.Controls.OfType<ActionButton>().Where(b => b.AccessibleName == "第一教学周周一"))
                    control.TextChanged += delegate { refresh(); };
                refresh();
                var confirm = (Button)editor.AcceptButton;
                confirm.Text = adding ? "添加" : "保存";
                if (!adding)
                {
                    var remove = new ActionButton("删除课程", ButtonStyle.Quiet, Glyph.Trash) { ForeColor = Ui.Red };
                    remove.Click += delegate
                    {
                        if (!AppPrompt.Confirm(editor, "删除课程？", "「" + original.Name + "」的全部 " + original.Weeks.Count +
                            " 次课程都将从课程表和日历中移除。", "删除课程", Glyph.Book, true)) return;
                        editor.DialogResult = DialogResult.Abort;
                    };
                    Ui.Place(editor, remove, 16, 484, 117, 35);
                }
                editor.Shown += delegate { name.Focus(); name.SelectAll(); };
                editor.ValidateChoice = delegate
                {
                    try
                    {
                        var saved = value.Clone();
                        saved.Name = name.Text;
                        saved.Campus = campus.Text;
                        saved.Teacher = teacher.Text;
                        saved.Location = room.Text;
                        saved.Weekday = weekday.SelectedIndex + 1;
                        saved.Weeks = options.Where(b => b.Enabled && b.Chosen).Select(b => b.Week).ToList();
                        if (saved.Weeks.Count == 0) return "请至少选择一个教学周。";
                        if (first.SelectedIndex != count)
                        {
                            saved.StartPeriod = first.SelectedIndex + 1;
                            saved.EndPeriod = last.SelectedIndex + 1;
                            saved.StartMinute = term.Periods[first.SelectedIndex].Start;
                            saved.EndMinute = term.Periods[last.SelectedIndex].End;
                            if (saved.TermStart() == term.Monday()) saved.TermId = term.Id;
                        }
                        store.Change(d => d.SaveCourse(saved));
                        value = saved;
                        return null;
                    }
                    catch (FormatException error) { return error.Message; }
                    catch (Exception error) { store.Log(error); return "保存失败，请重试。"; }
                };
                var result = editor.ShowDialog(this);
                if (result == DialogResult.Abort && !adding) DeleteCourse(original.Id);
                else if (result == DialogResult.OK)
                {
                    var dates = value.Dates(DateTime.MinValue, DateTime.MaxValue);
                    selectedDay = dates.OrderBy(d => Math.Abs((d - day).Days)).First();
                    if (calendarFilter == 1) calendarFilter = 0;
                    Render();
                    SetFlash(adding ? "课程已添加。" : "课程已保存。");
                }
            }
        }

        private void DeleteCourse(string id)
        {
            if (!RunAction(() => store.Change(d => d.Courses.RemoveAll(c => c.Id == id)))) return;
            Render();
            SetFlash("课程已删除。");
        }

        private static string DroppedCourseFile(DragEventArgs e)
        {
            if ((e.AllowedEffect & DragDropEffects.Copy) == 0 || e.Data == null ||
                !e.Data.GetDataPresent(DataFormats.FileDrop, false)) return null;
            var files = e.Data.GetData(DataFormats.FileDrop, false) as string[];
            if (files == null || files.Length != 1 || String.IsNullOrWhiteSpace(files[0])) return null;
            var extension = Path.GetExtension(files[0]);
            return String.Equals(extension, ".xlsx", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(extension, ".csv", StringComparison.OrdinalIgnoreCase) ? files[0] : null;
        }

        private static void EnableCourseDrop(Control target, Action<string> open, Action<bool> highlight)
        {
            target.AllowDrop = true;
            target.DragEnter += (sender, e) =>
            {
                bool supported = DroppedCourseFile(e) != null;
                e.Effect = supported ? DragDropEffects.Copy : DragDropEffects.None;
                highlight(supported);
            };
            target.DragLeave += delegate { highlight(false); };
            target.DragDrop += (sender, e) =>
            {
                highlight(false);
                string path = DroppedCourseFile(e);
                // Leave the shell's drag loop before opening a modal preview.
                if (path != null) target.BeginInvoke(new Action(() => { if (!target.IsDisposed) open(path); }));
            };
        }

        private void ImportCourses(string initialFile)
        {
            using (var dialog = new SimpleDialog("导入课表", 698, 514, 158))
            {
                var template = new ActionButton("保存课表模板", ButtonStyle.Link, Glyph.Folder);
                template.Click += delegate { SaveCourseTemplate(dialog); };
                Ui.Place(dialog, template, 532, 8, 148, 34);
                var source = Ui.Text("课表文件", 10, Ui.Muted);
                Ui.Place(dialog, source, 22, 55, 509, 35);
                var choose = Ui.Button("选择文件", null);
                choose.Symbol = Glyph.Folder;
                Ui.Place(dialog, choose, 537, 54, 139, 37);
                Ui.Place(dialog, Ui.Text("第一教学周周一", 9, Ui.Muted), 22, 105, 138, 35);
                DateTime monday = store.Data.Term.Monday();
                var notice = Ui.Text("", 9, Ui.Muted);
                notice.TextAlign = ContentAlignment.MiddleRight;
                Ui.Place(dialog, notice, 369, 106, 305, 32);
                var preview = new ListBox {
                    AccessibleName = "课表预览", DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = Ui.Px(67),
                    IntegralHeight = false, BorderStyle = BorderStyle.None, BackColor = Ui.Surface, ForeColor = Ui.Ink
                };
                var previewFrame = Ui.RoundField(dialog, preview, 22, 154, 654, 289);
                previewFrame.Visible = false;
                var drop = new CourseDropButton();
                drop.Click += delegate { choose.PerformClick(); };
                Ui.Place(dialog, drop, 22, 154, 654, 289);
                var items = new List<Course>();
                int added = 0;
                var ok = (Button)dialog.AcceptButton;
                ok.Text = "导入";
                ok.Enabled = false;
                var existing = new HashSet<string>(store.Data.Courses.Select(c => c.Key()), StringComparer.OrdinalIgnoreCase);
                var duplicate = new HashSet<string>();
                Action refresh = delegate
                {
                    dialog.ClearValidation();
                    notice.Text = "";
                    ok.Enabled = false;
                    previewFrame.Visible = false;
                    drop.Visible = true;
                    preview.Items.Clear();
                    duplicate.Clear();
                    var seen = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
                    try
                    {
                        foreach (var item in items)
                        {
                            item.FirstMonday = Course.DateKey(monday);
                            item.Validate();
                            item.TermId = "";
                            item.StartPeriod = item.EndPeriod = 0;
                            var term = store.Data.Term;
                            if (monday == term.Monday() && item.Weeks.All(w => term.Includes(w, item.Weekday)))
                            {
                                term.MatchPeriods(item);
                                term.Assign(item);
                            }
                            if (!seen.Add(item.Key())) duplicate.Add(item.Id);
                        }
                        preview.BeginUpdate();
                        foreach (var item in items) preview.Items.Add(item.Name);
                        preview.EndUpdate();
                        previewFrame.Visible = true;
                        drop.Visible = false;
                        int count = items.Count - duplicate.Count;
                        notice.Text = "可导入 " + count + " 条" + (duplicate.Count == 0 ? "" : "    跳过重复 " + duplicate.Count + " 条");
                        ok.Enabled = count > 0;
                    }
                    catch (FormatException ex) { dialog.ShowValidation(ex.Message); }
                };
                var start = WeekStartButton(dialog, monday, d => { monday = d; if (items.Count > 0) refresh(); });
                Ui.Place(dialog, start, 167, 104, 176, 37);
                preview.DrawItem += delegate(object sender, DrawItemEventArgs e)
                {
                    if (e.Index < 0 || e.Index >= items.Count) return;
                    Course c = items[e.Index];
                    var g = e.Graphics;
                    var state = g.Save();
                    var r = e.Bounds;
                    using (var brush = new SolidBrush((e.State & DrawItemState.Selected) != 0 ? Ui.Highlight : Ui.Surface))
                        g.FillRectangle(brush, r);
                    Ui.BeginDraw(g, preview.ClientSize);
                    int y = Ui.Units(r.Top), w = Ui.Units(r.Width);
                    var muted = duplicate.Contains(c.Id);
                    Ui.DrawText(g, Course.DayLabel(c.Weekday) + "   " + c.Hours(), Ui.Pixels(16, FontStyle.Bold), muted ? Ui.Dim : Ui.Accent,
                        new Rectangle(14, y + 7, 185, 26));
                    Ui.DrawText(g, c.WeekLabel() + " 周", Ui.Typeface(TextRole.Auxiliary), Ui.Muted,
                        new Rectangle(14, y + 34, 181, 22));
                    Ui.DrawText(g, c.Name, Ui.Typeface(TextRole.Task), muted ? Ui.Dim : Ui.Ink, new Rectangle(211, y + 7, w - 334, 26));
                    Ui.DrawText(g, AgendaButton.Details(c), Ui.Typeface(TextRole.Auxiliary), Ui.Muted,
                        new Rectangle(211, y + 34, w - 231, 22));
                    Ui.DrawText(g, muted ? "重复" : c.Weeks.Count + " 次", Ui.Typeface(TextRole.Body), muted ? Ui.Muted : Ui.Sky,
                        new Rectangle(w - 116, y + 7, 100, 25), TextFormatFlags.Right);
                    using (var pen = new Pen(Ui.Border)) g.DrawLine(pen, 14, y + 66, w - 14, y + 66);
                    g.Restore(state);
                };
                Action<string> load = path =>
                {
                    source.Text = Path.GetFileName(path);
                    previewFrame.Visible = false;
                    drop.Visible = true;
                    items.Clear();
                    preview.Items.Clear();
                    notice.Text = "";
                    dialog.ClearValidation();
                    ok.Enabled = false;
                    try { items = CourseSheet.Load(path, monday); refresh(); }
                    catch (InvalidDataException ex) { dialog.ShowValidation(ex.Message); }
                    catch (IOException) { dialog.ShowValidation("无法打开课表，请检查文件是否正被占用。"); }
                    catch (UnauthorizedAccessException) { dialog.ShowValidation("无权读取此文件，请换一个位置。"); }
                    catch (Exception ex) { store.Log(ex); dialog.ShowValidation("无法读取课表，请检查文件格式。"); }
                };
                choose.Click += delegate
                {
                    using (var file = new OpenFileDialog {
                        Filter = "课表文件 (*.xlsx, *.csv)|*.xlsx;*.csv|" + TimetableFilter, Title = "选择课表"
                    })
                        if (file.ShowDialog(dialog) == DialogResult.OK) load(file.FileName);
                };
                EnableCourseDrop(dialog, load, active =>
                {
                    drop.DragHighlight(active);
                    choose.ForeColor = active ? Ui.Accent : Ui.Ink;
                });
                if (!String.IsNullOrEmpty(initialFile)) load(initialFile);
                dialog.ValidateChoice = delegate
                {
                    if (items.Count == 0) return "请先选择课表。";
                    try { store.Change(d => added = d.ImportCourses(items)); return null; }
                    catch (Exception ex) { store.Log(ex); return "无法导入，请检查课表后重试。"; }
                };
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                var fresh = items.Where(i => !duplicate.Contains(i.Id)).ToList();
                if (fresh.Count > 0)
                {
                    var dates = fresh.SelectMany(c => c.Dates(DateTime.MinValue, DateTime.MaxValue));
                    selectedDay = dates.OrderBy(d => Math.Abs((d - selectedDay).Days)).ThenBy(d => d).First();
                }
                showCourseList = false;
                if (calendarFilter == 1) calendarFilter = 0;
                Render();
                SetFlash("已导入 " + added + " 条课程安排。");
            }
        }

        private void SaveCourseTemplate(Form owner)
        {
            using (var file = new SaveFileDialog { Filter = TimetableFilter, FileName = Brand.EnglishName + "-courses", AddExtension = true })
            {
                if (file.ShowDialog(owner) == DialogResult.OK && RunAction(() => CourseSheet.SaveTemplate(file.FileName)))
                    SetFlash("课表模板已保存。");
            }
        }
    }

    internal sealed class CourseDropButton : MotionButton
    {
        internal CourseDropButton()
        {
            AccessibleName = "拖入或选择课表文件";
            Text = "拖放 .xlsx 或 .csv 文件，或点击选择";
        }

        internal void DragHighlight(bool over) { Hover.To(over ? 1 : 0, 130); }

        protected override void PaintFace(Graphics g, RectangleF bounds, Size area)
        {
            float over = Hover.Value;
            Ui.Fill(g, bounds, 15, Ui.Blend(Ui.Surface, Ui.Highlight, over * .68));
            Ui.Outline(g, bounds, 15, Ui.Blend(Ui.Border, Ui.Accent, over));
            float x = area.Width * .5f, y = area.Height * .5f - 21 - over * 4;
            using (var disc = new SolidBrush(Ui.Blend(Ui.Surface, Ui.Accent, .13 + over * .1)))
                g.FillEllipse(disc, x - 31, y - 31, 62, 62);
            Ui.Icon(g, Glyph.Book, x - 16, y - 16, 32, Ui.Accent);
            Ui.DrawText(g, Text, Ui.Typeface(TextRole.Input), Ui.Blend(Ui.Muted, Ui.Ink, over),
                new Rectangle(5, area.Height / 2 + 24, area.Width - 10, 30), TextFormatFlags.HorizontalCenter);
        }
    }
}
