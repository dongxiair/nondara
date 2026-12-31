using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace nondara
{
    internal sealed partial class MainWindow : Form
    {
        private readonly Store store;
        private readonly EventWaitHandle activation;
        private readonly bool safeMode;
        private readonly bool demoMode;
        private readonly Panel sidebar = Ui.Panel(Ui.Side);
        private readonly Panel main = Ui.Panel(Ui.Back);
        private readonly Dictionary<string, ActionButton> nav = new Dictionary<string, ActionButton>();
        private readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 1000 };
        private readonly NotifyIcon tray = new NotifyIcon();
        private readonly QuickMenu trayMenu = new QuickMenu();
        private readonly QuickMenu petMenu = new QuickMenu();
        private readonly Icon appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? (Icon)SystemIcons.Application.Clone();
        private readonly Bitmap brandArt;
        private readonly Icon urgentIcon;
        private readonly Icon unreadIcon;
        private readonly DesktopWidgets widgets;
        private readonly Dictionary<int, Action> hotkeys = new Dictionary<int, Action>();
        private readonly HashSet<string> selected = new HashSet<string>();
        private TextBox searchBox;
        private MotionLabel flashLabel;
        private DateTime flashUntil;
        private bool zoomNotice;
        private FlowLayoutPanel taskFlow;
        private DateTime nextTrayUpdate = DateTime.MinValue;
        private bool desktopSyncQueued;
        private DateTime selectedDay = DateTime.Today;
        private bool allowExit;
        private bool widgetsHidden;
        private bool desktopEditing;
        private bool shown, sizing;
        private Size renderedSize;
        private readonly System.Diagnostics.Stopwatch lastLayout = new System.Diagnostics.Stopwatch();
        private string page = "home";
        private string query = "";
        private string filter = "全部状态";
        private string sort = "按剩余时间";
        private string categoryFilter = "所有分类";
        private string priorityFilter = "所有优先级";
        private string view = "列表";
        private string selectedId;
        private string notificationFilter = "全部通知";
        private string flash = "";
        private List<TaskItem> lastRows = new List<TaskItem>();
        internal bool StartInTray { get; set; }
        internal bool SkipStartup { get; set; }
        private StartupIntro intro;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr handle, int id, uint modifiers, uint key);
        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr handle, int id);
        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr handle);

        internal MainWindow(Store store, EventWaitHandle activation, bool safeMode, bool demoMode)
        {
            this.store = store;
            this.activation = activation;
            this.safeMode = safeMode;
            this.demoMode = demoMode;
            Motion.Reduce = store.Data.ReduceMotion;
            Ui.SetLight(UsesLightInterface());
            sidebar.BackColor = Ui.Side;
            main.BackColor = Ui.Back;
            Text = Brand.Name;
            Icon = appIcon;
            brandArt = StartupIntro.ReadArtwork(appIcon);
            urgentIcon = BadgeIcon(appIcon, Color.FromArgb(210, 42, 67));
            unreadIcon = BadgeIcon(appIcon, Color.FromArgb(104, 82, 231));
            ForeColor = Ui.Ink;
            BackColor = Ui.Back;
            HandleCreated += delegate { Ui.StyleTitleBar(this); };
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            var workArea = Screen.PrimaryScreen.WorkingArea;
            using (var screen = Graphics.FromHwnd(IntPtr.Zero))
                systemZoom = (int)Math.Round(screen.DpiX * 100 / 96);
            MinimumSize = new Size(Math.Min(980, workArea.Width), Math.Min(690, workArea.Height));
            double room = Math.Min(workArea.Width / 1296d, workArea.Height / 860d);
            double initial = Math.Min(systemZoom / 100d, Math.Max(1, room * .9));
            Size = new Size(Math.Min((int)(1296 * initial), workArea.Width), Math.Min((int)(860 * initial), workArea.Height));
            Ui.Zoom = CurrentZoom();
            Font = Ui.Font(9);
            sidebar.Dock = DockStyle.Left;
            sidebar.Width = Ui.Px(210);
            sidebar.Paint += DrawSidebar;
            main.Dock = DockStyle.Fill;
            Controls.Add(main);
            Controls.Add(sidebar);
            BuildSidebar();
            tray.Text = Brand.Name;
            tray.Icon = appIcon;
            tray.ContextMenuStrip = trayMenu;
            tray.Visible = !demoMode;
            tray.DoubleClick += delegate { OpenCenter(); };
            tray.BalloonTipClicked += delegate { OpenCenter(); Navigate("notices"); };
            trayMenu.Opening += delegate(object sender, System.ComponentModel.CancelEventArgs args) { BuildTray(); args.Cancel = false; };
            trayMenu.Opened += delegate
            {
                var area = Screen.FromRectangle(trayMenu.Bounds).WorkingArea;
                trayMenu.OpenChildrenTo(trayMenu.Left - area.Left > area.Right - trayMenu.Right);
            };
            widgets = safeMode ? null : new DesktopWidgets(OpenTask, Complete, SavePlacement, AddTask, HideTaskWidget, TogglePanel, ChangePanelTask);
            clock.Tick += delegate { ClockTick(); };
            ResizeBegin += delegate { sizing = true; DismissIntro(); };
            LocationChanged += delegate { PlaceCompanion(); };
            ResizeEnd += delegate
            {
                sizing = false;
                if (Visible && renderedSize != ClientSize) Render();
                PlaceCompanion();
            };
            Resize += delegate
            {
                if (WindowState == FormWindowState.Minimized) { DismissIntro(); PlaceCompanion(); return; }
                PlaceCompanion();
                if (!shown || !Visible || renderedSize == ClientSize) return;
                DismissIntro();
                if (!sizing || lastLayout.ElapsedMilliseconds >= 50) Render();
            };
            sidebar.Resize += delegate { LayoutSidebarFooter(); };
            Load += delegate
            {
                // Cover the client before the window is visible, so there is no flash of the sidebar.
                if (!StartInTray && !SkipStartup && (!safeMode || demoMode)) ShowIntro();
            };
            VisibleChanged += delegate
            {
                if (!Visible) DismissIntro();
                else if (demoMode) tray.Visible = false;
                PlaceCompanion();
            };
            Shown += delegate
            {
                shown = true;
                if (!demoMode) BindHotkeys();
                if (demoMode && AllowPetPreview && !StartInTray && !SkipStartup && store.Data.PetVisible)
                    previewCat = true;
                if (StartInTray) Hide();
                SyncDesktop();
                ClockTick();
                if (!String.IsNullOrWhiteSpace(store.RecoveryStatus)) SetFlash(store.RecoveryStatus, true);
                if (!StartInTray)
                {
                    Render();
                    if (intro != null) PlayIntro();
                    else nav[page].Select();
                }
                clock.Start();
            };
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (allowExit || e.CloseReason != CloseReason.UserClosing) return;
                e.Cancel = true;
                if (demoMode && (!AllowPetPreview || companion == null || companion.Faulted)) ExitImmediately();
                else CloseToTray();
            };
            FormClosed += delegate
            {
                clock.Dispose();
                foreach (int key in hotkeys.Keys) UnregisterHotKey(Handle, key);
                if (widgets != null) widgets.Dispose();
                DisposeCompanion();
                tray.Dispose();
                trayMenu.Dispose();
                petMenu.Dispose();
                unreadIcon.Dispose();
                urgentIcon.Dispose();
                brandArt.Dispose();
                appIcon.Dispose();
            };
            KeyPreview = true;
            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Control && e.KeyCode == Keys.F)
                {
                    if ((page == "ledger" || page == "journal" || page == "archive" || page == "trash") && searchBox != null)
                    { searchBox.Focus(); searchBox.SelectAll(); }
                    else ShowSearch();
                    e.SuppressKeyPress = true;
                }
                if (e.Control && e.KeyCode == Keys.N)
                {
                    if (page == "ledger") EditLedgerEntry(null);
                    else if (page == "journal") EditJournal(null);
                    else if (!ViewingGantt) AddTask();
                    e.SuppressKeyPress = true;
                }
            };
        }

        private void ShowIntro()
        {
            if (intro != null || !Motion.Enabled || WindowState == FormWindowState.Minimized) return;
            if (companion != null) companion.WaitForIntro();
            intro = new StartupIntro(sidebar, main, brandArt, DismissIntro);
            intro.Bounds = ClientRectangle;
            Controls.Add(intro);
            intro.BringToFront();
            if (shown) PlayIntro();
        }

        private void PlayIntro()
        {
            // Shown has now reserved the pet's actual space in the sidebar.
            if (companion != null) companion.JoinIntro(intro, RectangleToClient(CatLaunchSlot()));
            intro.Play();
        }

        private void DismissIntro()
        {
            if (intro == null) return;
            var overlay = intro;
            intro = null;
            overlay.Dispose();
            if (Disposing || allowExit) return;
            if (Visible && WindowState != FormWindowState.Minimized) nav[page].Select();
            PlaceCompanion();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (companion != null && companion.Entering && keyData == Keys.Escape)
            {
                companion.FinishEntrance();
                return true;
            }
            if (intro != null)
            {
                DismissIntro();
                if (keyData == Keys.Escape || keyData == Keys.Enter || keyData == Keys.Space) return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void BindHotkeys()
        {
            Register(Keys.N, AddTask);
            Register(Keys.T, OpenCenter);
            Register(Keys.H, ToggleWidgets);
            Register(Keys.E, ToggleEditing);
            Register(Keys.M, ToggleDnd);
            Register(Keys.I, delegate { OpenCenter(); Navigate("notices"); });
            Register(Keys.F, ShowSearch);
            Register(Keys.U, ShowUrgent);
        }

        private void Register(Keys key, Action action)
        {
            int id = (int)key;
            if (RegisterHotKey(Handle, id, 0x4003, (uint)key)) hotkeys[id] = action;
            else SetFlash("全局快捷键 Ctrl+Alt+" + key + " 已被其他应用占用。", true);
        }

        protected override void WndProc(ref Message m)
        {
            Action action;
            if (m.Msg == 0x0312 && hotkeys.TryGetValue(m.WParam.ToInt32(), out action))
            {
                DismissIntro();
                BeginInvoke(action);
                return;
            }
            base.WndProc(ref m);
        }

        private void ClockTick()
        {
            DateTime now = DateTime.UtcNow;
            if (activation.WaitOne(0)) OpenCenter();
            // The existing timer runs even in the tray. Defer repainting behind modal editors.
            if (store.Data.Theme == "system" && Enabled && UsesLightInterface() != Ui.IsLight)
            {
                Render();
                SyncDesktop();
            }
            if (demoMode)
            {
                if (previewCat) SyncCompanion(now);
                RefreshReadings();
                return;
            }
            try
            {
                int before = store.Data.Tasks.Count;
                int noticeCount = store.Data.Notices.Count;
                List<Notice> notices = store.Tick(now);
                if (noticeCount != store.Data.Notices.Count || before != store.Data.Tasks.Count || notices.Count != 0)
                {
                    SyncDesktop();
                    if (Visible && (page == "notices" || before != store.Data.Tasks.Count)) Render();
                }
                else SyncCompanion(now);
                Deliver(notices);
                CheckBackupStatus();
                if (widgets != null) widgets.Tick(now);
                RefreshReadings();
                if (now >= nextTrayUpdate)
                {
                    int unread = store.Data.Notices.Count(item => !item.Read);
                    int urgent = store.Data.Tasks.Count(item => IsOpen(item) && item.DueUtc - now <= TimeSpan.FromHours(1));
                    tray.Text = Brand.Name + (unread > 0 ? " · " + unread + " 条未读" : "")
                        + (urgent > 0 ? " · " + urgent + " 项紧急" : "");
                    tray.Icon = urgent > 0 ? urgentIcon : unread > 0 ? unreadIcon : appIcon;
                    nextTrayUpdate = now.AddSeconds(15);
                }
            }
            catch (Exception exception)
            {
                store.Log(exception);
                SetFlash("后台保存失败，已保留上次保存的数据。", true);
            }
        }

        private static Icon BadgeIcon(Icon baseIcon, Color color)
        {
            using (var bitmap = new Bitmap(32, 32))
            using (var graphics = Graphics.FromImage(bitmap))
            using (var dot = new SolidBrush(color))
            {
                graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                graphics.DrawIcon(baseIcon, new Rectangle(0, 0, 32, 32));
                graphics.FillEllipse(Brushes.White, 19, 19, 12, 12);
                graphics.FillEllipse(dot, 21, 21, 8, 8);
                IntPtr handle = bitmap.GetHicon();
                try { return (Icon)Icon.FromHandle(handle).Clone(); }
                finally { DestroyIcon(handle); }
            }
        }

        private void BuildTray()
        {
            BuildShortcuts(trayMenu,false);
        }

        private void ShowPetMenu()
        {
            if (companion == null || petMenu.Visible) return;
            BuildShortcuts(petMenu,true);
            // Keep the pet visible and use the monitor it is actually on.
            var body = companion.Bounds;
            var work = Screen.FromRectangle(body).WorkingArea;
            var size = petMenu.GetPreferredSize(Size.Empty);
            bool left = body.Left-work.Left > work.Right-body.Right;
            petMenu.OpenChildrenTo(left);
            int x = left ? body.Left-size.Width-Ui.Px(4) : body.Right+Ui.Px(4);
            int y = body.Top+(body.Height-size.Height)/2;
            petMenu.Show(DesktopCat.Constrain(new Point(x,y),size,work));
        }

        private void BuildShortcuts(QuickMenu menu, bool fromPet)
        {
            menu.SuspendLayout();
            menu.ResetItems();
            var more = new QuickMenu(182);
            if (companion != null && companion.CanPlay)
            {
                var actions = CatActivities.Menu(action =>
                {
                    if (companion != null && companion.CanPlay) companion.PlayAction(action);
                });
                (fromPet ? menu : more).Group("和" + Brand.Pet + "玩",Glyph.Paw,actions);
            }
            menu.Command("任务中心",Glyph.Home,OpenCenter);
            menu.Command("新建任务",Glyph.Add,AddTask);
            DateTime now = DateTime.UtcNow;
            var upcoming = store.Data.Tasks.Where(IsOpen).OrderBy(t => t.CountdownTarget(now)).Take(5).ToList();
            var schedule = new QuickMenu(upcoming.Count>0 ? 268 : 166);
            schedule.Command("近期任务",Glyph.Tasks,ShowUrgent);
            schedule.Command("课程表",Glyph.Book,delegate
            {
                OpenCenter();
                showCourseList = false;
                selectedDay = DateTime.Today;
                Navigate("courses");
            });
            if (upcoming.Count>0) schedule.Divide();
            foreach (var task in upcoming)
            {
                var target = task.CountdownTarget(now).ToLocalTime();
                string phase = task.State(now) == "pending" ? "开始" : task.DueUtc <= now ? "逾期" : "截止";
                schedule.Command(task.Title,Glyph.Clock,()=>OpenTask(task.Id),
                    phase + " " + target.ToString(target.Date==DateTime.Today ? "HH:mm" : "MM.dd"));
            }
            menu.Group("近期安排",Glyph.Calendar,schedule);
            if (widgets != null)
            {
                more.Command(widgetsHidden ? "显示桌面组件" : "隐藏桌面组件",Glyph.Desktop,ToggleWidgets);
                more.Command(desktopEditing ? "退出桌面编辑" : "编辑桌面布局",Glyph.Edit,ToggleEditing);
            }
            if (CanShowCat) more.Command((store.Data.PetVisible ? "隐藏" : "显示") + Brand.Pet,
                store.Data.PetVisible ? Glyph.EyeOff : Glyph.Paw,TogglePet);
            more.Command(store.Data.Dnd ? "关闭免打扰" : "开启免打扰",Glyph.Moon,ToggleDnd);
            more.Command("设置",Glyph.Settings,delegate { OpenCenter(); Navigate("settings"); });
            menu.Group("更多操作",Glyph.More,more);
            var exit = fromPet ? more : menu;
            exit.Divide();
            exit.Command("退出未央",Glyph.Power,RequestExit);
            menu.ResumeLayout(true);
        }

        private void RequestExit()
        {
            if (!demoMode && store.Data.AutoBackup)
            {
                if (store.Data.AskOnExit())
                {
                    var decision = AppPrompt.AskBackup(this);
                    if (decision == DialogResult.Cancel) return;
                    if (decision == DialogResult.Yes && !RunAction(() => store.Backup(store.Data.BackupFolder))) return;
                }
                else store.RunScheduledBackup(DateTime.UtcNow);
                if (!String.IsNullOrEmpty(store.BackupStatus) &&
                    !AppPrompt.Confirm(this, "备份提示", store.BackupStatus, "仍然退出", Glyph.Alert, true)) return;
            }
            ExitImmediately();
        }

        internal void ExitImmediately()
        {
            allowExit = true;
            Close();
        }

        private void OpenCenter()
        {
            DismissIntro();
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            if (main.Controls.Count == 0 || renderedSize != ClientSize) Render();
            PlaceCompanion();
        }

        private void Navigate(string next)
        {
            if (page == "settings" && next != page) pendingZoom = null;
            if (next != page && flashUntil != DateTime.MaxValue) flash = "";
            page = next;
            selected.Clear();
            Render();
        }

        private bool UsesLightInterface()
        {
            return WidgetFace.ThemeIsLight(store.Data.Theme);
        }

        private void SetTheme(string theme)
        {
            if (store.Data.Theme == theme) return;
            if (!RunAction(delegate { store.Change(data => data.Theme = theme); })) { Render(); return; }
            Render();
            SyncDesktop();
        }

        private void ShowSearch()
        {
            OpenCenter();
            if (page != "tasks") Navigate("tasks");
            if (searchBox != null) { searchBox.Focus(); searchBox.SelectAll(); }
        }

        private void ShowUrgent()
        {
            OpenCenter();
            filter = "全部状态";
            query = "";
            categoryFilter = "所有分类";
            priorityFilter = "所有优先级";
            sort = "按剩余时间";
            view = "列表";
            DateTime now = DateTime.UtcNow;
            selectedId = previewId = store.Data.Tasks.Where(IsOpen).OrderBy(t => t.CountdownTarget(now)).Select(t => t.Id).FirstOrDefault();
            Navigate("tasks");
        }

        private void ToggleWidgets()
        {
            widgetsHidden = !widgetsHidden;
            SyncDesktop();
            SetFlash(widgetsHidden ? "桌面组件已临时隐藏，提醒继续运行。" : "已恢复桌面组件。");
            if (Visible && page == "settings") Render();
        }

        private void ToggleEditing()
        {
            desktopEditing = !desktopEditing;
            if (desktopEditing) widgetsHidden = false;
            SyncDesktop();
            SetFlash(desktopEditing ? "桌面编辑已开启，可拖动组件或从右下角缩放。" : "桌面组件位置已锁定。");
            if (Visible && page == "settings") Render();
        }

        private void ToggleDnd()
        {
            if (RunAction(delegate { store.Change(d => d.Dnd = !d.Dnd); }))
            {
                SyncCompanion(DateTime.UtcNow);
                SetFlash(store.Data.Dnd ? "免打扰已开启。" : "免打扰已关闭。");
                if (Visible && (page == "settings" || page == "notices")) Render();
            }
        }

        private Button undoPlacementButton;
        private void SyncDesktop()
        {
            if (undoPlacementButton != null && !undoPlacementButton.IsDisposed)
                undoPlacementButton.Enabled = moveHistory.Count > 0;
            if (widgets != null) widgets.Sync(store.Data, widgetsHidden, desktopEditing, DateTime.UtcNow);
            SyncCompanion(DateTime.UtcNow);
            LayoutSidebarFooter();
        }

        private void SavePlacement(string id, WidgetPlacement placement)
        {
            WidgetPlacement previous = null;
            if (!RunAction(delegate
            {
                store.Change(data =>
                {
                    var layout = data.Layouts.FirstOrDefault(l => l.Id == data.ActiveLayout);
                    var positions = layout == null ? data.Placements : layout.Placements;
                    positions.TryGetValue(id, out previous);
                    positions[id] = placement;
                });
            })) return;
            moveHistory.Push(new KeyValuePair<string, WidgetPlacement>(id, previous));
            if (undoPlacementButton != null && !undoPlacementButton.IsDisposed) undoPlacementButton.Enabled = true;
            if (desktopSyncQueued || !IsHandleCreated) return;
            desktopSyncQueued = true;
            BeginInvoke(new Action(delegate { desktopSyncQueued = false; SyncDesktop(); }));
        }

        private void TogglePanel(string id)
        {
            Mutate(data =>
            {
                var panel = data.Panels.FirstOrDefault(p => p.Id == id);
                if (panel != null) panel.Collapsed = !panel.Collapsed;
            });
        }

        private void HideTaskWidget(string id)
        {
            Mutate(data =>
            {
                var task = data.Tasks.FirstOrDefault(t => t.Id == id);
                if (task != null && IsOpen(task)) task.Desktop = false;
            });
        }

        private void Complete(string id)
        {
            var task = store.Data.Tasks.Find(t => t.Id == id);
            if (task == null || !IsOpen(task)) return;
            if (RunAction(delegate { store.Complete(id, DateTime.UtcNow); }))
            {
                AfterDataChange();
                if (companion != null) companion.Celebrate();
                if (task.Type != "repeat") { SetFlash("任务已归档。"); return; }
                string series = String.IsNullOrEmpty(task.SeriesId) ? task.Id : task.SeriesId;
                var next = store.Data.Tasks.Find(t => IsOpen(t) && t.SeriesId == series && t.Sequence == task.Sequence + 1);
                if (next == null) SetFlash("本期已归档。");
                else SetFlash(next.StartUtc > DateTime.UtcNow ? "本期已归档，下期 " + FormatDate(next.StartUtc) + " 开始。" : "本期已归档，下一期已开始。");
            }
        }

        private void Mutate(Action<AppData> edit)
        {
            if (RunAction(delegate { store.Change(edit); })) AfterDataChange();
        }

        private void AfterDataChange()
        {
            SyncDesktop();
            if (Visible) Render();
        }

        private bool RunAction(Action action)
        {
            try
            {
                action();
                return true;
            }
            catch (Exception exception)
            {
                store.Log(exception);
                AppPrompt.Info(Form.ActiveForm ?? this, "操作未完成", exception.Message, Glyph.Alert);
                return false;
            }
        }

        private void SetFlash(string value, bool persistent = false, bool zoom = false)
        {
            zoomNotice = zoom;
            flash = value;
            flashUntil = persistent ? DateTime.MaxValue : DateTime.UtcNow.AddSeconds(6);
            if (flashLabel != null && !flashLabel.IsDisposed) flashLabel.Reveal(value);
        }

        private static bool IsOpen(TaskItem task)
        {
            return !task.CompletedUtc.HasValue && !task.DeletedUtc.HasValue;
        }
    }
}
