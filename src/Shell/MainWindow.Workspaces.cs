using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace nondara
{
    internal sealed partial class MainWindow
    {
        private Panel Scroller(int width, int top, int contentHeight)
        {
            var panel = Ui.Panel(Ui.Back);
            panel.AutoScroll = true;
            Ui.MatchScrollBar(panel);
            panel.AutoScrollMinSize = Ui.DeviceSize(0, contentHeight);
            Ui.Place(main, panel, 32, top, width, Ui.Units(main.Height) - top - 48);
            return panel;
        }

        private Panel settingsScroll;
        private string selectedWidget, selectedPanel;

        private string DesktopCaption()
        {
            if (widgetsHidden) return "已临时隐藏";
            if (demoMode) return "演示模式";
            if (safeMode) return "安全模式已暂停显示";
            if (widgets != null && !widgets.LayerAvailable) return "等待 Windows 桌面就绪";
            if (desktopEditing && widgets != null && !widgets.DirectInputAvailable) return "请使用「位置与尺寸」调整";
            var selected = store.Data.Tasks.Find(t => t.Id == selectedWidget && IsOpen(t));
            if (selected != null && selected.Desktop && selected.WaitingForDesktop(DateTime.UtcNow))
                return "下期 " + FormatDate(selected.StartUtc) + " 开始时显示";
            return desktopEditing ? "可拖动调整" : "";
        }

        private void DesktopSettings(Panel group, int w)
        {
            desktopCaption = Ui.Text(DesktopCaption(), 8.5f, Ui.Muted);
            desktopCaption.TextAlign = ContentAlignment.MiddleRight;
            Ui.Place(group, desktopCaption, w - 362, 11, 342, 28);
            int x = 20;
            var visibility = Ui.Button(widgetsHidden ? "显示全部组件" : "隐藏全部组件", ToggleWidgets);
            var editing = Ui.Button(desktopEditing ? "退出编辑" : "编辑桌面", ToggleEditing, desktopEditing);
            var arrange = Ui.Button("自动排列", delegate { if (widgets != null) widgets.Arrange(); });
            visibility.Enabled = editing.Enabled = arrange.Enabled = widgets != null;
            Ui.Place(group, visibility, x, 55, 134, 36);
            Ui.Place(group, editing, x + 144, 55, 114, 36);
            Ui.Place(group, arrange, x + 268, 55, 112, 36);
            var undo = undoPlacementButton = Ui.Button("撤销位置调整", UndoPlacement);
            undo.Enabled = moveHistory.Count > 0;
            Ui.Place(group, undo, x + 390, 55, 142, 36);

            var layouts = new[] { "默认布局" }.Concat(store.Data.Layouts.Select(l => l.Name)).ToArray();
            var layout = Ui.Select(layouts, store.Data.Layouts.FindIndex(l => l.Id == store.Data.ActiveLayout) + 1);
            layout.AccessibleName = "当前布局";
            layout.SelectedIndexChanged += delegate
            {
                int index = layout.SelectedIndex - 1;
                string id = index < 0 ? "" : store.Data.Layouts[index].Id;
                moveHistory.Clear();
                BeginInvoke(new Action(() => Mutate(data => data.ActiveLayout = id)));
            };
            Ui.Place(group, Ui.Text("当前布局", 9, Ui.Ink), x, 105, 103, 31);
            Ui.Place(group, layout, 124, 105, w - 429, 31);
            Ui.Place(group, Ui.Button("复制当前布局", SaveLayout), w - 293, 103, 136, 35);
            Ui.Place(group, Ui.Button("新建面板", () => EditPanel(null)), w - 147, 103, 127, 35);

            var panels = store.Data.Panels.OrderBy(p => p.Name).ToList();
            int y = 155;
            if (panels.Count > 0)
            {
                var choose = Ui.Select(panels.Select(p => p.Name).ToArray(), Math.Max(0, panels.FindIndex(p => p.Id == selectedPanel)));
                choose.AccessibleName = "任务面板";
                Func<PanelDefinition> current = () => panels[choose.SelectedIndex];
                Ui.Place(group, Ui.Text("任务面板", 9, Ui.Ink), x, y, 98, 31);
                Ui.Place(group, choose, 124, y, w - 494, 31);
                var collapse = Ui.Button(current().Collapsed ? "展开" : "折叠", () => TogglePanel(current().Id));
                choose.SelectedIndexChanged += delegate
                {
                    selectedPanel = current().Id;
                    collapse.Text = current().Collapsed ? "展开" : "折叠";
                };
                Ui.Place(group, collapse, w - 360, y - 2, 63, 34);
                Ui.Place(group, Ui.Button("编辑", () => EditPanel(current())), w - 290, y - 2, 62, 34);
                Ui.Place(group, Ui.Button("调整面板", () => EditDesktopPlacement(current().Id, current().Name, true)), w - 221, y - 2, 91, 34);
                Ui.Place(group, Ui.Button("移除面板", delegate
                {
                    string id = current().Id;
                    if (AppPrompt.Confirm(this, "移除面板？", "移除「" + current().Name + "」后，面板中的任务仍会保留。",
                        "移除面板", Glyph.Desktop, true))
                        Mutate(data => data.Panels.RemoveAll(p => p.Id == id));
                }), w - 123, y - 2, 103, 34);
                y += 51;
            }
            DateTime now = DateTime.UtcNow;
            var tasks = store.Data.Tasks.Where(IsOpen).OrderBy(t => t.CountdownTarget(now)).ToList();
            Ui.Place(group, Ui.Text("任务组件", 9, Ui.Ink), x, y, 103, 32);
            if (tasks.Count == 0)
            {
                Ui.Place(group, Ui.Text("暂无未完成任务", 9, Ui.Dim), 124, y, w - 144, 32);
                return;
            }
            Func<TaskItem,DateTime,string> taskLabel = (t,at) => "P" + t.Priority + "   " + t.Title + "   ·   " +
                FormatDate(t.CountdownTarget(at)) + (t.State(at) == "pending" ? " 开始" : " 截止");
            var taskChoice = Ui.Select(tasks.Select(t => taskLabel(t,now)).ToArray(),
                Math.Max(0, tasks.FindIndex(t => t.Id == selectedWidget)));
            // Preserve list order, selection and the open dropdown while a task starts.
            Func<DateTime,DateTime> nextStart = at => tasks.Where(t=>t.StartUtc>at)
                .Select(t=>t.StartUtc).DefaultIfEmpty(DateTime.MaxValue).Min();
            DateTime refreshAt = nextStart(now);
            refreshWidgetDates = at =>
            {
                if (at < refreshAt || taskChoice.DroppedDown) return;
                for (int i=0; i<tasks.Count; i++)
                    if (tasks[i].StartUtc >= refreshAt && tasks[i].StartUtc <= at)
                        taskChoice.Items[i] = taskLabel(tasks[i],at);
                refreshAt = nextStart(at);
            };
            taskChoice.AccessibleName = "任务组件";
            Func<string> idForTask = () => tasks[taskChoice.SelectedIndex].Id;
            selectedWidget = idForTask();
            desktopCaption.Text = DesktopCaption();
            Ui.Place(group, taskChoice, 124, y, w - 294, 32);
            // CB_SETDROPPEDWIDTH repaints the field synchronously, even during
            // SuspendLayout. Only the open list needs the extra title space.
            int listWidth = Ui.Px(w - 144);
            taskChoice.DropDown += delegate
            {
                if (taskChoice.DropDownWidth < listWidth) taskChoice.DropDownWidth = listWidth;
            };
            var toggle = new SwitchBox("桌面显示", tasks[taskChoice.SelectedIndex].Desktop) { AccessibleName = "桌面显示", AutoSize = true };
            taskChoice.SelectedIndexChanged += delegate
            {
                selectedWidget = idForTask();
                toggle.Checked = store.Data.Tasks.First(t => t.Id == selectedWidget).Desktop;
                desktopCaption.Text = DesktopCaption();
            };
            toggle.CheckedChanged += delegate
            {
                string id = idForTask();
                var current = store.Data.Tasks.FirstOrDefault(t => t.Id == id);
                if (current == null || current.Desktop == toggle.Checked) return;
                if (RunAction(() => store.Change(d => d.Tasks.First(t => t.Id == id).Desktop = toggle.Checked))) SyncDesktop();
                else toggle.Checked = current.Desktop;
                desktopCaption.Text = DesktopCaption();
            };
            Ui.Place(group, toggle, w - 150, y, 132, 32);
            y += 46;
            Ui.Place(group, Ui.Button("位置与尺寸", () => EditDesktopPlacement(idForTask(), tasks[taskChoice.SelectedIndex].Title, false)), 124, y, 126, 35);
            Ui.Place(group, Ui.Button("打开任务", () => OpenTask(idForTask())), 260, y, 104, 35);
            Ui.Place(group, Ui.Button("标记完成", delegate
            {
                string id = idForTask();
                if (AppPrompt.Confirm(this, "完成任务？", "「" + tasks[taskChoice.SelectedIndex].Title +
                    "」将移入归档。", "标记完成", Glyph.Check)) Complete(id);
            }), w - 126, y, 106, 35);
        }

        private static void ShowEmptyState(Panel parent, int width, string message, Glyph symbol)
        {
            var empty = new SurfacePanel(Ui.Surface);
            int h = Math.Min(340, Ui.Units(parent.Height));
            Ui.Place(parent, empty, 0, 0, width, h);
            empty.Paint += delegate(object sender, PaintEventArgs e)
            {
                var state = e.Graphics.Save();
                Ui.BeginDraw(e.Graphics, empty.ClientSize);
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                Ui.Fill(e.Graphics, new RectangleF(width / 2 - 33, h / 2 - 76, 66, 66), 33, Ui.Highlight);
                Ui.Icon(e.Graphics, symbol, width / 2 - 16, h / 2 - 59, 32, Ui.Accent);
                e.Graphics.Restore(state);
            };
            var title = Ui.Text(message, 13, Ui.Ink, true);
            title.TextAlign = ContentAlignment.MiddleCenter;
            Ui.Place(empty, title, 10, h / 2 + 6, width - 20, 36);
        }

        private void RenderNotices(int width)
        {
            int unread = store.Data.Notices.Count(n => !n.Read);
            Heading("通知中心", unread + " 条未读" + (store.Data.Dnd ? " · 免打扰已开启" : ""), width);
            var picker = Ui.Select(new[] { "全部通知", "未读", "免打扰记录", "汇总通知" },
                Array.IndexOf(new[] { "全部通知", "未读", "免打扰记录", "汇总通知" }, notificationFilter));
            picker.SelectedIndexChanged += delegate { notificationFilter = picker.Text; BeginInvoke(new Action(Render)); };
            Ui.Place(main, picker, 32, 128, 140, 28);
            Ui.Place(main, Ui.Button(store.Data.Dnd ? "关闭免打扰" : "开启免打扰", ToggleDnd), 184, 125, 122, 35);
            Ui.Place(main, Ui.Button("全部标为已读", delegate { Mutate(data => data.Notices.ForEach(item => item.Read = true)); }), width - 205, 125, 125, 35);
            Ui.Place(main, Ui.Button("清除通知", delegate
            {
                if (AppPrompt.Confirm(this, "清除通知？", "已显示的通知记录将被清除，后续提醒不受影响。",
                    "清除通知", Glyph.Bell, true))
                    Mutate(data => data.Notices.RemoveAll(n => !n.Suppressed || n.Summarized));
            }), width - 69, 125, 101, 35);
            var notices = store.Data.Notices.Where(n => notificationFilter == "全部通知" ||
                (notificationFilter == "未读" && !n.Read) || (notificationFilter == "免打扰记录" && n.Suppressed) ||
                (notificationFilter == "汇总通知" && n.Kind == "summary"))
                .OrderByDescending(n => n.AtUtc).ToList();
            int rowsHeight = Math.Min(150, notices.Count) * 68;
            var scroll = Scroller(width, 180, rowsHeight);
            if (notices.Count == 0)
            {
                ShowEmptyState(scroll, width, "没有符合条件的通知", Glyph.Bell);
                return;
            }
            int inner = width - (Ui.Px(rowsHeight) > scroll.Height ? Ui.ScrollWidth + 8 : 0);
            int y = 0;
            foreach (Notice notice in notices.Take(150))
            {
                var row = new SurfacePanel(Ui.Surface, 11);
                string detail = notice.AtUtc.ToLocalTime().ToString("MM.dd  HH:mm") +
                    (notice.Suppressed ? "   ·   免打扰" : "") + (notice.Read ? "   ·   已读" : "   ·   未读");
                Ui.Place(row, Ui.Text(notice.Text, 10, notice.Read ? Ui.Muted : Ui.Ink, !notice.Read), 13, 6, inner - 260, 24);
                Ui.Place(row, Ui.Text(detail, 8, Ui.Dim), 13, 32, inner - 260, 20);
                Ui.Place(row, Ui.Button("查看", delegate
                {
                    MarkRead(notice.Id);
                    VisitNotice(notice);
                }), inner - 233, 15, 65, 32);
                var snooze = Ui.Button("稍后提醒", delegate { SnoozeNotice(notice); });
                var lesson = store.Data.FindSession(notice.CourseId, notice.CourseStartUtc);
                snooze.Enabled = notice.CourseId != null ? store.Data.CourseReminders && lesson != null &&
                    AppData.ClassEnd(lesson,notice.CourseStartUtc.Value) > DateTime.UtcNow.AddMinutes(1) :
                    store.Data.Tasks.Any(t => t.Id == notice.TaskId && IsOpen(t) && store.Data.PlanFor(t).Enabled);
                Ui.Place(row, snooze, inner - 159, 15, 82, 32);
                Ui.Place(row, Ui.Button("已读", () => MarkRead(notice.Id)), inner - 68, 15, 55, 32);
                Ui.Place(scroll, row, 0, y, inner, 60);
                y += 68;
            }
        }

        private void MarkRead(string id)
        {
            Mutate(data =>
            {
                var notice = data.Notices.FirstOrDefault(item => item.Id == id);
                if (notice != null) notice.Read = true;
            });
        }

        private void SnoozeNotice(Notice notice)
        {
            using (var dialog = new SimpleDialog("稍后提醒", 410, 190))
            {
                int[] minutes = { 1, 5, 10, 15, 30, 60, 180, 1440 };
                string[] labels = { "1 分钟", "5 分钟", "10 分钟", "15 分钟", "30 分钟", "1 小时", "3 小时", "明天此时" };
                var lesson = store.Data.FindSession(notice.CourseId,notice.CourseStartUtc);
                if (lesson != null) labels = labels.TakeWhile((label,i) =>
                    DateTime.UtcNow.AddMinutes(minutes[i]) < AppData.ClassEnd(lesson,notice.CourseStartUtc.Value)).ToArray();
                if (labels.Length == 0) { SetFlash("课程即将结束。"); return; }
                var delay = Ui.Select(labels, Math.Min(2,labels.Length-1));
                dialog.AddField("延后时间", delay, 53);
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                DateTime when = delay.SelectedIndex == 7 ? DateTime.Now.AddDays(1).ToUniversalTime() : DateTime.UtcNow.AddMinutes(minutes[delay.SelectedIndex]);
                bool saved = false;
                if (!RunAction(() => saved = store.SnoozeNotice(notice,when))) return;
                AfterDataChange();
                SetFlash(saved ? "已安排稍后提醒。" : "课程结束后无法提醒，请选择更短的时间。");
            }
        }

        private void RenderSettings(int width)
        {
            Heading("设置", null, width);
            int desktopHeight = 205 + (store.Data.Panels.Count > 0 ? 51 : 0) + (store.Data.Tasks.Any(IsOpen) ? 48 : 0);
            var scroll = settingsScroll = Scroller(width, 83, 0);
            scroll.Name = "SettingsScroll";
            scroll.SuspendLayout();
            int w = width - Ui.ScrollWidth - 8;
            int y = 0;
            var appearance = SettingsBlock(scroll, "外观", y, w, 255);
            var themeModes = new[] { "light", "dark", "system" };
            var choice = Ui.Select(new[] { "浅色", "深色", "跟随系统" }, Array.IndexOf(themeModes, store.Data.Theme));
            choice.AccessibleName = "主题";
            choice.SelectedIndexChanged += delegate
            {
                string theme = themeModes[choice.SelectedIndex];
                BeginInvoke(new Action(() => SetTheme(theme)));
            };
            Ui.Place(appearance, Ui.Text("主题", 9, Ui.Ink), 20, 54, 142, 32);
            Ui.Place(appearance, choice, 165, 54, 163, 32);
            var reduce = AddSettingCheck(appearance, "减少动画", store.Data.ReduceMotion, w - 302, 55, (d, value) => d.ReduceMotion = value);
            var replay = Ui.Button("重播启动动画", ShowIntro);
            replay.Enabled = Motion.Enabled;
            reduce.CheckedChanged += delegate { replay.Enabled = Motion.Enabled; SyncDesktop(); };
            Ui.Place(appearance, replay, w - 166, 51, 146, 36);
            AddZoomSetting(appearance, w);
            Ui.Place(appearance, Ui.Text("组件背景不透明度", 9, Ui.Ink), 20, 155, 143, 32);
            var opacity = new PercentSlider("组件背景不透明度", 0, 100, store.Data.WidgetOpacity);
            var amount = Ui.Text(opacity.Value + "%", 10, Ui.Accent, true);
            amount.Name = "OpacityValue";
            opacity.Changed += v => amount.Text = v + "%";
            opacity.Committed += v =>
            {
                if (v == store.Data.WidgetOpacity) return;
                if (RunAction(() => store.Change(data => data.WidgetOpacity = v))) SyncDesktop();
                else opacity.Value = store.Data.WidgetOpacity;
            };
            Ui.Place(appearance, opacity, 165, 154, w - 422, 34);
            Ui.Place(appearance, amount, w - 245, 154, 72, 34);

            Ui.Place(appearance, Ui.Text("表盘动画", 9, Ui.Ink), 20, 202, 130, 32);
            var motion = Ui.Select(new[] { "关闭", "轻量", "流畅" }, store.Data.DialMotion);
            motion.AccessibleName = "表盘动画";
            motion.SelectedIndexChanged += delegate
            {
                if (motion.SelectedIndex == store.Data.DialMotion) return;
                if (RunAction(() => store.Change(d => d.DialMotion = motion.SelectedIndex))) SyncDesktop();
                else motion.SelectedIndex = store.Data.DialMotion;
            };
            Ui.Place(appearance, motion, 165, 202, 163, 32);
            var typography = Ui.Button("表盘字体与颜色",EditDialText);
            typography.Symbol = Glyph.Edit;
            Ui.Place(appearance,typography,w-203,200,183,36);
            y += 269;
            DesktopSettings(SettingsBlock(scroll, "桌面组件", y, w, desktopHeight), w);
            y += desktopHeight + 14;
            var pets = SettingsBlock(scroll, "桌面宠物", y, w, 157);
            var status = Ui.Text("", 8.5f, Ui.Muted);
            var visible = AddSettingCheck(pets, "显示" + Brand.Pet, store.Data.PetVisible, 20, 51, (d,v) => d.PetVisible = v);
            var pin = AddSettingCheck(pets, "锁定位置", store.Data.PetLocked, 185, 51, (d,v) =>
            {
                d.PetLocked = v;
                if (v && companion != null) { d.PetX = companion.Position.X; d.PetY = companion.Position.Y; }
            });
            var animate = AddSettingCheck(pets, Brand.Pet + "动画", store.Data.PetMotion, 337, 51, (d,v) => d.PetMotion = v);
            Ui.Place(pets, Ui.Text("活跃度", 9, Ui.Ink), 20, 101, 70, 32);
            var activity = Ui.Select(new[] { "安静", "适中", "活泼" }, store.Data.PetActivity);
            activity.AccessibleName = "活跃度";
            activity.SelectedIndexChanged += delegate
            {
                if (store.Data.PetActivity == activity.SelectedIndex) return;
                if (RunAction(() => store.Change(d => d.PetActivity = activity.SelectedIndex))) SyncCompanion(DateTime.UtcNow);
                else activity.SelectedIndex = store.Data.PetActivity;
            };
            Ui.Place(pets, activity, 93, 101, 110, 32);
            var recall = Ui.Button((AllowPetPreview && !previewCat ? "预览" : "召回") + Brand.Pet, null);
            recall.Click += delegate
            {
                if (AllowPetPreview && !previewCat)
                {
                    previewCat = true;
                    SyncCompanion(DateTime.UtcNow);
                    if (companion != null) recall.Text = "召回" + Brand.Pet;
                }
                if (companion == null) return;
                companion.ResetHome();
                RunAction(() => store.Change(d => { d.PetX = companion.Position.X; d.PetY = companion.Position.Y; }));
            };
            Ui.Place(pets, recall, 215, 99, 122, 35);
            var portrait = new CatPortrait();
            var tryAction = Ui.Button("动作预览", null);
            tryAction.Click += delegate { portrait.Actions.Show(tryAction,0,tryAction.Height); };
            Ui.Place(pets, tryAction, 349, 99, 108, 35);
            Ui.Place(pets, portrait, w - 146, 9, 134, 131);
            Action petOptions = delegate
            {
                pin.Enabled = animate.Enabled = visible.Checked;
                activity.Enabled = visible.Checked && animate.Checked && !reduce.Checked;
                recall.Enabled = (CanShowCat || AllowPetPreview) && visible.Checked && !petFault;
                status.Text = !visible.Checked || petFault || (safeMode && !demoMode) ? Brand.Pet + "不可用时使用系统通知" : "";
                tryAction.Enabled = portrait.Active = animate.Checked && !reduce.Checked && Motion.Enabled;
                portrait.Invalidate();
            };
            foreach (var box in new[] { visible, pin, animate, reduce })
                box.CheckedChanged += delegate { SyncCompanion(DateTime.UtcNow); petOptions(); };
            petOptions();
            y += 171;
            var system = SettingsBlock(scroll, "系统", y, w, 103);
            Ui.Place(system, Ui.Text("Windows 登录时自动启动", 9, Ui.Ink), 20, 49, w - 200, 36);
            var startup = Ui.Button(IsAutostart() ? "关闭自启动" : "开启自启动", ToggleAutostart);
            startup.Enabled = !demoMode;
            Ui.Place(system, startup, w - 158, 49, 138, 36);

            y += 117;
            var reminder = SettingsBlock(scroll, "提醒与免打扰", y, w, 470);
            AddSettingCheck(reminder, "免打扰", store.Data.Dnd, 20, 51, (d, value) => d.Dnd = value)
                .CheckedChanged += delegate { SyncCompanion(DateTime.UtcNow); };
            var quiet = "每日 " + store.Data.QuietStartHour.ToString("00") + ":00–" + store.Data.QuietEndHour.ToString("00") + ":00 免打扰";
            AddSettingCheck(reminder, quiet, store.Data.QuietHours, 190, 51, (d, value) => d.QuietHours = value)
                .CheckedChanged += delegate { SyncCompanion(DateTime.UtcNow); };
            string[] routes = { "pet", "system", "both" };
            var channel = Ui.Select(new[] { Brand.Pet + "提醒", "系统通知", Brand.Pet + "和系统通知" }, Array.IndexOf(routes, store.Data.VisualChannel));
            channel.AccessibleName = "消息通知渠道";
            channel.SelectedIndexChanged += delegate
            {
                if (store.Data.VisualChannel == routes[channel.SelectedIndex]) return;
                if (RunAction(() => store.Change(d => d.VisualChannel = routes[channel.SelectedIndex]))) SyncCompanion(DateTime.UtcNow);
                else channel.SelectedIndex = Array.IndexOf(routes, store.Data.VisualChannel);
                status.Visible = channel.SelectedIndex != 1;
            };
            Ui.Place(reminder, Ui.Text("消息通知", 9, Ui.Ink), 21, 94, 109, 32);
            Ui.Place(reminder, channel, 128, 94, 215, 32);
            Ui.Place(reminder, status, 357, 94, w - 370, 32);
            status.Visible = channel.SelectedIndex != 1;
            Ui.Place(reminder, Ui.Text("优先级", 9, Ui.Muted), 21, 145, 89, 25);
            Ui.Place(reminder, Ui.Text("提醒", 9, Ui.Muted), 128, 145, 86, 25);
            Ui.Place(reminder, Ui.Text("提醒方式", 9, Ui.Muted), 231, 145, 148, 25);
            for (int i = 0; i < 6; i++) AddPreset(reminder, i, w, 178 + 46 * i);

            y += 484;
            var catalog = SettingsBlock(scroll, "分类与标签", y, w, 167);
            CatalogRow(catalog, false, w, 53);
            CatalogRow(catalog, true, w, 104);

            y += 181;
            var backup = SettingsBlock(scroll, "数据与备份", y, w, 246);
            var automatic = AddSettingCheck(backup, "每天自动生成本地备份", store.Data.AutoBackup, 18, 50, (d, value) => d.AutoBackup = value);
            var ask = AddSettingCheck(backup, "退出时询问是否备份", store.Data.ConfirmExitBackup, 300, 50, (d, value) => d.ConfirmExitBackup = value);
            ask.Enabled = automatic.Checked;
            automatic.CheckedChanged += delegate { ask.Enabled = automatic.Checked; };
            string folder = String.IsNullOrWhiteSpace(store.Data.BackupFolder) ? Path.Combine(store.DirectoryPath, "Backups") : store.Data.BackupFolder;
            Ui.Place(backup, Ui.Text("备份位置  ·  " + folder, 8.5f, Ui.Muted), 18, 85, w - 162, 28);
            Ui.Place(backup, Ui.Button("选择位置", delegate
            {
                using (var picker = new FolderBrowserDialog { Description = "选择本地目录或网络备份位置" })
                    if (picker.ShowDialog(this) == DialogResult.OK) Mutate(data => data.BackupFolder = picker.SelectedPath);
            }), w - 125, 83, 106, 30);
            Ui.Place(backup, Ui.Button("创建 ZIP 备份", CreateBackup, true), 18, 126, 128, 33);
            Ui.Place(backup, Ui.Button("从备份恢复", RestoreBackup), 156, 126, 115, 33);
            Ui.Place(backup, Ui.Button("导入任务", ImportTasks), 18, 178, 104, 33);
            Ui.Place(backup, Ui.Button("导出任务", ExportTasks), 132, 178, 104, 33);
            Ui.Place(backup, Ui.Button("撤销本批导入", UndoImport), 246, 178, 128, 33);

            y += 260;
            var about = SettingsBlock(scroll, "关于未央  ·  " + Brand.EnglishName, y, w, 113);
            Ui.Place(about, Ui.Text("版本  " + Brand.Version, 10, Ui.Ink), 18, 42, 177, 27);
            Ui.Place(about, Ui.Text("作者  " + Brand.Author, 10, Ui.Ink), 200, 42, w - 218, 27);
            Ui.Place(about, Ui.Text("数据位置  " + store.DirectoryPath, 8.5f, Ui.Dim), 18, 74, w - 36, 24);
            scroll.AutoScrollMinSize = Ui.DeviceSize(0, y + 125);
            scroll.ResumeLayout(true);
        }

        private void AddPreset(Panel parent, int level, int w, int y)
        {
            var plan = store.Data.Preset(level);
            string title = "P" + level;
            var row = Ui.Panel(Ui.Surface);
            Ui.Place(parent, row, 17, y, w - 34, 46);
            row.Paint += (o, e) =>
            {
                using (var line = new Pen(Ui.Blend(Ui.Surface, Ui.Border, .76)))
                    e.Graphics.DrawLine(line, 0, 0, row.Width, 0);
            };
            Ui.Place(row, Ui.Text(title, 11, level < 2 ? Ui.Orange : Ui.Accent, true), 4, 5, 70, 36);
            var enabled = new SwitchBox("", plan.Enabled) { AccessibleName = title + " 启用提醒" };
            Ui.Place(row, enabled, 109, 8, 50, 30);
            var methods = ReminderEditor.Methods;
            var method = Ui.Select(methods.Select(ReminderPlan.MethodLabel).ToArray(), Array.IndexOf(methods, plan.Method));
            method.AccessibleName = title + " 提醒方式";
            method.Enabled = enabled.Checked;
            Ui.Place(row, method, 211, 8, Math.Min(320, w - 423), 30);
            enabled.CheckedChanged += delegate
            {
                if (enabled.Checked == store.Data.Preset(level).Enabled) return;
                if (!RunAction(() => store.Change(data => data.Preset(level).Enabled = enabled.Checked)))
                    enabled.Checked = store.Data.Preset(level).Enabled;
                method.Enabled = enabled.Checked;
            };
            method.SelectedIndexChanged += delegate
            {
                string value = methods[method.SelectedIndex];
                if (value == store.Data.Preset(level).Method) return;
                if (!RunAction(() => store.Change(data => data.Preset(level).Method = value)))
                    method.SelectedIndex = Array.IndexOf(methods, store.Data.Preset(level).Method);
            };
            var edit = new ActionButton("时间与逾期", ButtonStyle.Link, Glyph.Next) { AccessibleName = "编辑 " + title };
            edit.Click += delegate
            {
                edit.Focus();
                var change = ReminderEditor.Edit(this, title + " 提醒预设", store.Data.Preset(level), true);
                if (change == null || !RunAction(() => store.Change(data => data.ReminderPresets[level] = change))) return;
                enabled.Checked = change.Enabled;
                method.SelectedIndex = Array.IndexOf(methods, change.Method);
                method.Enabled = change.Enabled;
            };
            Ui.Place(row, edit, w - 172, 5, 138, 36);
        }

        private string lastCategory, lastTag;

        private void CatalogRow(Panel parent, bool tag, int w, int y)
        {
            string label = tag ? "标签" : "分类";
            var names = tag ? store.Data.Tags : store.Data.Categories;
            var selected = tag ? lastTag : lastCategory;
            var items = names.Count == 0 ? new[] { "暂无" + label } : names.ToArray();
            var choice = Ui.Select(items, Math.Max(0, names.IndexOf(selected)));
            choice.AccessibleName = "管理" + label;
            choice.Enabled = names.Count > 0;
            choice.SelectedIndexChanged += delegate { if (tag) lastTag = choice.Text; else lastCategory = choice.Text; };
            Ui.Place(parent, Ui.Text("任务" + label, 9, Ui.Ink), 20, y, 108, 32);
            Ui.Place(parent, choice, 124, y, w - 427, 32);
            var add = Ui.Button("新增" + label, () => EditName(tag, null));
            var rename = Ui.Button("重命名", () => EditName(tag, choice.Text));
            var remove = Ui.Button("删除", delegate
            {
                string original = choice.Text;
                string effect = tag ? "将从未归档任务中移除此标签。" : "未归档的相关任务将改为未分类。";
                if (AppPrompt.Confirm(this, "删除" + label + "？", "删除「" + original + "」后，" + effect,
                    "删除" + label, Glyph.Trash, true))
                    Mutate(data => data.EditName(tag, original, null));
            });
            rename.Enabled = remove.Enabled = names.Count > 0;
            rename.AccessibleName = "重命名" + label;
            remove.AccessibleName = "删除" + label;
            Ui.Place(parent, add, w - 292, y - 2, 103, 35);
            Ui.Place(parent, rename, w - 180, y - 2, 81, 35);
            Ui.Place(parent, remove, w - 90, y - 2, 70, 35);
        }

        private void EditName(bool tag, string original)
        {
            string label = tag ? "标签" : "分类";
            using (var dialog = new SimpleDialog((original == null ? "新增" : "重命名") + label, 430, 190))
            {
                var input = Ui.Input(original);
                dialog.AddField(label + "名称", input, 56);
                dialog.Shown += delegate { input.Focus(); input.SelectAll(); };
                dialog.ValidateChoice = delegate
                {
                    try
                    {
                        store.Change(data => data.EditName(tag, original, input.Text));
                        return null;
                    }
                    catch (ArgumentException ex) { return ex.Message; }
                    catch (Exception ex) { store.Log(ex); return "保存失败，请重试。"; }
                };
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                if (tag) lastTag = input.Text.Trim(); else lastCategory = input.Text.Trim();
                AfterDataChange();
            }
        }

        private static Panel SettingsBlock(Control parent, string name, int y, int width, int height)
        {
            var group = new SurfacePanel(Ui.Surface);
            group.Name = "Section_" + name;
            var heading = Ui.Text(name, 12, Ui.Ink, true);
            heading.Font = Ui.Typeface(TextRole.Section);
            Ui.Place(group, heading, 20, 8, Math.Min(240, width - 42), 35);
            Ui.Place(parent, group, 0, y, width, height);
            return group;
        }

        private SwitchBox AddSettingCheck(Control parent, string name, bool value, int x, int y, Action<AppData, bool> write)
        {
            var box = new SwitchBox(name, value) { AutoSize = true };
            box.CheckedChanged += delegate
            {
                bool choice = box.Checked;
                if (RunAction(delegate { store.Change(data => write(data, choice)); }))
                {
                    Motion.Reduce = store.Data.ReduceMotion;
                    LayoutSidebarFooter();
                }
            };
            Ui.Place(parent, box, x, y, 255, 29);
            return box;
        }
    }
}
