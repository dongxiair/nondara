using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace nondara
{
    internal sealed partial class MainWindow
    {
        private DesktopCat companion;
        private readonly PetInbox inbox = new PetInbox();
        private bool petFault, previewCat;
        internal bool AllowPetPreview { get; set; }
        private bool CanShowCat { get { return !safeMode || (demoMode && AllowPetPreview && previewCat); } }
        private string lastBackupProblem = "";

        // Read the live navigation controls after layout. The UI zoom and the
        // desktop DPI can differ, so convert to screen coordinates exactly once.
        internal Rectangle CatLaunchSlot()
        {
            if (!nav.ContainsKey("trash") || !nav.ContainsKey("settings")) return Rectangle.Empty;
            var top = nav["trash"].Bottom;
            var bottom = nav["settings"].Top;
            int pad = Math.Min(Ui.Px(10),Math.Max(0,(bottom-top)/8));
            if (bottom<=top || sidebar.Width<=2*pad) return Rectangle.Empty;
            return sidebar.RectangleToScreen(Rectangle.FromLTRB(pad,top+pad,sidebar.Width-pad,bottom-pad));
        }

        private void PlaceCompanion()
        {
            if (companion == null || !shown || allowExit || Disposing || IsDisposed || intro != null) return;
            bool open = Visible && WindowState != FormWindowState.Minimized;
            // WM_ENTERSIZEMOVE covers title-bar drags as well as resizing.
            // Keep the cat where it is until the final client layout is known.
            if (open && sizing && companion.InSidebar && companion.ActiveNotice==null) return;
            companion.Place(this,open ? CatLaunchSlot() : Rectangle.Empty);
        }

        private void CloseToTray()
        {
            if (!Visible) return;
            // Print before hiding. Launch detaches the owned pet so Hide cannot
            // hide it as well. No delayed callback can close a reopened manager.
            if (intro == null && WindowState != FormWindowState.Minimized &&
                companion != null && companion.InSidebar)
            {
                try { companion.Launch(this); }
                catch (Exception error)
                {
                    companion.FinishEntrance();
                    store.Log(error);
                }
            }
            if (demoMode)
            {
                tray.Text = Brand.Name + " · 预览";
                tray.Visible = true;
            }
            if (companion != null && companion.Entering) Ui.HideBehindFold(this);
            else Hide();
        }

        private void DisposeCompanion()
        {
            if (companion != null) companion.Dispose();
            companion = null;
        }

        private void FallbackNotices()
        {
            foreach (var message in inbox.Drain()) SystemReminder(message);
        }

        private void PetFailed(Exception error)
        {
            petFault = true;
            store.Log(error);
            FallbackNotices();
            SetFlash("无法显示" + Brand.Pet + "，已改用系统通知。", true);
        }

        private void SyncCompanion(DateTime now)
        {
            if ((demoMode && !previewCat) || allowExit || IsDisposed) return;
            var data = store.Data;
            inbox.Refresh(data, now);
            if (!data.WantsPet() || !CanShowCat || petFault) FallbackNotices();
            if (!data.PetVisible || !CanShowCat || petFault)
            {
                bool wasVisible = companion != null;
                DisposeCompanion();
                if (wasVisible && Visible) LayoutSidebarFooter();
                if (!data.PetVisible) petFault = false;
                return;
            }
            try
            {
                if (companion == null)
                {
                    companion = new DesktopCat(systemZoom);
                    if (intro != null)
                    {
                        companion.WaitForIntro();
                        // Configure can immediately deliver a reminder. Its first
                        // frame also belongs to the sidebar, even during startup.
                        if (Visible) companion.Place(this,CatLaunchSlot());
                    }
                    else if (Visible) LayoutSidebarFooter();
                    companion.PositionSaved += point => RunAction(() => store.Change(d => { d.PetX = point.X; d.PetY = point.Y; }));
                    companion.ContextRequested += ShowPetMenu;
                    companion.OpenRequested += OpenCenter;
                    companion.Invoked += CatAction;
                    companion.Failed += PetFailed;
                }
                companion.Configure(data);
                bool quiet = data.IsQuiet(now);
                bool urgent = data.WantsPet() && data.Tasks.Any(t => IsOpen(t) && (!quiet || t.DndException) &&
                    NeedsAttention(t, now, data));
                companion.Display(inbox.Current, inbox.Count, urgent);
            }
            catch (Exception error) { PetFailed(error); DisposeCompanion(); }
        }

        private static bool NeedsAttention(TaskItem task, DateTime now, AppData data)
        {
            var plan = data.PlanFor(task);
            if (!plan.Enabled || !plan.NotifySystem() || data.Snoozed.Any(s => s.TaskId == task.Id && s.AtUtc > now)) return false;
            return task.DueUtc <= now || (task.Priority <= 1 && task.DueUtc-now <= TimeSpan.FromHours(1)) ||
                Dial.Read(task,now,data).Urgency == "red";
        }

        private void TogglePet()
        {
            if (!RunAction(() => store.Change(d => d.PetVisible = !d.PetVisible))) return;
            SyncCompanion(DateTime.UtcNow);
            if (Visible && page == "settings") Render();
        }

        private void SystemReminder(Notice notice)
        {
            if (demoMode || !tray.Visible) return;
            try { tray.ShowBalloonTip(5500, Brand.Name, notice.Text, ToolTipIcon.Info); }
            catch (Exception error)
            {
                store.Log(error);
                SetFlash("系统通知不可用，提醒已保存在通知中心。", true);
            }
        }

        private void Deliver(List<Notice> notices)
        {
            if (notices.Count == 0) return;
            var now = DateTime.UtcNow;
            var data = store.Data;
            bool canShow = data.WantsPet() && companion != null && !petFault &&
                (companion.WaitingForIntro || companion.CanNotify());
            bool redraw = false;
            foreach (var notice in notices)
            {
                if (notice.Suppressed || notice.Read) continue;
                if (notice.CourseId == null)
                {
                    var task = data.Tasks.Find(t => t.Id == notice.TaskId);
                    if (task == null || !IsOpen(task)) continue;
                    var plan = data.PlanFor(task);
                    if (!plan.Enabled) continue;
                    if (plan.PlaySound()) System.Media.SystemSounds.Asterisk.Play();
                    if (!plan.NotifySystem()) continue;
                }
                bool offered = canShow && inbox.Offer(notice,data,now);
                redraw |= offered;
                if (data.NeedsSystem(offered)) SystemReminder(notice);
            }
            // Paint once, even when a batch of missed deadlines arrives together.
            // A rendering failure drains pet-only events through FallbackNotices.
            if (redraw) SyncCompanion(now);
        }

        private void VisitNotice(Notice n)
        {
            if (n.CourseId == null)
            {
                if (!String.IsNullOrWhiteSpace(n.TaskId)) OpenTask(n.TaskId);
                return;
            }
            OpenCenter();
            var item = store.Data.Courses.Find(c => c.Id == n.CourseId);
            showCourseList = false;
            if (n.CourseStartUtc.HasValue) selectedDay = n.CourseStartUtc.Value.ToLocalTime().Date;
            Navigate("courses");
            if (item == null) SetFlash("该课程已删除。");
            else EditCourse(item, selectedDay);
        }

        private void CatAction(PetMessage message, PetAction action)
        {
            if (message == null || message != inbox.Current) return;
            if (action == PetAction.Snooze)
            {
                bool scheduled = false;
                if (!RunAction(() => scheduled = store.SnoozeNotice(message.Source,DateTime.UtcNow.AddMinutes(message.DelayMinutes),message.Ids))) return;
                if (!scheduled)
                {
                    if (message.Lesson) SetFlash("课程即将结束，无法延后提醒。");
                    SyncCompanion(DateTime.UtcNow);
                    return;
                }
            }
            else if (action != PetAction.None)
            {
                if (action == PetAction.Complete)
                {
                    if (message.Lesson) return;
                    Complete(message.Source.TaskId);
                    if (store.Data.Tasks.Any(t => t.Id == message.Source.TaskId && IsOpen(t))) return;
                }
                if (!RunAction(() => store.Change(d =>
                {
                    foreach (var note in d.Notices.Where(n => message.Ids.Contains(n.Id))) note.Read = true;
                }))) return;
            }
            inbox.Remove(message);
            SyncCompanion(DateTime.UtcNow);
            if (Visible && page == "notices") Render();
            if (action == PetAction.Details) VisitNotice(message.Source);
        }

        private void CheckBackupStatus()
        {
            if (!store.Data.AutoBackup || String.IsNullOrEmpty(store.BackupStatus))
            {
                lastBackupProblem = "";
                return;
            }
            if (lastBackupProblem == store.BackupStatus) return;
            lastBackupProblem = store.BackupStatus;
            SetFlash(lastBackupProblem, true);
        }
    }
}
