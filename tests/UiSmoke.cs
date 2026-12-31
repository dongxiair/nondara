using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace nondara
{
    internal static partial class UiSmoke
    {
        [STAThread]
        public static int Main()
        {
            string directory = Path.Combine(Path.GetTempPath(), "nondara-ui-test-" + Guid.NewGuid().ToString("N"));
            Exception failed = null;
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                CheckNotebooks(new Store(Path.Combine(directory, "notebooks")));
                if (Environment.GetEnvironmentVariable("NONDARA_NOTEBOOK_ONLY") == "1") return 0;
                DesktopLayerSmoke.Run();
                var old = Store.LegacyDirectory(directory);
                new Store(old).Change(d => d.BackupFolder = Path.Combine(old, "Backups"));
                var current = Store.DefaultDirectory(directory);
                Check(Program.ResolveStartupDirectory(directory, old, false) == current &&
                    Program.ResolveStartupDirectory(directory, old, true) != current, "legacy startup and isolated demo");
                Check(MainWindow.StartupCommand(old, directory) == "\"" + Application.ExecutablePath + "\" --background" &&
                    MainWindow.StartupCommand(directory, directory).EndsWith("--data \"" + directory + "\""), "startup paths");
                var store = Program.OpenProfile(directory, current);
                CheckCatEntrance(new Store(Path.Combine(directory, "jump")));
                CheckIntroControls(store);
                using (var activation = new EventWaitHandle(false, EventResetMode.AutoReset))
                using (var window = new MainWindow(store, activation, true, true))
                {
                    window.Shown += delegate
                    {
                        window.BeginInvoke(new Action(delegate
                        {
                            try { Exercise(window, store); }
                            catch (Exception exception) { failed = exception; }
                            finally { window.ExitImmediately(); }
                        }));
                    };
                    Application.Run(window);
                }
                if (failed != null) throw new InvalidOperationException("native manager exercise failed", failed);
                Console.WriteLine("PASS native manager: date/time input and picker, task editor, views, desktop placement and undo, archive, preview navigation, filters, themes and motion");
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception.ToString());
                return 1;
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        private static void Exercise(MainWindow window, Store store)
        {
            var intro = window.Controls.OfType<StartupIntro>().SingleOrDefault();
            if (Motion.Enabled)
            {
                Check(intro != null && intro.Visible && intro.Bounds == window.ClientRectangle,
                    "logo covers the whole client on first show");
                var timeout = System.Diagnostics.Stopwatch.StartNew();
                while (!intro.IsDisposed && timeout.ElapsedMilliseconds < StartupIntro.Duration + 1800)
                {
                    Application.DoEvents();
                    Thread.Sleep(10);
                }
                Check(intro.IsDisposed, "logo completes without input");
            }
            Check(!window.Controls.OfType<StartupIntro>().Any(), "real dashboard replaces the startup screen");
            window.Hide();
            Call(window, "OpenCenter");
            Check(!window.Controls.OfType<StartupIntro>().Any(), "tray activation never replays startup");
            Console.WriteLine("PASS startup transition and tray activation");
            Check(Children(window).Any(c => c.Text == "任务总览"), "overview heading");
            Capture(window, "empty");
            WithEditor(() => FindButton(window, "＋  新建任务").PerformClick(), editor =>
            {
                CheckEditorFooter(editor, "确认创建");
                CaptureEditor(editor);
                Capture(editor, "editor");
                var type = Children(editor).OfType<ComboBox>().Single(c => c.AccessibleName == "任务类型");
                var period = Children(editor).OfType<ComboBox>().Single(c => c.AccessibleName == "周期频率");
                Check(!period.Visible, "one-off task skips recurrence fields");
                type.SelectedItem = "周期任务";
                Check(period.Visible && period.Enabled, "repeat options expand");
                var settle = System.Diagnostics.Stopwatch.StartNew();
                while (period.Parent.Height < Ui.Px(74) && settle.ElapsedMilliseconds < 700)
                {
                    Application.DoEvents();
                    Thread.Sleep(8);
                }
                Check(period.Parent.Height >= Ui.Px(74) - 1, "repeat options expand completely");
                type.SelectedItem = "普通截止任务";
                Check(!period.Visible, "collapsed options cannot receive input");
                var due = Children(editor).OfType<DateField>().Single(c => c.AccessibleName == "截止时间 *");
                DateTime original = due.Value;
                due.Input.Focus();
                due.Value = original.AddDays(-2);
                Check(Children(editor).Any(c => c.Text == "请检查起止时间"), "invalid range feedback");
                due.Value = original;
                NameInput(editor).Focus();
                Check(Children(editor).Any(c => c.Text.StartsWith("时长")), "live duration");
                CheckDatePicker(editor, due);
                editor.Size = editor.MinimumSize;
                Application.DoEvents();
                CheckEditorFooter(editor, "确认创建");
                CheckEditorScroll(editor);
                editor.AcceptButton.PerformClick();
                Check(Children(editor).Any(c => c.Text == "请输入任务名称。"), "empty name validation");
                NameInput(editor).Text = "验证 Windows 应用";
                due.Input.Text = "20261231185631";
                Children(editor).OfType<DateField>().First(c => c != due).Input.Text = "20261226091542";
                NameInput(editor).Focus();
                PressDialogKey(editor, Keys.Enter);
            });
            var task = store.Data.Tasks.Single();
            Check(task.Title == "验证 Windows 应用", "created task saved");
            var saved = new Store(store.DirectoryPath).Data.Tasks.Single();
            Check(saved.DueUtc.ToLocalTime() == new DateTime(2026, 12, 31, 18, 56, 31) &&
                saved.StartUtc.ToLocalTime() == new DateTime(2026, 12, 26, 9, 15, 42), "seconds survive save and reload");
            WithEditor(() => Call(window, "OpenTask", task.Id), editor =>
            {
                CheckEditorFooter(editor, "保存修改");
                NameInput(editor).Text = "更新 Windows 应用";
                editor.AcceptButton.PerformClick();
            });
            Check(store.Data.Tasks.Single().Title == "更新 Windows 应用", "edited task saved");
            WithEditor(() => Call(window, "OpenTask", task.Id), editor =>
            {
                NameInput(editor).Text = "此处修改将取消";
                PressDialogKey(editor, Keys.Escape);
            });
            Check(store.Data.Tasks.Single().Title == "更新 Windows 应用", "cancellation leaves task data intact");
            window.Width = window.MinimumSize.Width;
            Call(window, "Navigate", "tasks");
            var layout = Children(window).OfType<ViewSwitch>().Single(c => c.AccessibleName == "任务视图");
            Check(layout.AccessibleDescription == "列表、卡片、甘特图", "three views in all tasks");
            CheckFullyVisible(layout, window);
            CheckHit(layout);
            var taskRow = Children(window).OfType<TaskRow>().Single();
            int listHeight = taskRow.Height;
            int commits = 0;
            bool marked = false;
            taskRow.Selection += value => { marked = value; commits++; };
            Call(taskRow,"OnMouseDown",new MouseEventArgs(MouseButtons.Left,1,Ui.Px(22),listHeight/2,0));
            Check(commits==0,"press alone cannot change the task selection");
            Call(taskRow,"OnMouseUp",new MouseEventArgs(MouseButtons.Left,1,Ui.Px(70),listHeight/2,0));
            Check(commits==0,"leaving the check area cancels selection");
            ClickAt(taskRow,Ui.Px(22),listHeight/2);
            Check(marked && commits==1,"one click checks exactly once");
            Call(taskRow,"OnKeyDown",new KeyEventArgs(Keys.Space));
            Check(!marked && commits==2,"space reverses a pending check");
            Console.WriteLine("PASS task check, drag-out cancellation and keyboard reversal");
            Call(layout, "OnMouseWheel", new HandledMouseEventArgs(MouseButtons.None, 0, 0, 0, -120));
            Check(layout.Selected == 0, "scrolling does not change task views");
            Call(layout, "OnMouseClick", new MouseEventArgs(MouseButtons.Left, 1, layout.Width / 2, layout.Height / 2, 0));
            Check(Children(window).OfType<TaskRow>().Single().Height > listHeight, "one click selects cards");
            Capture(window, "tasks-compact-cards");
            Call(layout, "OnKeyDown", new KeyEventArgs(Keys.Left));
            Check(Children(window).OfType<TaskRow>().Single().Height == listHeight, "keyboard returns to list");
            CheckDesktopPlacement(window, store, task.Id);
            WithEditor(() => FindButton(window, "打开任务").PerformClick(), editor =>
                FindButton(editor, "标记完成").PerformClick());
            Call(window, "Navigate", "archive");
            Check(store.Data.Tasks.Single().CompletedUtc.HasValue, "archived completion");
            Check(Children(window).OfType<TaskRow>().Count() == 1, "archive displays task");
            Check(Children(window).Any(c => c.Text == "移至回收站") && !Children(window).Any(c => c.Text == "批量编辑"), "archive only offers reversible deletion");
            WithDialog<TaskViewer>(() => Call(window, "OpenTask", task.Id), detail =>
            {
                Check(Children(detail).OfType<Button>().Single().Text == "关闭", "archive only has a close button");
                Check(Children(detail).Any(c => c.Text == "更新 Windows 应用") && !Children(detail).OfType<TextBox>().Any(), "archive displays saved title without inputs");
                CheckFullyVisible((Button)detail.CancelButton, detail);
                Capture(detail, "archive");
                detail.CancelButton.PerformClick();
            });
            CheckCourses(window, store);
            Call(window, "Navigate", "notices");
            Check(Children(window).Any(c => c.Text == "没有符合条件的通知"), "notification empty state");
            Call(window, "Navigate", "settings");
            Check(Children(window).Any(c => c.Text == "创建 ZIP 备份"), "backup entry available");
            CheckInterfaceThemes(window, store);
            CheckPreferences(window, store);
            Check(new Store(store.DirectoryPath).Data.Tasks.Single(t => t.Id == task.Id).CompletedUtc.HasValue, "archive survives reopen");
            CheckOverview(window, store);
        }

        private static void SimulateCourseDrop(Control target, string path, bool valid)
        {
            var file = new DataObject(DataFormats.FileDrop, new[] { path });
            var e = new DragEventArgs(file, 0, 10, 10, DragDropEffects.Copy, DragDropEffects.None);
            Call(target, "OnDragEnter", e);
            Check(e.Effect == (valid ? DragDropEffects.Copy : DragDropEffects.None), "drop checks file type");
            if (valid) Call(target, "OnDragDrop", e);
            else Call(target, "OnDragLeave", EventArgs.Empty);
            Application.DoEvents();
        }

        private static void CheckCourses(MainWindow window, Store store)
        {
            window.Size = window.MinimumSize;
            var day = DateTime.Today;
            int before = store.Data.Tasks.Count;
            FindButton(window, "课程表").PerformClick();
            Check(Children(window).Any(c => c.Text == "导入课表"), "standalone timetable importer");
            CheckHit(FindButton(window, "添加课程"));
            CheckHit(FindButton(window, "导入课表"));
            CheckHit(FindButton(window, "课表设置"));
            var current = Children(window).OfType<WeekChoice>().Single();
            current.PerformClick();
            Check(current.Chosen, "current week button selected");
            Call(window, "ShiftWeek", -7);
            Check(!current.Chosen, "other week unselected");
            current.PerformClick();
            Check(current.Chosen, "return to this week");
            Capture(window, "courses-empty");
            WithDialog<SimpleDialog>(() => FindButton(window, "课表设置").PerformClick(), editor =>
            {
                var fields = Children(editor).OfType<TextBox>().Where(f => f.AccessibleName != null).ToDictionary(t => t.AccessibleName);
                fields["学期名称"].Text = "秋季学期";
                fields["第 1 节结束时间"].Text = "07:40";
                editor.AcceptButton.PerformClick();
                Check(editor.DialogResult == DialogResult.None && store.Data.Term.Name != "秋季学期", "invalid times rejected");
                fields = Children(editor).OfType<TextBox>().Where(f => f.AccessibleName != null).ToDictionary(t => t.AccessibleName);
                fields["第 1 节结束时间"].Text = "08:45";
                WithDialog<SimpleDialog>(() => Children(editor).OfType<Button>().Single(c => c.AccessibleName == "选择第 1 节开始时间").PerformClick(),
                    picker => {
                        Check(Children(picker).OfType<TimeWheels>().Any(), "time picker reused");
                        picker.AcceptButton.PerformClick();
                    }, editor);
                Children(editor).OfType<SafeNumber>().Single(c => c.AccessibleName == "每日节数").Value = 11;
                Children(editor).OfType<Button>().Single(c => c.AccessibleName == "下一组节次").PerformClick();
                Check(Children(editor).OfType<TextBox>().Any(t => t.AccessibleName == "第 11 节开始时间"), "configurable periods");
                Children(editor).OfType<Button>().Single(c => c.AccessibleName == "上一组节次").PerformClick();
                Capture(editor, "semester");
                editor.AcceptButton.PerformClick();
            });
            Check(store.Data.Term.Name == "秋季学期" && store.Data.Term.Periods.Count == 11, "term settings saved");
            var sheet = Path.Combine(store.DirectoryPath, "课程表.xlsx");
            CourseSheet.SaveTemplate(sheet);
            var dropZone = Children(window).Single(c => c.Name == "WeekBoard");
            SimulateCourseDrop(dropZone, Path.ChangeExtension(sheet, "txt"), false);
            WithDialog<SimpleDialog>(() => SimulateCourseDrop(dropZone, sheet, true), dialog =>
            {
                Check(Children(dialog).OfType<ListBox>().Single().Items.Count == 3, "drop opens a preview before import");
                dialog.CancelButton.PerformClick();
            });
            Check(store.Data.Courses.Count == 0, "cancelling file drop does not change the database");
            var invalid = Path.Combine(store.DirectoryPath, "时间有误.csv");
            File.WriteAllText(invalid, "课程名称,星期,上课时间,教学周\r\n摄影,1,09:00-10:40,1-12\r\n数学,2,08:00-07:40,1-16");
            WithDialog<SimpleDialog>(() => Call(window, "ImportCourses", invalid), dialog =>
            {
                var feedback = Children(dialog).Single(c => c.Text.Contains("课表第 3 行"));
                CheckFullyVisible(feedback, dialog);
                Check(!((Button)dialog.AcceptButton).Enabled && Children(dialog).OfType<ListBox>().Single().Items.Count == 0,
                    "invalid sheet does not allow a partial import");
                Capture(dialog, "course-import-error");
                SimulateCourseDrop(dialog, sheet, true);
                Check(Children(dialog).OfType<ListBox>().Single().Items.Count == 3 && ((Button)dialog.AcceptButton).Enabled && feedback.Text.Length == 0, "drop replaces an invalid file without stale errors");
                dialog.CancelButton.PerformClick();
            });
            Check(store.Data.Courses.Count == 0, "no records from rejected import");
            WithDialog<SimpleDialog>(() => Call(window, "ImportCourses", sheet), dialog =>
            {
                Check(Children(dialog).OfType<ListBox>().Single().Items.Count == 3, "course preview with three rows");
                var anchor = Children(dialog).OfType<Button>().Single(b => b.AccessibleName == "第一教学周周一");
                WithDialog<SimpleDialog>(() => anchor.PerformClick(), selection =>
                {
                    var grid = Children(selection).OfType<MonthGrid>().Single();
                    var key = new KeyEventArgs(Keys.Up);
                    Call(grid, "OnKeyDown", key);
                    Check(grid.AccessibleName.EndsWith(Course.DateKey(Course.Monday(day).AddDays(-7))), "previous teaching week");
                    FindButton(selection, "本周").PerformClick();
                    selection.AcceptButton.PerformClick();
                }, dialog);
                Check(anchor.Text == Course.DateKey(Course.Monday(day)), "teaching week selection");
                CheckFullyVisible((Button)dialog.AcceptButton, dialog);
                Capture(dialog, "course-import");
                dialog.AcceptButton.PerformClick();
            });
            Check(store.Data.Courses.Count == 3 && store.Data.Tasks.Count == before, "courses do not create tasks");
            WithDialog<SimpleDialog>(() => Call(window, "ImportCourses", sheet), dialog =>
            {
                Check(!((Button)dialog.AcceptButton).Enabled, "duplicates are not imported");
                dialog.CancelButton.PerformClick();
            });
            Call(window, "Navigate", "courses");
            WithDialog<SimpleDialog>(() => FindButton(window, "添加课程").PerformClick(), editor =>
            {
                var fields = Children(editor).OfType<TextBox>().Where(f => f.AccessibleName != null).ToDictionary(t => t.AccessibleName);
                fields["课程名称"].Text = "城市影像";
                Check(fields.Count == 4 && fields.Values.All(f => f.Parent is SurfacePanel), "rounded course fields only");
                fields["上课地点"].Text = "报告厅";
                fields["授课教师"].Text = "周老师";
                fields["教学区"].Text = "北区";
                FindButton(editor, "清空").PerformClick();
                editor.AcceptButton.PerformClick();
                Check(editor.DialogResult == DialogResult.None && store.Data.Courses.Count == 3, "requires teaching weeks");
                var buttons = Children(editor).OfType<WeekChoice>().ToArray();
                var places = buttons.Select(b => b.Bounds).ToArray();
                Check(buttons.Length == 16 && buttons.All(b => !b.Chosen), "individual teaching weeks");
                FindButton(editor, "双周").PerformClick();
                Check(buttons.All(b => b.Chosen == (b.Week % 2 == 0)), "even shortcut");
                FindButton(editor, "单周").PerformClick();
                buttons.Single(b => b.Week == 3).PerformClick();
                buttons.Single(b => b.Week == 4).PerformClick();
                var combos = Children(editor).OfType<ComboBox>().ToDictionary(c => c.AccessibleName);
                combos["星期"].SelectedIndex = (int)(day - Course.Monday(day)).TotalDays;
                combos["起始节次"].SelectedIndex = 2;
                Check(combos["结束节次"].SelectedIndex == 2, "end follows start");
                combos["结束节次"].SelectedIndex = 3;
                CheckFullyVisible((Button)editor.AcceptButton, editor);
                Capture(editor, "course-edit");
                Check(places.SequenceEqual(buttons.Select(b=>b.Bounds)), "week feedback preserves hit targets");
                editor.AcceptButton.PerformClick();
            });
            var saved = new Store(store.DirectoryPath).Data.Courses.Single(c => c.Name == "城市影像");
            Check(saved.Weeks.SequenceEqual(new[] {1,4,5,7,9,11,13,15}) && saved.StartMinute == 600 && saved.EndMinute == 700 && saved.Campus == "北区", "save semester and course time");
            Capture(window, "courses-small");
            WithDialog<SimpleDialog>(() => FindButton(window, "城市影像").PerformClick(), dialog =>
            {
                Check(Children(dialog).OfType<WeekChoice>().All(b => b.Chosen == saved.Weeks.Contains(b.Week)), "edit arbitrary weeks");
                Children(dialog).OfType<TextBox>().Single(c => c.AccessibleName == "上课地点").Text = "A201";
                dialog.AcceptButton.PerformClick();
            });
            Check(store.Data.Courses.Single(c => c.Id == saved.Id).Location == "A201", "edited course saved");
            var collision = saved.Clone();
            collision.Name = "另一门课";
            collision.StartPeriod = collision.EndPeriod = 0;
            collision.StartMinute = 592;
            collision.EndMinute = 702;
            collision.Id = Guid.NewGuid().ToString("N");
            store.Change(d => d.SaveCourse(collision));
            Call(window, "ShowWeek");
            var simultaneous = Children(window).OfType<ClassButton>().Where(b => b.AccessibleName.Contains("时间重叠")).ToList();
            Check(simultaneous.Count >= 2 && !simultaneous[0].Bounds.IntersectsWith(simultaneous[1].Bounds), "overlap has separate hit areas");
            Capture(window, "course-overlap");
            Call(window, "DeleteCourse", collision.Id);
            Check(!new Store(store.DirectoryPath).Data.Courses.Any(c => c.Id == collision.Id), "deleting a course persists");
            var open = new TaskItem { Title = "课程同期任务", StartUtc = day.ToUniversalTime(), DueUtc = day.AddHours(8).ToUniversalTime() };
            store.Change(d => d.Tasks.Add(open));
            FindButton(window, "日历").PerformClick();
            var board = Children(window).OfType<MonthBoard>().Single();
            var view = Children(window).OfType<ViewSwitch>().Single();
            CheckFullyVisible(board, window);
            CheckHit(FindButton(window, "添加课程"));
            CheckHit(FindButton(window, "新建任务"));
            CheckHit(view);
            Call(window, "ShowDate", day);
            Check(board.Entries(day).Any(e => e.Task != null) && board.Entries(day).Any(e => e.Class != null), "combined daily agenda");
            Check(board.Entries(day).All(e => e.Task == null || !e.Task.CompletedUtc.HasValue), "archive excluded");
            Capture(window, "calendar-small");
            view.Choose(1);
            Check(board.Entries(day).Count == 1 && board.Entries(day).Single().Task.Id == open.Id, "calendar tasks only");
            view.Choose(2);
            Check(board.Entries(day).All(e => e.Class != null) && board.Entries(day).Count >= 1, "calendar courses only");
            view.Choose(0);
            Call(board, "OnKeyDown", new KeyEventArgs(Keys.PageUp));
            Check(board.AccessibleName.Contains(Course.DateKey(day.AddMonths(-1))), "previous month");
            FindButton(window, "今天").PerformClick();
            Check(board.AccessibleName.Contains(Course.DateKey(day)), "jump back to today");
            store.Change(d => { d.Courses.Clear(); d.Tasks.RemoveAll(t => t.Id == open.Id); });
            TestPetOperations(window,store);
            Console.WriteLine("PASS archive viewer, file drop, import validation, overlap, course CRUD, date navigation and combined filters");
        }

        private static void TestPetOperations(MainWindow window, Store store)
        {
            var now = DateTime.UtcNow;
            var task = new TaskItem { Title = "气泡任务测试", Priority = 0, DueUtc = now.AddMinutes(10), Desktop = false };
            var lesson = new Course { Name = "桌宠课程", FirstMonday = Course.DateKey(Course.Monday(now.ToLocalTime().Date.AddDays(1))),
                Weeks = new List<int> { 1 }, Weekday = ((int)now.ToLocalTime().Date.AddDays(1).DayOfWeek + 6)%7+1, StartMinute = 480, EndMinute = 575 };
            var inbox = (PetInbox)typeof(MainWindow).GetField("inbox", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(window);
            var notice = new Notice { Id = Guid.NewGuid().ToString(), TaskId = task.Id, AtUtc = now, Kind = "reminder", Text = task.Title };
            var classNotice = new Notice { Id = Guid.NewGuid().ToString(), CourseId = lesson.Id, AtUtc = now, Kind = "course",
                CourseStartUtc = now.ToLocalTime().Date.AddDays(1).AddHours(8).ToUniversalTime(), Text = lesson.Name };
            store.Change(d => { d.Tasks.Add(task); d.Courses.Add(lesson); d.Notices.Add(notice); d.Notices.Add(classNotice); });
            window.AllowPetPreview = true;
            Call(window,"Navigate","settings");
            FindButton(window,"预览叶子").PerformClick();
            var cat = (DesktopCat)typeof(MainWindow).GetField("companion",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(window);
            Check(cat != null && cat.CanNotify(), "preview cat is ready for integration test");
            if (Motion.Enabled)
            {
                Call(window,"BuildTray");
                var tray = (ContextMenuStrip)typeof(MainWindow).GetField("trayMenu",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(window);
                var more = tray.Items.OfType<ToolStripMenuItem>().Single(entry => entry.Text == "更多操作");
                var play = more.DropDownItems.OfType<ToolStripMenuItem>().Single(entry => entry.Text == "和叶子玩");
                var actions = play.DropDownItems.OfType<ToolStripMenuItem>().ToArray();
                Check(actions.Length == 12, "play menu includes all activities");
                foreach (var item in actions)
                {
                    item.PerformClick();
                    Check(CatActivities.Name(cat.Pose) == item.Text,"menu triggers " + item.Text);
                }
                var portrait = Children(window).OfType<CatPortrait>().Single();
                Check(portrait.Actions.Items.OfType<ToolStripMenuItem>().Select(i => i.Text)
                    .SequenceEqual(actions.Select(i => i.Text)), "settings portrait shares all actions");
                Console.WriteLine("PASS all 12 desktop activities and settings preview menu");
            }
            Call(window,"Deliver",new List<Notice> {notice,classNotice});
            Check(inbox.Count == 2 && cat.ActiveNotice == inbox.Current && !cat.BubbleBounds.IsEmpty, "pet takes task and class");
            Call(window,"CatAction",inbox.Current,PetAction.Snooze);
            Check(store.Data.Snoozed.Any(n => n.TaskId == task.Id && n.AtUtc > now.AddMinutes(4.9)) && inbox.Current.Lesson,"snooze and advance");
            WithDialog<SimpleDialog>(() => Call(window,"CatAction",inbox.Current,PetAction.Details), editor =>
            {
                Check(Children(editor).OfType<TextBox>().Any(f => f.Text == lesson.Name),"bubble opens original course");
                editor.CancelButton.PerformClick();
            });
            var postponed = store.Tick(now.AddMinutes(5.2)).First(n => n.TaskId == task.Id);
            Call(window,"Deliver",new List<Notice> {postponed});
            Check(inbox.Current != null && inbox.Current.Source.Id == postponed.Id,"snoozed task reenters pet queue");
            Call(window,"CatAction",inbox.Current,PetAction.Complete);
            Check(store.Data.Tasks.Single(t => t.Id == task.Id).CompletedUtc.HasValue && inbox.Count == 0 &&
                store.Data.Notices.Single(n => n.Id == postponed.Id).Read,"pet archives the task and acknowledges the message");
            store.Change(d => { d.Courses.RemoveAll(c => c.Id == lesson.Id); d.Notices.RemoveAll(n => n.CourseId == lesson.Id || n.TaskId == task.Id); });
            Check(cat.Pose == CatPose.Celebrate, "successful completion reaches cat");
            Call(window, "BuildTray");
            var menu = (ContextMenuStrip)typeof(MainWindow).GetField("trayMenu",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(window);
            var roots = menu.Items.OfType<ToolStripMenuItem>().ToArray();
            Check(roots.Select(i=>i.Text).SequenceEqual(new[]{"任务中心","新建任务","近期安排","更多操作","退出未央"}),"compact tray menu");
            foreach (string label in new[] {"课程表","近期任务","设置","隐藏叶子"})
                Check(roots.Where(i=>i.HasDropDownItems).SelectMany(i=>i.DropDownItems.Cast<ToolStripItem>())
                    .Any(i=>i.Text==label),"tray submenu " + label);
            window.AllowPetPreview = false;
            Call(window,"SyncCompanion",DateTime.UtcNow);
            Check(cat.IsDisposed, "pet preview disposes its window and timer");
            Console.WriteLine("PASS pet to store and course editor, snooze, complete and compact menu");
        }

        private static void CheckDatePicker(TaskEditor editor, DateField due)
        {
            var start = Children(editor).OfType<DateField>().Single(c => c != due);
            var panel = Children(editor).OfType<DateTimePanel>().Single();
            var calendar = Children(panel).OfType<MonthGrid>().Single();
            var clock = Children(panel).OfType<TimeWheels>().Single();
            NameInput(editor).Text = "准备月末汇报";
            start.Input.Text = "2026-12-26 09:15:42";
            due.Input.Focus();
            due.Input.Text = "2026-02-29 18:56";
            editor.AcceptButton.PerformClick();
            Check(editor.DialogResult == DialogResult.None && due.Input.Focused &&
                Children(editor).Any(c => c.Text.Contains("有效的截止时间")), "invalid input blocks saving");
            due.Input.Text = "20261231185631";
            PressDialogKey(editor, Keys.Enter);
            Check(due.Input.Text == "2026-12-31 18:56:31" && editor.DialogResult == DialogResult.None, "one-pass date entry");
            var f4 = Message.Create(due.Input.Handle, 0x100, (IntPtr)Keys.F4, IntPtr.Zero);
            Check(due.Input.PreProcessMessage(ref f4), "F4 opens picker from text input");
            Check(panel.Visible && due.Expanded && !start.Expanded, "open inline picker");
            CheckFullyVisible(clock, editor);
            clock.Focus();
            Capture(editor, "picker");
            Capture(panel, "picker-panel");
            CaptureDateFields(editor, "datetime-dark");
            var before = due.Value;
            var wheel = new HandledMouseEventArgs(MouseButtons.None, 0, clock.Width / 2, Ui.Px(112), -120);
            Call(clock, "OnMouseWheel", wheel);
            Check(wheel.Handled && due.Value == before, "hover over time never edits it");
            ClickAt(clock, clock.Width / 2, Ui.Px(123));
            ClickAt(clock, clock.Width / 2, Ui.Px(16));
            Call(clock, "OnMouseWheel", wheel);
            Check(wheel.Handled && due.Value == before.AddMinutes(1), "scroll only an actively selected time wheel");
            ClickAt(clock, clock.Width * 5 / 6, Ui.Px(123));
            Check(clock.InGrid, "center opens direct seconds grid");
            Capture(panel, "picker-grid");
            ClickAt(clock, clock.Width * 11 / 12, clock.Height - Ui.Px(10));
            Check(!clock.InGrid && due.Value.Second == 59, "pick exact second");
            Call(clock, "OnKeyDown", new KeyEventArgs(Keys.Down));
            Check(due.Value.Second == 0 && due.Value.Minute == 57, "seconds wrap without changing minute");
            int x = clock.Width / 6;
            Call(clock, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, x, Ui.Px(120), 0));
            Call(clock, "OnMouseMove", new MouseEventArgs(MouseButtons.Left, 0, x, Ui.Px(52), 0));
            Call(clock, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, x, Ui.Px(52), 0));
            Check(due.Value.Hour == 20, "drag two hours");
            ClickAt(calendar, calendar.Width - Ui.Px(16), Ui.Px(16));
            Check(due.Value.Day == 31, "browsing months does not edit the date");
            ClickAt(calendar, calendar.Width * 9 / 14, Ui.Px(81));
            Check(due.Value == new DateTime(2027, 1, 1, 20, 57, 0), "next month selection keeps time");
            ClickAt(calendar, calendar.Width / 2, Ui.Px(15));
            ClickAt(calendar, calendar.Width - Ui.Px(16), Ui.Px(16));
            ClickAt(calendar, calendar.Width / 2, Ui.Px(60));
            ClickAt(calendar, calendar.Width * 3 / 14, Ui.Px(205));
            Check(due.Value == new DateTime(2028, 2, 29, 20, 57, 0), "month chooser and leap day");
            PressDialogKey(editor, Keys.Escape);
            Check(!panel.Visible && due.Value == before && editor.DialogResult == DialogResult.None, "Escape rolls back only the picker");
            due.Toggle.PerformClick();
            FindButton(panel, "秒归零").PerformClick();
            Check(due.Value == before.AddSeconds(-31), "zero seconds without changing hours or minutes");
            FindButton(panel, "撤销选择").PerformClick();
            Check(!panel.Visible && due.Value == before && due.Input.SelectedText == due.Input.Text, "restore and select whole date");
            due.Input.SelectedText = "1856";
            PressDialogKey(editor, Keys.Enter);
            Check(due.Value == before.AddSeconds(-31), "edit just time");
            start.Toggle.PerformClick();
            FindButton(panel, "09:00").PerformClick();
            Check(start.Value == new DateTime(2026, 12, 26, 9, 0, 0), "preset applies to start");
            Check(FindButton(panel,"09:00").AccessibleDescription=="已选中","time shortcut reflects selected value");
            due.Toggle.PerformClick();
            FindButton(panel, "明天").PerformClick();
            Check(due.Value == DateTime.Today.AddDays(1).AddHours(18).AddMinutes(56), "switch fields and keep time");
            Check(FindButton(panel,"明天").AccessibleDescription=="已选中" &&
                FindButton(panel,"09:00").AccessibleDescription=="未选中","date shortcuts follow the active field");
            FindButton(panel, "确定").PerformClick();
            Check(!panel.Visible && editor.DialogResult == DialogResult.None, "picker accept is separate from task save");
            NameInput(editor).Clear();
            Console.WriteLine("PASS inline calendar, keyboard, direct time selection, wheel, drag, cancellation and validation");
        }

        private static void ClickAt(Control control, int x, int y)
        {
            var click = new MouseEventArgs(MouseButtons.Left, 1, x, y, 0);
            Call(control, "OnMouseDown", click);
            Call(control, "OnMouseUp", click);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint="GetWindowLongW")]
        private static extern int WindowStyle(IntPtr handle, int index);

        private static void CheckCatEntrance(Store store)
        {
            var work = Screen.PrimaryScreen.WorkingArea;
            var saved = new Point(work.Right-395,work.Bottom-358);
            store.Data.PetX = saved.X;
            store.Data.PetY = saved.Y;
            store.Data.PetMotion = store.Data.PetVisible = true;
            store.Data.ReduceMotion = false;
            using (var activation = new EventWaitHandle(false, EventResetMode.AutoReset))
            using (var window = new MainWindow(store,activation,true,true))
            {
                if (!Motion.Enabled) { Console.WriteLine("SKIP cat entrance (system animations off)"); return; }
                window.AllowPetPreview = true;
                window.ShowInTaskbar = false;
                window.Opacity = 0;
                DesktopCat cat = null;
                bool concealed = false, inSlot = false, traveled = false;
                int saves = 0;
                window.Shown += delegate
                {
                    cat = (DesktopCat)typeof(MainWindow).GetField("companion", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(window);
                    concealed = cat != null && cat.WaitingForIntro && !cat.Visible && !cat.Playing;
                    if (cat != null) cat.PositionSaved += p => saves++;
                };
                window.Show();
                var timer = System.Diagnostics.Stopwatch.StartNew();
                while (timer.ElapsedMilliseconds < 6500 && (cat==null || cat.WaitingForIntro))
                {
                    Application.DoEvents();
                    Thread.Sleep(8);
                }
                var slot = window.CatLaunchSlot();
                inSlot = cat!=null && cat.Visible && cat.InSidebar && !cat.Entering && slot.Contains(cat.Bounds);
                Check(concealed && inSlot && cat.Position==saved, "startup keeps the cat perched above settings");
                Check(window.Text=="未央" && cat.Text=="未央 · 叶子", "window and pet names");
                Call(window,"ShowIntro");
                Check(cat.WaitingForIntro && !cat.Visible, "replay conceals the same pet");
                var replay = window.Controls.OfType<StartupIntro>().Single();
                var route = (CatEntrance)typeof(StartupIntro).GetField("jump", BindingFlags.Instance|BindingFlags.NonPublic)
                    .GetValue(replay);
                Check(route!=null && !route.Walking && !route.ScreenBody(0).IntersectsWith(window.RectangleToClient(slot)) &&
                    window.RectangleToScreen(route.ScreenBody(route.Duration))==cat.Bounds, "intro route meets the live pet exactly");
                Call(window,"ProcessCmdKey",new Message(),Keys.Escape);
                Check(cat.Visible && cat.InSidebar && !cat.Entering && slot.Contains(cat.Bounds), "skip intro still returns to sidebar");
                store.Data.PetMotion=false;
                Call(window,"SyncCompanion",DateTime.UtcNow);
                Call(window,"ShowIntro");
                var still = window.Controls.OfType<StartupIntro>().Single();
                Check(still.Milliseconds < replay.Milliseconds, "pet motion off skips the jump");
                Call(window,"ProcessCmdKey",new Message(),Keys.Escape);
                Check(!cat.Playing && cat.Visible && cat.InSidebar && slot.Contains(cat.Bounds), "static Yezi stays at the perch");
                store.Data.PetMotion=true;
                Call(window,"SyncCompanion",DateTime.UtcNow);
                window.Close();
                Check(!window.Visible && cat.Entering && !cat.InSidebar, "close to tray launches the cat");
                timer.Restart();
                while (cat.Entering && timer.ElapsedMilliseconds < 4500)
                {
                    if (cat.Entering)
                    {
                        Check(cat.TopMost && cat.Position == saved && (WindowStyle(cat.Handle,-20) & 32) != 0,
                            "airborne cat passes through clicks without writing intermediate coordinates");
                        if (cat.Left>slot.Right && cat.Location!=saved) traveled = true;
                    }
                    Application.DoEvents();
                    Thread.Sleep(8);
                }
                Check(traveled && !cat.Entering && cat.CanNotify() && !cat.TopMost && (WindowStyle(cat.Handle,-20) & 32)==0 &&
                    cat.Location==saved && saves==0, "landing restores desktop interaction at saved coordinates");
                Call(window,"OpenCenter");
                Check(cat.InSidebar && cat.Entering && cat.Position==saved, "reopen starts the return from the desktop");
                timer.Restart();
                while (cat.Entering && timer.ElapsedMilliseconds < 4500)
                {
                    Application.DoEvents();
                    Thread.Sleep(8);
                }
                Check(cat.InSidebar && window.CatLaunchSlot().Contains(cat.Bounds), "reopen restores the perch");
                window.Close();
                Call(window,"OpenCenter");
                Check(window.Visible && cat.InSidebar && cat.Position==saved,
                    "reopening cancels the fold and returns the same cat");
                window.ExitImmediately();
            }
            Console.WriteLine("PASS pet perch, portal close, desktop landing, input pass-through and reopen");
        }

        private static void CheckIntroControls(Store store)
        {
            using (var activation = new EventWaitHandle(false, EventResetMode.AutoReset))
            {
                foreach (string mode in new[] { "click", "escape", "hide", "preview", "tray", "hiddenPet", "reduce" })
                {
                    store.Data.ReduceMotion = mode == "reduce";
                    store.Data.PetVisible = mode != "hiddenPet";
                    using (var window = new MainWindow(store, activation, true, true))
                    {
                        window.ShowInTaskbar = false;
                        window.Opacity = 0;
                        window.SkipStartup = mode == "preview";
                        window.StartInTray = mode == "tray";
                        window.AllowPetPreview = mode == "hiddenPet";
                        bool skip = Motion.Enabled && (mode == "click" || mode == "escape" || mode == "hide" || mode == "hiddenPet");
                        StartupIntro intro = null;
                        // Act as soon as playback begins. Draining every pending paint first
                        // can run the entire animation on high-resolution displays.
                        if (skip) window.Shown += delegate
                        {
                            intro = window.Controls.OfType<StartupIntro>().SingleOrDefault();
                            if (intro == null) return;
                            if (mode == "hiddenPet")
                            {
                                Check(intro.Milliseconds == 1950 && typeof(MainWindow)
                                    .GetField("companion", BindingFlags.NonPublic|BindingFlags.Instance).GetValue(window)==null,
                                    "hidden Yezi has no actor or delayed jump");
                                Call(window, "ProcessCmdKey", new Message(), Keys.Escape);
                            }
                            if (mode == "click") Call(intro, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, 20, 20, 0));
                            if (mode == "escape") Call(window, "ProcessCmdKey", new Message(), Keys.Escape);
                            if (mode == "hide") window.Hide();
                        };
                        window.Show();
                        Application.DoEvents();
                        if (skip) Check(intro != null && intro.IsDisposed, "dismiss startup via " + mode);
                        Check(!window.Controls.OfType<StartupIntro>().Any(), "no startup overlay after " + mode);
                        if (mode == "tray") Check(!window.Visible, "background startup stays hidden");
                        Call(window, "OpenCenter");
                        Check(Children(window).Any(c => c.Text == "任务总览" && c.Visible), "dashboard ready after " + mode);
                        window.ExitImmediately();
                    }
                }
                store.Data.ReduceMotion = false;
            }
            Console.WriteLine("PASS click, Esc, hide, preview, background, hidden pet and reduced-motion launches");
        }

        private static void CheckPreferences(MainWindow window, Store store)
        {
            var host = (Panel)Children(window).Single(c => c.Name == "SettingsScroll");
            Check(Children(host).Any(c => c.Text.Contains("关于未央") && c.Text.Contains("nondara")) &&
                Children(host).Any(c => c.Text == "作者  " + Brand.Author) &&
                Children(host).Any(c => c.Text == "版本  " + Brand.Version), "about shows author and release version");
            var location = Children(host).Single(c => c.Text == "数据位置  " + store.DirectoryPath);
            Check(store.DirectoryPath.EndsWith(@"\nondara") && Children(host).Any(c =>
                c.Text == "备份位置  ·  " + Path.Combine(store.DirectoryPath, "Backups")), "migrated data and backup locations");
            Capture(location.Parent, "about-migrated");
            Console.WriteLine("PASS settings display migrated data and backup locations, publisher and release version");
            Check(!Children(window).Any(c => c.Text == "工作台" || c.Text == "历史记录" || c.Text == "本机工作区"), "flat navigation");
            Func<string, SwitchBox> toggle = label => Children(host).OfType<SwitchBox>().Single(b => b.Text == label);
            Func<string, ComboBox> pick = label => Children(host).OfType<ComboBox>().Single(c => c.AccessibleName == label);
            var petEnabled = toggle("显示叶子");
            var lockAt = toggle("锁定位置");
            var anim = toggle("叶子动画");
            var activityChoice = pick("活跃度");
            var channel = pick("消息通知渠道");
            Check(channel.Items.Cast<string>().SequenceEqual(new[]{"叶子提醒","系统通知","叶子和系统通知"}),
                "notification channels name Yezi");
            var dial = pick("表盘动画");
            host.ScrollControlIntoView(petEnabled);
            Capture(petEnabled.Parent,"pet-settings");
            var tryAction = FindButton(window,"动作预览");
            if (Motion.Enabled)
            {
                var portrait = Children(host).OfType<CatPortrait>().Single();
                tryAction.PerformClick();
                Application.DoEvents();
                var options = portrait.Actions;
                Check(options.Visible && options.Items.OfType<ToolStripMenuItem>().All(i => i.Image != null),
                    "illustrated action previews open from settings");
                Capture(options,"pet-actions");
                options.Items[0].PerformClick();
                options.Close();
                var playing = (KittenStrip)typeof(CatPortrait).GetField("strip",BindingFlags.NonPublic|BindingFlags.Instance)
                    .GetValue(portrait);
                var feeding = KittenStrip.Action(CatPose.Treat,CatActivities.Seconds(CatPose.Treat));
                Check(playing != null && playing.Count == feeding.Count && playing.At(3).Id == feeding.At(3).Id,
                    "settings plays a local feeding preview");
                Console.WriteLine("PASS illustrated action picker and local preview");
            }
            lockAt.Checked = true;
            activityChoice.SelectedIndex = 2;
            channel.SelectedIndex = 2;
            dial.SelectedIndex = 0;
            var savedPet = new Store(store.DirectoryPath).Data;
            Check(savedPet.PetActivity == 2 && savedPet.PetLocked && savedPet.VisualChannel == "both" &&
                savedPet.DialMotion == 0,"pet settings persist");
            anim.Checked = false;
            Check(!activityChoice.Enabled && !tryAction.Enabled && !store.Data.PetMotion, "animation off suspends activity settings");
            petEnabled.Checked = false;
            Check(!lockAt.Enabled && !store.Data.WantsPet(), "hide pet and disable position switch");
            petEnabled.Checked = true;
            anim.Checked = true;
            lockAt.Checked = false;
            activityChoice.SelectedIndex = 1;
            channel.SelectedIndex = 0;
            dial.SelectedIndex = 1;
            var auto = toggle("每天自动生成本地备份");
            var ask = toggle("退出时询问是否备份");
            Check(!auto.Checked && !ask.Enabled,"no backup questions by default");
            auto.Checked = true;
            ask.Checked = true;
            Check(store.Data.AskOnExit(),"confirmation requires both switches");
            auto.Checked = false;
            Check(!ask.Enabled && !store.Data.AskOnExit(),"disable backup overrides remembered confirmation");
            host.AutoScrollPosition = Point.Empty;
            var opacity = Children(host).OfType<PercentSlider>().Single(c => c.AccessibleName == "组件背景不透明度");
            Call(opacity, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, Ui.Px(12), 1, 0));
            Check(opacity.Value == 0 && store.Data.WidgetOpacity == 60, "opacity thumb is staged during drag");
            Call(opacity, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, opacity.Width / 2, 1, 0));
            Check(store.Data.WidgetOpacity == 50, "opacity commits on release");
            Call(opacity, "OnMouseWheel", new HandledMouseEventArgs(MouseButtons.None, 0, 0, 0, -120));
            Check(opacity.Value == 50 && host.AutoScrollPosition.Y < 0, "slider ignores wheel");
            store.Change(d => d.WidgetOpacity = 60);
            host.ScrollControlIntoView(FindButton(window, "编辑 P5"));
            int top = host.AutoScrollPosition.Y;
            var originalPreset = store.Data.Preset(5).Clone();
            var switchP5 = Children(host).OfType<SwitchBox>().Single(c => c.AccessibleName == "P5 启用提醒");
            var methodP5 = Children(host).OfType<ComboBox>().Single(c => c.AccessibleName == "P5 提醒方式");
            Check(!Children(host).Any(c => c.Text.Contains("逾期不重复")), "settings omit summary labels");
            switchP5.Checked = false;
            Check(!methodP5.Enabled && !store.Data.Preset(5).Enabled, "inline reminder on/off");
            switchP5.Checked = true;
            methodP5.SelectedIndex = 2;
            Check(new Store(store.DirectoryPath).Data.Preset(5).Method == "sound", "inline method persists");
            methodP5.SelectedIndex = 0;
            WithDialog<SimpleDialog>(() => FindButton(window, "编辑 P5").PerformClick(), dialog =>
            {
                var active = Children(dialog).OfType<SwitchBox>().Single(c => c.Text == "启用提醒");
                var point = new Point(active.Left + Ui.Px(18), active.Top + active.Height / 2);
                Check(active.Visible && active.Checked && dialog.GetChildAtPoint(point) == active, "preset switch is unobstructed");
                Call(active, "OnClick", EventArgs.Empty);
                Check(!active.Checked && !FindButton(dialog, "添加").Enabled, "disable preset from the dialog");
                dialog.AcceptButton.PerformClick();
            });
            Check(!new Store(store.DirectoryPath).Data.Preset(5).Enabled, "disabled preset persisted");
            WithDialog<SimpleDialog>(() => FindButton(window, "编辑 P5").PerformClick(), dialog =>
            {
                var active = Children(dialog).OfType<SwitchBox>().Single(c => c.Text == "启用提醒");
                Check(!active.Checked, "reopened preset remains disabled");
                Call(active, "OnClick", EventArgs.Empty);
                var method = Children(dialog).OfType<ComboBox>().Single(c => c.AccessibleName == "提醒方式");
                Check(active.Checked && method.Enabled, "re-enable preset for editing");
                method.SelectedIndex = 3;
                FindButton(dialog, "添加").PerformClick();
                var policy = Children(dialog).OfType<ComboBox>().Single(c => c.AccessibleName == "逾期后");
                policy.SelectedIndex = 1;
                Children(dialog).OfType<NumericUpDown>().Single(c => c.AccessibleName == "逾期间隔小时").Value = 3;
                Capture(dialog, "edit-preset");
                dialog.AcceptButton.PerformClick();
            });
            var preset = new Store(store.DirectoryPath).Data.Preset(5);
            Check(preset.Enabled && preset.Rules.Count == 2 && preset.Method == "both" && preset.IntervalHours == 3 && preset.Overdue == "repeat",
                "edit priority preset and persist");
            host = (Panel)Children(window).Single(c => c.Name == "SettingsScroll");
            Check(Math.Abs(host.AutoScrollPosition.Y - top) <= 2, "preset edit keeps scroll, expected " + top + ", got " + host.AutoScrollPosition.Y);
            foreach (string name in new[] { "设计组", "校对", "评审" })
            {
                string action = name == "设计组" ? "新增分类" : "新增标签";
                WithDialog<SimpleDialog>(() => FindButton(window, action).PerformClick(), dialog =>
                {
                    Children(dialog).OfType<TextBox>().Single().Text = name;
                    dialog.AcceptButton.PerformClick();
                });
            }
            host = (Panel)Children(window).Single(c => c.Name == "SettingsScroll");
            host.ScrollControlIntoView(FindButton(window, "新增标签"));
            Capture(window, "catalog");
            WithEditor(() => Call(window, "AddTask"), editor =>
            {
                NameInput(editor).Text = "样稿校对";
                var controls = Children(editor).ToList();
                Check(!controls.Any(c => c.Text.StartsWith("关联链接") || c.Text.StartsWith("子任务") || c.Text == "任务备注"), "retired fields hidden");
                controls.OfType<TextBox>().Single(c => c.AccessibleName == "任务简介").Text = "新的简介";
                var level = controls.OfType<ComboBox>().Single(c => c.AccessibleName == "优先级");
                var category = controls.OfType<ComboBox>().Single(c => c.AccessibleName == "任务分类");
                var body = (Panel)controls.Single(c => c.Name == "TaskEditorBody");
                level.SelectedIndex = 5;
                category.SelectedItem = "设计组";
                var priorBounds = level.Bounds;
                level.DroppedDown = true;
                Application.DoEvents();
                Check(level.DroppedDown && level.SelectedIndex == 5,"opening a picker leaves its value intact");
                level.DroppedDown = false;
                level.SelectedIndex = 3;
                level.SelectedIndex = 5;
                Check(level.Bounds==priorBounds && level.DropDownWidth>=level.Width,"rapid selection preserves the input bounds");
                Console.WriteLine("PASS native choice flyout and rapid reselection");
                Call(level, "OnMouseWheel", new HandledMouseEventArgs(MouseButtons.None, 0, 0, 0, 120));
                Check(level.SelectedIndex == 5 && category.DropDownStyle == ComboBoxStyle.DropDownList, "priority wheel guard and category selection");
                WithDialog<SimpleDialog>(() => FindButton(editor, "选择标签").PerformClick(), dialog =>
                {
                    var list = Children(dialog).OfType<CheckedListBox>().Single();
                    list.SetItemChecked(list.Items.IndexOf("校对"), true);
                    list.SetItemChecked(list.Items.IndexOf("评审"), true);
                    Check(list is ChoiceList && list.CheckedItems.Cast<string>().Contains("评审"),"tag updates before animation ends");
                    Capture(dialog,"tag-choice");
                    dialog.AcceptButton.PerformClick();
                });
                Check(!controls.Any(c => c.Name == "TaskReminderSummary"), "no duplicate reminder description");
                var presetChoice = controls.OfType<ComboBox>().Single(c => c.AccessibleName == "提醒规则");
                Check(presetChoice.Text.Contains("P5"), "priority preset identified without repeating the settings");
                body.ScrollControlIntoView(controls.Single(c => c.Text == "免打扰期间仍提醒"));
                Capture(editor, "editor-options");
                editor.AcceptButton.PerformClick();
            });
            var saved = new Store(store.DirectoryPath).Data.Tasks.Single(t => t.Title == "样稿校对");
            Check(saved.Reminders == null && saved.Priority == 5 && saved.Category == "设计组" && saved.Notes == "新的简介" &&
                saved.Tags == "校对,评审", "P5 inheritance and multi-select tags saved");
            store.Change(d =>
            {
                var item = d.Tasks.Single(t => t.Id == saved.Id);
                item.Links = "saved-link";
                item.Subtasks = "saved-subtasks";
            });
            WithEditor(() => Call(window, "OpenTask", saved.Id), editor =>
            {
                WithDialog<SimpleDialog>(() => FindButton(editor, "调整此任务的提醒").PerformClick(), dialog =>
                {
                    Children(dialog).OfType<ComboBox>().Single(c => c.AccessibleName == "提醒方式").SelectedIndex = 0;
                    FindButton(dialog, "移除").PerformClick();
                    dialog.AcceptButton.PerformClick();
                });
                editor.AcceptButton.PerformClick();
            });
            var data = new Store(store.DirectoryPath).Data;
            saved = data.Tasks.Single(t => t.Id == saved.Id);
            Check(saved.Links == "saved-link" && saved.Subtasks == "saved-subtasks" && saved.Reminders.Count == 1 &&
                data.PlanFor(saved).Method == "center" && data.Preset(5).Rules.Count == 2, "custom override leaves preset and legacy fields intact");
            store.Change(d =>
            {
                d.Tasks.RemoveAll(t => t.Id == saved.Id);
                d.ReminderPresets[5] = originalPreset;
            });
            Call(window, "Navigate", "settings");
            ((Panel)Children(window).Single(c => c.Name == "SettingsScroll")).AutoScrollPosition = Point.Empty;
            Console.WriteLine("PASS settings, wheel guards, preset editing, catalog, multi-select, per-task override, historical data");
        }

        private static void CheckOverview(MainWindow window, Store store)
        {
            var reduce = Children(window).OfType<CheckBox>().Single(c => c.Text == "减少动画");
            var replay = FindButton(window, "重播启动动画");
            CheckFullyVisible(replay, window);
            if (Motion.Enabled)
            {
                replay.PerformClick();
                var intro = window.Controls.OfType<StartupIntro>().Single();
                Check(intro.Visible && intro.Bounds == window.ClientRectangle, "settings can replay startup");
                Call(window, "ProcessCmdKey", new Message(), Keys.Escape);
                Check(!replay.IsDisposed && replay.Visible && intro.IsDisposed, "return to settings after replay");
            }
            reduce.Checked = true;
            Check(!replay.Enabled, "replay respects reduced motion");
            bool intermediate = false;
            Motion progress = null;
            progress = new Motion(window, 0, delegate
            {
                if (progress.Value > 0 && progress.Value < 1) intermediate = true;
            });
            progress.To(1);
            Check(progress.Value == 1 && new Store(store.DirectoryPath).Data.ReduceMotion, "reduced motion applies immediately and persists");
            using (var on = new SwitchBox("课前提醒",false))
            using (var select = new ViewSwitch("任务视图",new[] {"列表","卡片"},0,delegate {}))
            using (var pick = new WeekChoice(4))
            {
                on.Checked=true;
                select.Choose(1);
                pick.SetChosen(true,125);
                Func<Control,string,float> position = (c,name) => ((Motion)c.GetType()
                    .GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(c)).Value;
                Check(position(on,"slide")==1 && position(select,"slide")==1 && position(pick,"selection")==1,
                    "all switches and staggered selections settle immediately in reduced motion");
                Console.WriteLine("PASS instant control feedback with motion disabled");
            }
            reduce.Checked = false;
            Check(replay.Enabled == Motion.Enabled, "replay tracks animation preference");
            progress.To(0, 600);
            if (progress.Value > 0)
            {
                var elapsed = System.Diagnostics.Stopwatch.StartNew();
                while (progress.Value > 0 && elapsed.ElapsedMilliseconds < 2500)
                {
                    Application.DoEvents();
                    Thread.Sleep(6);
                }
                Check(intermediate, "motion interpolates between frames");
                Check(progress.Value == 0, "motion finishes at its exact target");
                Console.WriteLine("PASS animated transition and reduced-motion override");
            }
            else Console.WriteLine("SKIP timed transition when Windows animation is disabled");
            DemoData.Seed(store, false);
            DemoData.SeedCourses(store);
            Call(window, "SetFlash", "", false, false);
            window.Size = window.MinimumSize;
            Call(window, "Navigate", "home");
            var preview = Children(window).OfType<PreviewCard>().Single();
            var next = Children(window).OfType<Button>().Single(b => b.AccessibleName == "预览下一个任务");
            var previous = Children(window).OfType<Button>().Single(b => b.AccessibleName == "预览上一个任务");
            CheckFullyVisible(preview, window);
            Check(!Children(window).OfType<Button>().Any(b => b.Text == "桌面组件"), "desktop controls live only in settings");
            CheckFullyVisible(FindButton(window, "设置"), window);
            var last = Children(window).OfType<TaskRow>().Last();
            CheckFullyVisible(last, window);
            Capture(window, "compact");
            string id = preview.Task.Id;
            next.PerformClick();
            Check(preview.Task.Id != id, "advance preview");
            previous.PerformClick();
            Check(preview.Task.Id == id, "return to previous preview");
            Call(last, "OnMouseHover", EventArgs.Empty);
            Check(preview.Task.Id == last.TaskId, "hover changes preview without opening a dialog");
            var search = Children(window).OfType<TextBox>().Single(c => c.AccessibleName == "搜索任务");
            search.Focus();
            search.Text = "读完本月";
            Check(preview.Task.Title == "读完本月选书" && !next.Enabled, "preview respects search filter");
            search.Text = "没有这样的任务";
            Check(preview.Task == null && !preview.Enabled && !previous.Enabled, "empty preview prevents editing");
            FindButton(window, "清除筛选").PerformClick();
            Check(Children(window).OfType<TaskRow>().Count() == 5, "clear filters restores task queue");
            CheckZoom(window, store);
            window.Size = new Size(Math.Min(1296, Screen.PrimaryScreen.WorkingArea.Width),
                Math.Min(860, Screen.PrimaryScreen.WorkingArea.Height));
            Capture(window, "home");
            FindButton(window, "切换到浅色").PerformClick();
            Check(store.Data.Theme == "light", "sidebar switches to light");
            Capture(window, "light");
            WithEditor(() => FindButton(window, "＋  新建任务").PerformClick(), editor =>
            {
                var field = Children(editor).OfType<DateField>().Single(c => c.AccessibleName == "截止时间 *");
                field.Toggle.PerformClick();
                CheckFullyVisible(Children(editor).OfType<TimeWheels>().Single(), editor);
                Capture(editor, "picker-light");
                editor.Width = editor.MinimumSize.Width;
                Application.DoEvents();
                Capture(editor, "picker-narrow");
                var panel = Children(editor).OfType<DateTimePanel>().Single();
                if (panel.Height < Children(editor).Single(c => c.Name == "TaskEditorBody").Height)
                    foreach (var button in Children(panel).OfType<Button>()) CheckFullyVisible(button, editor);
                foreach (var preset in Children(panel).OfType<Button>().Where(c => c.Text.Contains(":")))
                using (var graphics = preset.CreateGraphics())
                {
                    var measured = TextRenderer.MeasureText(graphics, preset.Text, preset.Font, Size.Empty,
                        TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                    int available = Ui.Px(Ui.Units(preset.Width) - 12);
                    Check(measured.Width <= available, "time shortcut label " + preset.Text + " needs " +
                        measured.Width + "px, available " + available + "px at " + Ui.Zoom + "%");
                }
                PressDialogKey(editor, Keys.Escape);
                PressDialogKey(editor, Keys.Escape);
            });
            FindButton(window, "切换到深色").PerformClick();
            FindButton(window, "今日截止").PerformClick();
            Check(Children(window).OfType<ComboBox>().Any(c => c.Text == "今日截止"), "metric applies filter");
            Call(window, "Navigate", "home");
            FindButton(window, "未完成任务").PerformClick();
            Capture(window, "tasks");
            var layout = Children(window).OfType<ViewSwitch>().Single(c => c.AccessibleName == "任务视图");
            layout.Choose(1);
            Capture(window, "cards");
            Call(window, "Navigate", "calendar");
            Call(window, "ShowDate", DateTime.Today);
            Capture(window, "calendar");
            Call(window, "Navigate", "courses");
            Capture(window, "courses");
            var choice = Children(window).OfType<ViewSwitch>().Single();
            choice.Choose(1);
            Capture(window, "course-list");
            choice.Choose(0);
            FindButton(window, "切换到浅色").PerformClick();
            Capture(window, "courses-light");
            Call(window, "Navigate", "calendar");
            Capture(window, "calendar-light");
            FindButton(window, "切换到深色").PerformClick();
            Call(window, "Navigate", "settings");
            Capture(window, "settings");
            CheckLongLists(window, store);
        }

        private static void CheckZoom(MainWindow window, Store store)
        {
            Check(MainWindow.PreferredZoom(new Size(1920, 1000), 100, 0) >= 135, "1080p auto zoom");
            Check(MainWindow.PreferredZoom(new Size(2520, 1526), 200, 0) == 200, "200 percent screen");
            Check(MainWindow.PreferredZoom(new Size(3840, 2040), 150, 0) >= 250, "4K auto zoom");
            var original = window.Bounds;
            Size compact = FindButton(window, "全部任务").Size;
            window.WindowState = FormWindowState.Maximized;
            Application.DoEvents();
            int automatic = Ui.Zoom;
            var nav = FindButton(window, "全部任务");
            Console.WriteLine("Maximized {0}, zoom {1}%, navigation {2}px", window.ClientSize, automatic, nav.Font.Size);
            if (automatic > 100)
                Check(nav.Width > compact.Width && nav.Font.Size > 17, "larger text and navigation on maximize");
            Check(!Children(window).OfType<Button>().Any(b => b.Text == "桌面组件"), "desktop controls live only in settings");
            CheckFullyVisible(Children(window).OfType<TaskRow>().Last(), window);
            Capture(window, "maximized");
            Call(window, "Navigate", "courses");
            WithDialog<SimpleDialog>(() => FindButton(window, "课表设置").PerformClick(), dialog =>
            {
                var weeks = Children(dialog).OfType<SafeNumber>().Single(c => c.AccessibleName == "总教学周数");
                CheckFullyVisible(weeks,dialog);
                CheckFullyVisible((Button)dialog.AcceptButton,dialog);
                weeks.Value = 21;
                Check(Children(dialog).OfType<Button>().Single(b => b.AccessibleName == "学期结束日期").Text ==
                    Course.DateKey(store.Data.Term.Monday().AddDays(146)), "week count adjusts last day");
                Capture(dialog,"semester-large");
                dialog.CancelButton.PerformClick();
            });
            WithDialog<SimpleDialog>(() => FindButton(window,"添加课程").PerformClick(), dialog =>
            {
                var controls = Children(dialog).OfType<ComboBox>().ToList();
                Check(controls.All(box => Math.Abs(box.Height-Ui.Px(37)) <= 4), "uniform choice heights at high DPI");
                Capture(dialog,"course-large");
                dialog.CancelButton.PerformClick();
            });
            Call(window,"Navigate","home");
            FindButton(window, "切换到浅色").PerformClick();
            Capture(window, "maximized-light");
            WithEditor(() => FindButton(window, "＋  新建任务").PerformClick(), editor =>
            {
                var fields = Children(editor).OfType<DateField>().ToArray();
                fields.Single(c => c.AccessibleName == "实际开始时间").Value = new DateTime(2026, 12, 26, 9, 0, 0);
                var field = fields.Single(c => c.AccessibleName == "截止时间 *");
                field.Value = new DateTime(2026, 12, 31, 18, 56, 31);
                field.Toggle.Focus();
                field.Toggle.PerformClick();
                CaptureDateFields(editor, "datetime");
                var clock = Children(editor).OfType<TimeWheels>().Single();
                ClickAt(clock, clock.Width / 2, Ui.Px(18));
                Check(clock.InGrid, "minute title opens number selection");
                ClickAt(clock, clock.Width / 12, Ui.Px(48));
                Check(field.Value.Minute == 0 && field.Value.Second == 31, "directly choose minute zero");
                PressDialogKey(editor, Keys.Escape);
                PressDialogKey(editor, Keys.Escape);
            });
            FindButton(window, "切换到深色").PerformClick();
            Call(window, "Navigate", "settings");
            WithEditor(() => Call(window, "AddTask"), editor =>
            {
                NameInput(editor).Text = "核对项目发布清单";
                var items = Children(editor).ToList();
                items.OfType<TextBox>().Single(c => c.AccessibleName == "任务简介").Text = "确认交付文件、版本号与发布说明。";
                items.OfType<ComboBox>().Single(c => c.AccessibleName == "任务类型").SelectedIndex = 2;
                items.OfType<ComboBox>().Single(c => c.AccessibleName == "周期频率").SelectedIndex = 1;
                items.OfType<ComboBox>().Single(c => c.AccessibleName == "任务分类").SelectedItem = "产品/发布";
                items.OfType<ComboBox>().Single(c => c.AccessibleName == "优先级").SelectedIndex = 1;
                Check(items.OfType<ComboBox>().Single(c => c.AccessibleName == "提醒规则").Text.Contains("P1"), "preset name follows priority");
                Capture(editor, "task-form");
                PressDialogKey(editor, Keys.Escape);
            });
            var picker = Children(window).OfType<PercentSlider>().Single(c => c.AccessibleName == "界面缩放");
            Check(picker.Value == automatic, "current automatic zoom is visible");
            Capture(window, "max-settings");
            var host = (Panel)Children(window).Single(c => c.Name == "SettingsScroll");
            host.ScrollControlIntoView(FindButton(window, "编辑 P5"));
            Capture(window, "presets");
            Capture(FindButton(window, "编辑 P2").Parent.Parent, "reminder-section");
            host.AutoScrollPosition = Point.Empty;
            int limit = MainWindow.MaximumZoom(window.ClientSize);
            // Capturing the settings screenshots pumps the window event queue.
            // Target the currently displayed slider after any intervening refresh.
            picker = Children(window).OfType<PercentSlider>().Single(c => c.AccessibleName == "界面缩放");
            picker.Value = 175;
            Check(Ui.Zoom == automatic && store.Data.InterfaceZoom == 0 && Children(window).Single(c => c.Name == "ZoomValue").Text == "175%", "previewing 175% keeps layout and store unchanged");
            FindButton(window, "应用").PerformClick();
            Check(Ui.Zoom == Math.Min(175, limit) && new Store(store.DirectoryPath).Data.InterfaceZoom == 175, "apply arbitrary percent");
            picker = Children(window).OfType<PercentSlider>().Single(c => c.AccessibleName == "界面缩放");
            picker.Value = limit;
            FindButton(window, "应用").PerformClick();
            Application.DoEvents();
            Check(Ui.Zoom == limit && new Store(store.DirectoryPath).Data.InterfaceZoom == limit, "manual zoom persists");
            CheckFullyVisible(FindButton(window, "重播启动动画"), window);
            Call(window, "Navigate", "home");
            CheckFullyVisible(Children(window).OfType<TaskRow>().Last(), window);
            CheckFullyVisible(FindButton(window, "设置"), window);
            Capture(window, "largest");
            WithEditor(() => FindButton(window, "＋  新建任务").PerformClick(), editor =>
            {
                CheckEditorFooter(editor, "确认创建");
                CheckFullyVisible(NameInput(editor), editor);
                Check(NameInput(editor).Font.Size >= Ui.Px(16), "editor follows the selected zoom");
                var body = Children(editor).OfType<Panel>().Single(c => c.Name == "TaskEditorBody");
                Check(!body.HorizontalScroll.Visible, "large editor fits horizontally");
                Capture(editor, "large-editor");
                var due = Children(editor).OfType<DateField>().Single(c => c.AccessibleName == "截止时间 *");
                due.Toggle.PerformClick();
                var panel = Children(editor).OfType<DateTimePanel>().Single();
                Check(!body.HorizontalScroll.Visible, "large picker fits horizontally");
                if (body.Height >= panel.Height + Ui.Px(74))
                {
                    CheckFullyVisible(panel, editor);
                    CheckFullyVisible(due, editor);
                }
                Capture(editor, "large-picker");
                PressDialogKey(editor, Keys.Escape);
                PressDialogKey(editor, Keys.Escape);
            });
            window.WindowState = FormWindowState.Normal;
            window.Bounds = original;
            Application.DoEvents();
            Check(Ui.Zoom == 100 && store.Data.InterfaceZoom == limit, "small window fits while retaining zoom preference");
            Check(FindButton(window, "全部任务").Size == compact, "no cumulative scaling on restore");
            window.WindowState = FormWindowState.Maximized;
            Application.DoEvents();
            Check(Ui.Zoom == limit, "maximizing reapplies the chosen zoom");
            var search = Children(window).OfType<TextBox>().Single(c => c.AccessibleName == "搜索任务");
            search.Focus();
            search.Text = "周会";
            search.Select(1, 1);
            Call(window, "ProcessCmdKey", new Message(), Keys.Control | Keys.OemMinus);
            Check(Ui.Zoom == limit, "Ctrl-minus does not change zoom");
            search = Children(window).OfType<TextBox>().Single(c => c.AccessibleName == "搜索任务");
            Check(search.Focused && search.Text == "周会" && search.SelectionStart == 1 && search.SelectionLength == 1,
                "zoom keeps the search and selection");
            search.Clear();
            Call(window, "ProcessCmdKey", new Message(), Keys.Control | Keys.Oemplus);
            Check(Ui.Zoom == limit, "Ctrl-plus does not change zoom");
            Call(window, "Navigate", "settings");
            FindButton(window, "自动").PerformClick();
            Check(Ui.Zoom == limit, "auto zoom awaits confirmation");
            FindButton(window, "应用").PerformClick();
            Call(window, "Navigate", "home");
            Check(Ui.Zoom == automatic && new Store(store.DirectoryPath).Data.InterfaceZoom == 0, "reset to automatic zoom");
            window.WindowState = FormWindowState.Normal;
            window.Bounds = original;
            Application.DoEvents();
            Console.WriteLine("PASS adaptive zoom, maximum size, shortcuts, saved preference and restore");
        }

        private static void CheckLongLists(MainWindow window, Store store)
        {
            store.Change(data =>
            {
                for (int i = 0; i < 72; i++)
                    data.Tasks.Add(new TaskItem { Title = "布局检查 " + i + " · 较长的任务名称用于检查小窗口排版", Desktop = false });
            });
            window.Size = window.MinimumSize;
            Call(window, "Navigate", "home");
            FindButton(window, "载入更多任务").PerformClick();
            var rows = Children(window).OfType<TaskRow>().ToList();
            Check(rows.Count == 77, "load the second page of tasks");
            var flow = (FlowLayoutPanel)rows[0].Parent;
            Check(flow.VerticalScroll.Visible && !flow.HorizontalScroll.Visible, "long task list fits the available width");
            Call(window, "Navigate", "settings");
            var choose = Children(window).OfType<ComboBox>().Single(c => c.AccessibleName == "任务组件");
            Check(!choose.DroppedDown && choose.DropDownWidth == choose.Width,
                "settings construction leaves the native list width untouched");
            choose.DroppedDown = true;
            Check(choose.DropDownWidth > choose.Width, "opening the task picker makes room for long titles");
            choose.DroppedDown = false;
            choose.SelectedIndex = choose.FindString("P2   布局检查 71");
            Check(choose.SelectedIndex >= 0, "select among many widgets");
            var last = Children(window).OfType<CheckBox>().Single(c => c.AccessibleName == "桌面显示");
            var host = (Panel)Children(window).Single(c => c.Name == "SettingsScroll");
            host.ScrollControlIntoView(last);
            Check(host.VerticalScroll.Visible && !host.HorizontalScroll.Visible, "settings scroll vertically");
            int position = host.AutoScrollPosition.Y;
            last.Checked = true;
            Check(!last.IsDisposed && host.AutoScrollPosition.Y == position, "switch preserves scroll and focus");
            Check(store.Data.Tasks.Single(t => t.Title.StartsWith("布局检查 71 ")).Desktop, "widget toggle was saved");
        }

        private static void CaptureDateFields(TaskEditor editor, string name)
        {
            var panel = Children(editor).OfType<DateTimePanel>().Single();
            var fields = Children(editor).OfType<DateField>().Select(field => field.Parent).ToArray();
            var bounds = Rectangle.Inflate(Rectangle.Union(fields[0].Bounds, panel.Bounds), Ui.Px(14), Ui.Px(14));
            Capture(panel.Parent, name, bounds, fields.Concat(new[] { panel }));
        }

        private static void Capture(Control window, string name)
        {
            if (window is Form)
                Capture(window, name, window.ClientRectangle, window.Controls.Cast<Control>().Reverse());
            else Capture(window, name, window.Bounds, new[] { window });
        }

        private static void Capture(Control window, string name, Rectangle bounds, IEnumerable<Control> controls)
        {
            string folder = Environment.GetEnvironmentVariable("NONDARA_UI_PREVIEWS");
            if (String.IsNullOrWhiteSpace(folder)) return;
            Directory.CreateDirectory(folder);
            var wait = System.Diagnostics.Stopwatch.StartNew();
            while (wait.ElapsedMilliseconds < 500)
            {
                Application.DoEvents();
                Thread.Sleep(15);
            }
            using (var image = new Bitmap(bounds.Width, bounds.Height))
            {
                using (var g = Graphics.FromImage(image)) g.Clear(window.BackColor);
                foreach (var control in controls.Where(c => c.Visible))
                {
                    var rect = control.Bounds;
                    rect.Offset(-bounds.Left, -bounds.Top);
                    control.DrawToBitmap(image, rect);
                }
                image.Save(Path.Combine(folder, name + ".png"), ImageFormat.Png);
            }
        }

        private static void WithEditor(Action open, Action<TaskEditor> exercise)
        {
            WithDialog(open, exercise);
        }

        private static void WithDialog<T>(Action open, Action<T> exercise, Form exclude = null) where T : Form
        {
            Exception failure = null;
            bool exercised = false;
            using (var timer = new System.Windows.Forms.Timer { Interval = 150 })
            {
                timer.Tick += delegate
                {
                    timer.Stop();
                    var editor = Application.OpenForms.OfType<T>().FirstOrDefault(f => f != exclude);
                    if (editor == null) return;
                    exercised = true;
                    try { exercise(editor); }
                    catch (Exception exception) { failure = exception; }
                    finally { if (editor.DialogResult == DialogResult.None) editor.Close(); }
                };
                timer.Start();
                open();
            }
            if (failure != null) throw new InvalidOperationException("dialog exercise failed", failure);
            Check(exercised, typeof(T).Name + " opened");
        }

        private static void CheckDesktopPlacement(MainWindow window, Store store, string id)
        {
            Call(window, "Navigate", "settings");
            var button = FindButton(window, "位置与尺寸");
            ((Panel)Children(window).Single(c => c.Name == "SettingsScroll")).ScrollControlIntoView(button);
            CheckFullyVisible(button, window);
            var screen = Screen.PrimaryScreen.WorkingArea;
            WithDialog<SimpleDialog>(() => button.PerformClick(), dialog =>
            {
                var fields = Children(dialog).OfType<NumericUpDown>().ToDictionary(input => input.AccessibleName);
                decimal original = fields["宽度"].Value;
                Call(fields["宽度"], "OnMouseWheel", new HandledMouseEventArgs(MouseButtons.None, 0, 0, 0, 120));
                Check(fields["宽度"].Value == original, "numeric scroll cannot edit values");
                fields["宽度"].Value = 240;
                fields["高度"].Value = 260;
                fields["左侧距离"].Value = 40;
                fields["顶部距离"].Value = 60;
                dialog.AcceptButton.PerformClick();
            });
            var placement = new Store(store.DirectoryPath).Data.Placements[id];
            Check(placement.X == screen.X + 40 && placement.Y == screen.Y + 60 &&
                placement.Width == 240 && placement.Height == 260, "manager placement survives reopen");
            FindButton(window, "撤销位置调整").PerformClick();
            Check(!store.Data.Placements.ContainsKey(id), "manager placement undo restores the default");
        }

        private static TextBox NameInput(TaskEditor editor)
        {
            return Children(editor).OfType<TextBox>().Single(c => c.AccessibleName == "任务名称 *");
        }

        private static void CheckEditorFooter(TaskEditor editor, string confirmation)
        {
            var save = FindButton(editor, confirmation);
            var cancel = Children(editor).OfType<Button>().Single(c => c.Name == "TaskEditorCancel");
            Check(save.AccessibleName == confirmation && save.AccessibilityObject.Name == confirmation, "accessible confirmation name");
            Check(cancel.AccessibleName == "取消" && cancel.AccessibilityObject.Name == "取消", "accessible cancellation name");
            Check(editor.AcceptButton == save && editor.CancelButton == cancel, "dialog keyboard buttons");
            Check(save.Enabled && cancel.Enabled, "editor footer buttons enabled");
            CheckFullyVisible(save, editor);
            CheckFullyVisible(cancel, editor);
            Check(BoundsOnScreen(cancel).Right < BoundsOnScreen(save).Left, "cancel and confirmation do not overlap");
        }

        private static void CheckEditorScroll(TaskEditor editor)
        {
            var body = Children(editor).OfType<Panel>().Single(c => c.Name == "TaskEditorBody");
            var links = Children(editor).OfType<CheckBox>().Single(c => c.Text == "免打扰期间仍提醒");
            var save = (Control)editor.AcceptButton;
            Rectangle before = BoundsOnScreen(save);
            Font entryFont = NameInput(editor).Font;
            Check(entryFont.Unit == GraphicsUnit.Pixel && entryFont.Size >= 16, "task editor uses larger readable fields");
            Check(body.VerticalScroll.Visible, "small workspace shows editor scrollbar");
            body.ScrollControlIntoView(links);
            Application.DoEvents();
            Check(body.AutoScrollPosition.Y < 0, "editor scrolls to lower fields");
            Check(BoundsOnScreen(body).Contains(BoundsOnScreen(links)), "lower field is visible after scroll");
            Check(BoundsOnScreen(save) == before, "confirmation retains its screen position when scrolling");
            CheckEditorFooter(editor, save.Text);
        }

        private static void CheckHit(Control control)
        {
            foreach (int part in new[] { 1, 2, 3 })
            {
                var point = new Point(control.Left + control.Width * part / 4, control.Top + control.Height / 2);
                var hit = control.Parent.GetChildAtPoint(point, GetChildAtPointSkip.Invisible);
                Check(hit == control, (control.AccessibleName ?? control.Text) + " is not the top control at " + point);
            }
        }

        private static void CheckFullyVisible(Control control, Form window)
        {
            Rectangle bounds = BoundsOnScreen(control);
            Check(control.Visible && bounds.Width > 0 && bounds.Height > 0, control.Text + " is visible");
            for (Control host = control.Parent; host != null; host = host.Parent)
                Check(BoundsOnScreen(host).Contains(bounds), control.Text + " lies outside " + host.GetType().Name +
                    " client bounds: " + bounds + " compared with " + BoundsOnScreen(host));
            Check(Screen.FromControl(window).WorkingArea.Contains(bounds), control.Text + " lies outside the working area");
        }

        private static Rectangle BoundsOnScreen(Control control)
        {
            return control.RectangleToScreen(control.ClientRectangle);
        }

        private static void PressDialogKey(Form editor, Keys key)
        {
            var process = typeof(Form).GetMethod("ProcessDialogKey", BindingFlags.Instance | BindingFlags.NonPublic);
            Check((bool)process.Invoke(editor, new object[] { key }), "dialog handles " + key);
        }

        private static void CaptureEditor(TaskEditor editor)
        {
            string path = Environment.GetEnvironmentVariable("NONDARA_EDITOR_PREVIEW");
            if (String.IsNullOrWhiteSpace(path)) return;
            using (var preview = new Bitmap(editor.Width, editor.Height))
            {
                editor.DrawToBitmap(preview, new Rectangle(Point.Empty, editor.Size));
                preview.Save(path, ImageFormat.Png);
            }
        }

        private static void CheckInterfaceThemes(MainWindow window, Store store)
        {
            var main = window.Controls.OfType<Panel>().Single(c => c.Dock == DockStyle.Fill);
            Color dark = window.BackColor;
            Color darkText = InterfaceThemeLabel(window).ForeColor;
            var theme = Children(window).OfType<ComboBox>().Single(c => c.AccessibleName == "主题");
            var scroll = (Panel)Children(window).Single(c => c.Name == "SettingsScroll");
            Call(theme, "OnMouseWheel", new HandledMouseEventArgs(MouseButtons.None, 0, 0, 0, -120));
            Check(scroll.AutoScrollPosition.Y < 0 && theme.Text == "深色", "closed combo scrolls page");
            scroll.AutoScrollPosition = Point.Empty;
            SelectInterfaceTheme(window, "跟随系统");
            Check(store.Data.Theme == "system" && Ui.IsLight == WidgetFace.ThemeIsLight("system"), "system theme matches desktop");
            Ui.SetLight(!WidgetFace.ThemeIsLight("system"));
            Call(window, "ClockTick");
            Check(Ui.IsLight == WidgetFace.ThemeIsLight("system"), "follow-system refresh while running");
            SelectInterfaceTheme(window, "浅色");
            Check(window.BackColor != dark && main.BackColor == window.BackColor, "light theme repaints the application and central panel");
            Check(InterfaceThemeLabel(window).ForeColor != darkText, "light theme repaints normal foreground");
            Check(store.Data.Theme == "light" && new Store(store.DirectoryPath).Data.Theme == "light",
                "light interface theme persists");
            SelectInterfaceTheme(window, "深色");
            Check(window.BackColor == dark && main.BackColor == dark, "dark theme repaints the application and central panel");
            Check(InterfaceThemeLabel(window).ForeColor == darkText, "dark theme restores normal foreground");
            Check(store.Data.Theme == "dark" && new Store(store.DirectoryPath).Data.Theme == "dark",
                "dark interface theme persists");
        }

        private static Label InterfaceThemeLabel(MainWindow window)
        {
            return Children(window).OfType<Label>().Single(c => c.Text == "主题");
        }

        private static void SelectInterfaceTheme(MainWindow window, string value)
        {
            var theme = Children(window).OfType<ComboBox>().Single(c => c.AccessibleName == "主题");
            Check(theme.Items.Contains(value), "interface theme offers " + value);
            theme.SelectedItem = value;
            Application.DoEvents();
        }

        private static IEnumerable<Control> Children(Control parent)
        {
            return parent.Controls.Cast<Control>().SelectMany(child => new[] { child }.Concat(Children(child)));
        }

        private static Button FindButton(Control window, string title)
        {
            return Children(window).OfType<Button>().Single(button => button.Text == title || button.AccessibleName == title);
        }

        private static void Check(bool success, string message)
        {
            if (!success) throw new InvalidOperationException(message);
        }

        private static void Call(Control target, string method, params object[] values)
        {
            target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, values);
        }
    }
}
