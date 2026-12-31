using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace nondara
{
    public sealed partial class AppData
    {
        public bool PetVisible = true, PetMotion = true, PetLocked;
        public int PetActivity = 1, DialMotion = 1; // quiet/economy, balanced, lively
        public int? PetX, PetY;
        public string VisualChannel = "pet";
        public bool ConfirmExitBackup;

        public bool AskOnExit() { return AutoBackup && ConfirmExitBackup; }
        public bool WantsPet() { return PetVisible && VisualChannel != "system"; }
        public bool NeedsSystem(bool onPet) { return !onPet || VisualChannel != "pet"; }

        internal void NormalizeCompanion()
        {
            if (VisualChannel != "pet" && VisualChannel != "system" && VisualChannel != "both") VisualChannel = "pet";
            PetActivity = Math.Max(0, Math.Min(2, PetActivity));
            DialMotion = Math.Max(0, Math.Min(2, DialMotion));
            if (!CourseReminders) Snoozed.RemoveAll(r => r.CourseId != null);
            else Snoozed.RemoveAll(r => r.CourseId != null && FindSession(r.CourseId, r.CourseStartUtc) == null);
        }

        public Course FindSession(string id, DateTime? startUtc)
        {
            if (id == null || !startUtc.HasValue) return null;
            var course = Courses.Find(c => c.Id == id);
            if (course == null) return null;
            var day = startUtc.Value.ToLocalTime().Date;
            if ((int)day.DayOfWeek != course.Weekday % 7 || !course.Weeks.Contains(course.WeekAt(day))) return null;
            return day.AddMinutes(course.StartMinute).ToUniversalTime() == startUtc.Value ? course : null;
        }

        public static DateTime ClassEnd(Course course, DateTime startUtc)
        {
            return startUtc.ToLocalTime().Date.AddMinutes(course.EndMinute).ToUniversalTime();
        }
    }

    internal sealed class PetMessage
    {
        internal Notice Source;
        internal readonly List<string> Ids = new List<string>();
        internal string Title, Detail;
        internal bool Urgent, AlsoSystem;
        internal int DelayMinutes = 5;
        internal bool Lesson { get { return Source.CourseId != null; } }

        internal bool SameEvent(Notice n)
        {
            return Lesson ? n.CourseId == Source.CourseId && Source.CourseStartUtc == n.CourseStartUtc
                : n.TaskId != null && n.TaskId == Source.TaskId;
        }

        internal bool Update(AppData data, DateTime now)
        {
            if (Lesson)
            {
                var item = data.FindSession(Source.CourseId, Source.CourseStartUtc);
                if (!data.CourseReminders || item == null || data.IsQuiet(now)) return false;
                var at = Source.CourseStartUtc.Value;
                var end = AppData.ClassEnd(item, at);
                if (now >= end) return false;
                DelayMinutes = end - now > TimeSpan.FromMinutes(5) ? 5 : end - now > TimeSpan.FromMinutes(1) ? 1 : 0;
                Title = item.Name;
                Detail = (at > now ? (at.ToLocalTime().Date > now.ToLocalTime().Date ? "明天 " : "上课 ") : "上课中  ") + at.ToLocalTime().ToString("HH:mm") + "   " + item.Place();
                Urgent = at - now <= TimeSpan.FromMinutes(3);
                return true;
            }
            var task = data.Tasks.Find(t => t.Id == Source.TaskId);
            if (task == null || task.CompletedUtc.HasValue || task.DeletedUtc.HasValue || (data.IsQuiet(now) && !task.DndException))
                return false;
            var plan = data.PlanFor(task);
            if (!plan.Enabled || !plan.NotifySystem()) return false;
            Title = task.Title;
            var dial = Dial.Read(task, now, data);
            Urgent = dial.Urgency == "red" || task.DueUtc <= now;
            Detail = (dial.UntilStart ? "距开始 " : dial.Status == "overdue" ? "已逾期 " : "还剩 ") +
                dial.Value + dial.Unit + dial.Minor + dial.MinorUnit;
            return true;
        }
    }

    // Distinct tasks queue in arrival order. A burst of notifications for a single
    // occurrence shares one bubble and the user can acknowledge the burst at once.
    internal sealed class PetInbox
    {
        private readonly List<PetMessage> messages = new List<PetMessage>();
        internal PetMessage Current { get { return messages.FirstOrDefault(); } }
        internal int Count { get { return messages.Count; } }

        internal bool Offer(Notice n, AppData data, DateTime now)
        {
            if (n == null || n.Read || n.Suppressed || !data.WantsPet()) return false;
            var existing = messages.Find(m => m.SameEvent(n));
            var message = existing ?? new PetMessage { Source = n };
            if (!message.Update(data, now)) return false;
            if (!message.Ids.Contains(n.Id)) message.Ids.Add(n.Id);
            message.AlsoSystem = data.NeedsSystem(true);
            if (existing == null) messages.Add(message);
            return true;
        }

        internal void Remove(PetMessage active) { messages.Remove(active); }

        internal void Refresh(AppData data, DateTime now)
        {
            if (Count == 0) return;
            var unread = new HashSet<string>(data.Notices.Where(n => !n.Read).Select(n => n.Id));
            messages.RemoveAll(m => !m.Ids.Any(unread.Contains) || !m.Update(data, now));
        }

        internal List<Notice> Drain()
        {
            var fallback = messages.Where(m => !m.AlsoSystem).Select(m => m.Source).ToList();
            messages.Clear();
            return fallback;
        }
    }

    public sealed partial class Store
    {
        // Store the occurrence, not just the recurring class. Editing the timetable
        // cannot redirect a snooze to a different week or to the new start time.
        public bool SnoozeNotice(Notice source, DateTime due, IList<string> associated = null)
        {
            due = Utc(due);
            lock (gate)
            {
                if (source == null) return false;
                if (source.CourseId != null)
                {
                    var course = Data.FindSession(source.CourseId, source.CourseStartUtc);
                    if (!Data.CourseReminders || course == null || due >= AppData.ClassEnd(course, source.CourseStartUtc.Value))
                        return false;
                }
                else if (!CanRemind(Data, Data.Tasks.Find(t => t.Id == source.TaskId))) return false;
                Change(data =>
                {
                    foreach (var note in data.Notices)
                        if (note.Id == source.Id || (associated != null && associated.Contains(note.Id))) note.Read = true;
                    data.Snoozed.Add(new SnoozedReminder { TaskId = source.TaskId, CourseId = source.CourseId,
                        CourseStartUtc = source.CourseStartUtc, AtUtc = due });
                });
                return true;
            }
        }

        private static void CollectClasses(AppData data, DateTime now, List<SnoozedReminder> snoozed, List<Notice> events)
        {
            if (!data.CourseReminders || data.Courses.Count == 0) return;
            var local = now.ToLocalTime();
            var today = local.Date;
            // Check today and the lead-time horizon, including the midnight boundary.
            var through = (Add(now, TimeSpan.FromMinutes(data.CourseLeadMinutes)) ?? DateTime.MaxValue).ToLocalTime().Date;
            foreach (var course in data.Courses)
            {
                if (course.Weekday % 7 != (int)today.DayOfWeek && today == through) continue;
                foreach (var day in course.Dates(today, through))
                {
                    var start = day.AddMinutes(course.StartMinute).ToUniversalTime();
                    var trigger = start.AddMinutes(-data.CourseLeadMinutes);
                    if (trigger > now || now - start >= TimeSpan.FromMinutes(1)) continue;
                    string id = "course/" + course.Id + "/" + start.Ticks.ToString(CultureInfo.InvariantCulture);
                    if (!data.FiredEventKeys.ContainsKey(id))
                        events.Add(ClassNotice(course, start, trigger, id, false));
                }
            }
            foreach (var later in snoozed.Where(r => r.CourseId != null))
            {
                var course = data.FindSession(later.CourseId, later.CourseStartUtc);
                if (course == null || now >= AppData.ClassEnd(course, later.CourseStartUtc.Value)) continue;
                string id = "class-snooze/" + later.Id;
                if (!data.FiredEventKeys.ContainsKey(id))
                    events.Add(ClassNotice(course, later.CourseStartUtc.Value, later.AtUtc, id, true));
            }
        }

        private static Notice ClassNotice(Course course, DateTime start, DateTime at, string id, bool later)
        {
            return new Notice { Id = id, CourseId = course.Id, CourseStartUtc = start, AtUtc = at,
                Kind = later ? "class-snooze" : "course", Text = "上课提醒 · " + course.Name + "  " +
                start.ToLocalTime().ToString("MM/dd HH:mm") + (course.Place() == "" ? "" : "  " + course.Place()) };
        }

        private static void ReleaseClass(AppData data, Notice notice, DateTime now, List<Notice> delivered)
        {
            var course = data.FindSession(notice.CourseId, notice.CourseStartUtc);
            if (!data.CourseReminders || course == null || notice.Read) return;
            var start = notice.CourseStartUtc.Value;
            bool later = notice.Kind == "class-snooze";
            if (later ? now >= AppData.ClassEnd(course, start) : now - start >= TimeSpan.FromMinutes(1)) return;
            notice.Text = ClassNotice(course, start, notice.AtUtc, notice.Id, later).Text;
            notice.Delivered = true;
            notice.DeliveryStatus = "ready";
            notice.Suppressed = false;
            delivered.Add(notice);
        }
    }
}
