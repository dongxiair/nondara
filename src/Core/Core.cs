using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace nondara
{
    public sealed class TaskItem
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Title = "";
        public string Category = "";
        public string Notes = "";
        public string Tags = "";
        public string Links = "";
        public string Subtasks = "";
        public string Type = "deadline";
        public string Unit = "auto";
        public string DialStyle = "standard";
        public string ReminderMethod = "";
        public string Repeat = "none";
        public string RepeatTrigger = "complete";
        public string Color = "";
        public DateTime StartUtc = DateTime.UtcNow;
        public DateTime DueUtc = DateTime.UtcNow.AddDays(1);
        public DateTime CreatedUtc = DateTime.UtcNow;
        public DateTime? CompletedUtc;
        public DateTime? DeletedUtc;
        public int Priority = 2;
        public bool Desktop = true;
        public bool Mute;
        public bool RemainingProgress;
        public bool DndException;
        public List<ReminderRule> Reminders;
        // Preserve the rules in effect on completion even if the shared preset changes.
        public ReminderPlan ArchivedPlan;
        public string OverduePolicy = "once";
        public int OverdueIntervalHours = 24;
        public int OverdueDigestHour = 9;
        public UrgencyRule Urgency;
        public string SeriesId;
        public int Sequence;
        public DateTime? SeriesAnchorUtc;
        public bool NextCycleCreated;

        public TaskItem Clone()
        {
            var copy = (TaskItem)MemberwiseClone();
            if (Reminders != null) copy.Reminders = Reminders.Select(rule => rule.Clone()).ToList();
            if (ArchivedPlan != null) copy.ArchivedPlan = ArchivedPlan.Clone();
            if (Urgency != null) copy.Urgency = Urgency.Clone();
            return copy;
        }

        // The storage serializer may enumerate fields in a different order after a GC.
        // Compare the values instead, at the millisecond precision used by the save file.
        internal bool Matches(TaskItem other)
        {
            return other != null && Id == other.Id && Title == other.Title && Category == other.Category &&
                Notes == other.Notes && Tags == other.Tags && Links == other.Links && Subtasks == other.Subtasks &&
                Type == other.Type && Unit == other.Unit && DialStyle == other.DialStyle &&
                ReminderMethod == other.ReminderMethod && Repeat == other.Repeat && RepeatTrigger == other.RepeatTrigger &&
                Color == other.Color && SameTime(StartUtc, other.StartUtc) && SameTime(DueUtc, other.DueUtc) &&
                SameTime(CreatedUtc, other.CreatedUtc) && SameTime(CompletedUtc, other.CompletedUtc) &&
                SameTime(DeletedUtc, other.DeletedUtc) && Priority == other.Priority && Desktop == other.Desktop &&
                Mute == other.Mute && RemainingProgress == other.RemainingProgress && DndException == other.DndException &&
                SameRules(Reminders, other.Reminders) && SamePlan(ArchivedPlan, other.ArchivedPlan) &&
                OverduePolicy == other.OverduePolicy && OverdueIntervalHours == other.OverdueIntervalHours &&
                OverdueDigestHour == other.OverdueDigestHour && SameUrgency(Urgency, other.Urgency) &&
                SeriesId == other.SeriesId && Sequence == other.Sequence && SameTime(SeriesAnchorUtc, other.SeriesAnchorUtc) &&
                NextCycleCreated == other.NextCycleCreated;
        }

        private static bool SameTime(DateTime? a, DateTime? b)
        {
            if (!a.HasValue || !b.HasValue) return a.HasValue == b.HasValue;
            return a.Value.ToUniversalTime().Ticks / TimeSpan.TicksPerMillisecond ==
                b.Value.ToUniversalTime().Ticks / TimeSpan.TicksPerMillisecond;
        }

        private static bool SameRules(List<ReminderRule> a, List<ReminderRule> b)
        {
            if (a == null || b == null) return a == b;
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (a[i] == null || b[i] == null || a[i].Id != b[i].Id || a[i].Mode != b[i].Mode ||
                    a[i].Value != b[i].Value || !SameTime(a[i].AtUtc, b[i].AtUtc)) return false;
            return true;
        }

        private static bool SamePlan(ReminderPlan a, ReminderPlan b)
        {
            if (a == null || b == null) return a == b;
            return a.Enabled == b.Enabled && a.Method == b.Method && a.Overdue == b.Overdue &&
                a.IntervalHours == b.IntervalHours && a.DigestHour == b.DigestHour && SameRules(a.Rules, b.Rules);
        }

        private static bool SameUrgency(UrgencyRule a, UrgencyRule b)
        {
            if (a == null || b == null) return a == b;
            return a.Percent == b.Percent && a.Yellow == b.Yellow && a.Orange == b.Orange && a.Red == b.Red &&
                a.YellowColor == b.YellowColor && a.OrangeColor == b.OrangeColor && a.RedColor == b.RedColor;
        }

        public void ResetSeries()
        {
            SeriesId = null;
            Sequence = 0;
            SeriesAnchorUtc = null;
            NextCycleCreated = false;
        }

        // A generated occurrence can already be scheduled (and have reminders)
        // without taking the place of the dial the user just checked off.
        internal bool WaitingForDesktop(DateTime utcNow)
        {
            return Type == "repeat" && Sequence > 0 && !String.IsNullOrEmpty(SeriesId) && StartUtc > utcNow;
        }

        public string State(DateTime utcNow)
        {
            if (DeletedUtc.HasValue) return "trash";
            if (CompletedUtc.HasValue) return "done";
            if (utcNow >= DueUtc) return "overdue";
            return utcNow < StartUtc ? "pending" : "active";
        }

        internal DateTime CountdownTarget(DateTime utcNow)
        {
            return State(utcNow) == "pending" ? StartUtc : DueUtc;
        }
    }

    public sealed class ReminderRule
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Mode = "offset";
        public double Value;
        public DateTime AtUtc;

        public ReminderRule Clone() { return (ReminderRule)MemberwiseClone(); }
    }

    public sealed class UrgencyRule
    {
        public bool Percent;
        public double Yellow = 72;
        public double Orange = 24;
        public double Red = 1;
        public string YellowColor = "";
        public string OrangeColor = "";
        public string RedColor = "";

        public UrgencyRule Clone() { return (UrgencyRule)MemberwiseClone(); }
    }

    public sealed class Notice
    {
        public string Id;
        public string TaskId;
        public string CourseId;
        public DateTime? CourseStartUtc;
        public string Text;
        public string Kind;
        public DateTime AtUtc;
        public bool Read;
        public bool Suppressed;
        public bool Summarized;
        public bool Delivered;
        public string DeliveryStatus;
    }

    public sealed class SnoozedReminder
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string TaskId;
        public string CourseId;
        public DateTime? CourseStartUtc;
        public DateTime AtUtc;
    }

    public sealed class WidgetPlacement
    {
        public int X, Y, Width, Height;
        public string Monitor;
    }

    public sealed class PanelDefinition
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Name = "";
        public string Category = "";
        public string Tag = "";
        public string Orientation = "vertical";
        public int MaxHours;
        public int Priority = -1;
        public bool Collapsed;
        public List<string> TaskIds = new List<string>();
    }

    public sealed class LayoutDefinition
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Name = "";
        public Dictionary<string, WidgetPlacement> Placements = new Dictionary<string, WidgetPlacement>();
        public List<string> HiddenIds = new List<string>();
    }

    public sealed partial class AppData
    {
        public List<TaskItem> Tasks = new List<TaskItem>();
        public List<Notice> Notices = new List<Notice>();
        public Dictionary<string, WidgetPlacement> Placements = new Dictionary<string, WidgetPlacement>();
        public List<PanelDefinition> Panels = new List<PanelDefinition>();
        public List<LayoutDefinition> Layouts = new List<LayoutDefinition>();
        public List<SnoozedReminder> Snoozed = new List<SnoozedReminder>();
        public Dictionary<string, bool> FiredEventKeys = new Dictionary<string, bool>();
        public List<ReminderRule> GlobalReminders = new List<ReminderRule>
        {
            new ReminderRule { Id = "preset-3d", Value = 3 * 24 * 60 },
            new ReminderRule { Id = "preset-1d", Value = 24 * 60 },
            new ReminderRule { Id = "preset-1h", Value = 60 },
            new ReminderRule { Id = "preset-10m", Value = 10 },
            new ReminderRule { Id = "preset-due", Value = 0 }
        };
        public Dictionary<string, List<ReminderRule>> CategoryReminders = new Dictionary<string, List<ReminderRule>>();
        public Dictionary<string, List<ReminderRule>> PriorityReminders = new Dictionary<string, List<ReminderRule>>();
        public UrgencyRule Urgency = new UrgencyRule();
        public bool Dnd;
        public bool QuietHours;
        public int QuietStartHour = 23;
        public int QuietEndHour = 8;
        public bool SystemNotifications = true;
        public bool PopupNotifications;
        public bool Sound;
        public bool AutoBackup;
        public bool Use24Hour = true;
        public string Language = "zh-CN";
        public string DateFormat = "yyyy-MM-dd";
        public string Theme = "default";
        public string InterfaceTheme = "";
        public int InterfaceZoom; // Percentage, or zero to follow the window and system DPI.
        public bool ReduceMotion;
        public int WidgetOpacity = 60;
        public string BackupFolder = "";
        public string ActiveLayout = "";
        public DateTime? LastBackupUtc;

        public IList<ReminderRule> EffectiveReminders(TaskItem task)
        {
            var plan = PlanFor(task);
            return plan.Enabled ? plan.Rules : new List<ReminderRule>();
        }

        public bool IsQuiet(DateTime nowUtc)
        {
            if (Dnd) return true;
            if (!QuietHours || QuietStartHour == QuietEndHour) return false;
            int hour = nowUtc.ToLocalTime().Hour;
            if (QuietStartHour < QuietEndHour) return hour >= QuietStartHour && hour < QuietEndHour;
            return hour >= QuietStartHour || hour < QuietEndHour;
        }
    }

    public sealed class DialReading
    {
        public string Value, Unit, Minor, MinorUnit, UnitKey, Status, Urgency, UrgencyColor;
        public DateTime TargetUtc;
        public bool UntilStart { get { return Status == "pending"; } }
        public string Display { get { return (Status == "overdue" ? "+" : "") + Value + Unit + Minor + MinorUnit; } }
        public double Ring, Progress, RawProgress;
        public bool HasProgress;
    }

    public static class Dial
    {
        private static readonly double[] DayScales = { 1, 3, 7, 14, 30, 60, 90, 180, 365 };
        private static readonly UrgencyRule Defaults = new UrgencyRule();

        public static DialReading Read(TaskItem task, DateTime utcNow)
        {
            return Read(task, utcNow, null);
        }

        public static DialReading Read(TaskItem task, DateTime utcNow, AppData settings)
        {
            return Read(task, utcNow, settings == null ? Defaults : settings.Urgency, settings == null ? "zh-CN" : settings.Language);
        }

        private static DialReading Read(TaskItem task, DateTime utcNow, UrgencyRule globalUrgency, string language)
        {
            var reading = new DialReading { Status = task.State(utcNow), Urgency = "normal", UrgencyColor = "" };
            DateTime end = task.CompletedUtc ?? task.DeletedUtc ?? utcNow;
            reading.TargetUtc = task.CountdownTarget(utcNow);
            TimeSpan amount = (reading.TargetUtc - end).Duration();
            bool english = !String.IsNullOrEmpty(language) && language.StartsWith("en", StringComparison.OrdinalIgnoreCase);
            int major, minor;
            double value, scale;
            if (amount.TotalDays >= 1)
            {
                major = amount.Days;
                minor = amount.Hours;
                reading.UnitKey = "day";
                reading.Unit = english ? "d" : "天";
                reading.MinorUnit = english ? "h" : "小时";
                value = amount.TotalDays;
                scale = DayScales.FirstOrDefault(candidate => candidate >= value);
                if (scale == 0) scale = Math.Ceiling(value / 365) * 365;
            }
            else if (amount.TotalHours >= 1)
            {
                major = amount.Hours;
                minor = amount.Minutes;
                reading.UnitKey = "hour";
                reading.Unit = english ? "h" : "小时";
                reading.MinorUnit = english ? "m" : "分钟";
                value = amount.TotalHours;
                scale = 24;
            }
            else
            {
                major = amount.Minutes;
                minor = amount.Seconds;
                if (amount.TotalSeconds < 1 && (reading.UntilStart || reading.Status == "active")) minor = 1;
                reading.UnitKey = "minute";
                reading.Unit = english ? "m" : "分钟";
                reading.MinorUnit = english ? "s" : "秒";
                value = amount.TotalMinutes;
                scale = 60;
            }
            reading.Value = major.ToString(CultureInfo.InvariantCulture);
            reading.Minor = minor.ToString(CultureInfo.InvariantCulture);
            reading.Ring = Clamp(value / scale);

            TimeSpan interval = task.DueUtc - task.StartUtc;
            reading.HasProgress = !reading.UntilStart && interval.Ticks > 0;
            if (reading.HasProgress)
            {
                reading.RawProgress = Math.Max(0, (double)(end - task.StartUtc).Ticks / interval.Ticks);
                reading.Progress = task.RemainingProgress ? 1 - Clamp(reading.RawProgress) : Clamp(reading.RawProgress);
            }

            // Urgency and notification thresholds always refer to the deadline.
            TimeSpan remaining = task.DueUtc - end;
            UrgencyRule urgency = task.Urgency ?? globalUrgency ?? Defaults;
            double metric = urgency.Percent && interval.Ticks > 0 ? (1 - Clamp(reading.RawProgress)) * 100 : remaining.TotalHours;
            if (remaining.Ticks <= 0 || metric <= urgency.Red) SetUrgency(reading, "red", urgency.RedColor);
            else if (metric <= urgency.Orange) SetUrgency(reading, "orange", urgency.OrangeColor);
            else if (metric <= urgency.Yellow) SetUrgency(reading, "yellow", urgency.YellowColor);
            return reading;
        }

        private static double Clamp(double value) { return Math.Min(1, Math.Max(0, value)); }
        private static void SetUrgency(DialReading reading, string value, string color)
        {
            reading.Urgency = value;
            reading.UrgencyColor = color;
        }
    }

    public sealed partial class Store
    {
        private const string DataEntry = "state.json";
        // The persistent format identifier is shared with older readers and backups.
        private const string FormatName = "nondara.State";
        private const string LegacyFormat = "NotYet.State";
        private const int FormatVersion = 1;
        private static readonly TimeSpan OfflineWindow = TimeSpan.FromDays(7);
        private static readonly TimeSpan TimelyDelivery = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan Retention = TimeSpan.FromDays(30);
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly object gate = new object();
        private readonly string statePath;
        private readonly string previousPath;
        private readonly string localRoot;
        private bool primaryValid;
        private DateTime lastBackupAttempt;
        private TaskItem[] savedArchives;

        public AppData Data { get; private set; }
        public string DirectoryPath { get; private set; }
        public string RecoveryStatus { get; private set; }
        public string BackupStatus { get; private set; }

        public Store(string path) : this(path, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)) { }

        private Store(string path, string localRoot)
        {
            this.localRoot = localRoot;
            DirectoryPath = Path.GetFullPath(path);
            Directory.CreateDirectory(DirectoryPath);
            statePath = Path.Combine(DirectoryPath, DataEntry);
            previousPath = Path.Combine(DirectoryPath, PreviousEntry);
            RecoveryStatus = "";
            BackupStatus = "";
            Load();
            savedArchives = ArchiveSnapshot(Data);
        }

        private static TaskItem[] ArchiveSnapshot(AppData data)
        {
            return data.Tasks.Where(t => t.CompletedUtc.HasValue).Select(t => t.Clone()).ToArray();
        }

        public void Change(Action<AppData> change)
        {
            if (change == null) throw new ArgumentNullException("change");
            lock (gate)
            {
                var candidate = Clone(Data);
                change(candidate);
                CheckArchives(candidate);
                Commit(candidate);
            }
        }

        // All normal edits (including imports, catalog changes and batch edits) go
        // through Change. Compare the complete saved object, including nested rules.
        // Tick can still purge old trash and advance a deadline-based series.
        private void CheckArchives(AppData candidate)
        {
            if (savedArchives.Length == 0) return;
            var proposed = new Dictionary<string, TaskItem>();
            foreach (var task in candidate.Tasks)
                if (task != null && task.Id != null) proposed[task.Id] = task;
            foreach (var old in savedArchives)
            {
                TaskItem next;
                if (!proposed.TryGetValue(old.Id, out next))
                    throw new InvalidOperationException("归档任务只读，无法移除。");
                // Restoring to the archive may only clear the deletion timestamp.
                if (old.DeletedUtc.HasValue && !next.DeletedUtc.HasValue)
                {
                    next = next.Clone();
                    next.DeletedUtc = old.DeletedUtc;
                }
                if (!old.Matches(next))
                    throw new InvalidOperationException("归档任务只读，无法修改。");
            }
        }

        // An explicit import rollback may remove a newly imported completed
        // record only while all its fields still match that import.
        internal int UndoImported(Dictionary<string, TaskItem> before, Dictionary<string, TaskItem> after)
        {
            lock (gate)
            {
                int changes = 0;
                var candidate = Clone(Data);
                CheckArchives(candidate);
                foreach (var item in after)
                {
                    int index = candidate.Tasks.FindIndex(t => t.Id == item.Key);
                    if (index < 0 || !candidate.Tasks[index].Matches(item.Value)) continue;
                    TaskItem previous = before[item.Key];
                    if (previous == null) candidate.Tasks.RemoveAt(index);
                    else if (candidate.Tasks[index].CompletedUtc.HasValue || previous.CompletedUtc.HasValue) continue;
                    else candidate.Tasks[index] = previous.Clone();
                    changes++;
                }
                if (changes > 0) Commit(candidate);
                return changes;
            }
        }

        // Ordinary edits cannot write to a frozen task. Check the entire
        // snapshot first, then allow just this one reversible state change.
        internal int MoveToTrash(IEnumerable<string> ids, DateTime now)
        {
            var targets = new HashSet<string>(ids);
            now = Utc(now);
            lock (gate)
            {
                var candidate = Clone(Data);
                CheckArchives(candidate);
                int count = 0;
                foreach (var task in candidate.Tasks)
                {
                    if (!targets.Contains(task.Id) || task.DeletedUtc.HasValue) continue;
                    task.DeletedUtc = now;
                    count++;
                }
                if (count > 0) Commit(candidate);
                return count;
            }
        }

        public void Complete(string id, DateTime now)
        {
            CompleteMany(new[] { id }, now);
        }

        public void CompleteMany(IEnumerable<string> ids, DateTime now)
        {
            if (ids == null) throw new ArgumentNullException("ids");
            now = Utc(now);
            var selected = new HashSet<string>(ids);
            lock (gate)
            {
                if (!Data.Tasks.Any(task => selected.Contains(task.Id) && !task.CompletedUtc.HasValue && !task.DeletedUtc.HasValue)) return;
                Change(data =>
                {
                    var tasks = data.Tasks.Where(task => selected.Contains(task.Id) && !task.CompletedUtc.HasValue && !task.DeletedUtc.HasValue).ToList();
                    foreach (var task in tasks)
                    {
                        task.CompletedUtc = now;
                        if (task.RepeatTrigger == "complete") GenerateNext(data, task, now, false);
                    }
                    data.Snoozed.RemoveAll(item => selected.Contains(item.TaskId));
                });
            }
        }

        public void Snooze(string id, DateTime due)
        {
            due = Utc(due);
            lock (gate)
            {
                var task = Data.Tasks.Find(item => item.Id == id);
                if (!CanRemind(Data, task)) return;
                Change(data => data.Snoozed.Add(new SnoozedReminder { TaskId = id, AtUtc = due }));
            }
        }

        public List<Notice> Tick(DateTime now)
        {
            now = Utc(now);
            var delivered = new List<Notice>();
            lock (gate)
            {
                var expired = Data.Tasks.Where(task => task.DeletedUtc.HasValue && now - task.DeletedUtc.Value >= Retention)
                    .Select(task => task.Id).ToList();
                var recurrences = Data.Tasks.Where(task => !task.DeletedUtc.HasValue && !task.NextCycleCreated &&
                    IsRepeating(task) && task.RepeatTrigger == "deadline" && task.DueUtc <= now)
                    .Select(task => task.Id).ToList();
                var dueSnoozed = Data.Snoozed.Where(reminder => reminder.AtUtc <= now).ToList();
                var events = DueEvents(Data, now, dueSnoozed);
                CollectClasses(Data, now, dueSnoozed, events);
                bool quiet = Data.IsQuiet(now);
                var pending = Data.Notices.Where(notice => notice.Suppressed && !notice.Summarized)
                    .Where(notice => !quiet || Data.Tasks.Any(task => task.Id == notice.TaskId && task.DndException))
                    .Select(notice => notice.Id).ToList();

                if (expired.Count > 0 || recurrences.Count > 0 || dueSnoozed.Count > 0 || events.Count > 0 || pending.Count > 0)
                {
                    var candidate = Clone(Data);
                    CheckArchives(candidate);
                    if (expired.Count > 0) Purge(candidate, new HashSet<string>(expired));
                    foreach (var id in recurrences)
                    {
                        var task = candidate.Tasks.Find(item => item.Id == id);
                        if (task != null) GenerateNext(candidate, task, now, true);
                    }
                    candidate.Snoozed.RemoveAll(item => item.AtUtc <= now);
                    RecordEvents(candidate, events, new HashSet<string>(pending), now, quiet, delivered);
                    Commit(candidate);
                }
                AutoBackup(now);
            }
            return delivered;
        }

        public string Backup(string destination)
        {
            lock (gate)
            {
                DateTime now = DateTime.UtcNow;
                string result = BackupTo(Data, destination, now);
                Change(data => data.LastBackupUtc = now);
                return result;
            }
        }

        public AppData PreviewBackup(string path)
        {
            lock (gate) return LoadBackup(path);
        }

        public void Restore(string path)
        {
            lock (gate)
            {
                var candidate = LoadBackup(path);
                NormalizeBackupFolder(candidate, DirectoryPath, localRoot);
                BackupTo(Data, null, DateTime.UtcNow);
                Commit(candidate);
                RecoveryStatus = "";
            }
        }

        public void Restore(string path, IEnumerable<string> taskIds)
        {
            if (taskIds == null) throw new ArgumentNullException("taskIds");
            lock (gate)
            {
                var backup = LoadBackup(path);
                var selected = new HashSet<string>(taskIds);
                var archived = new HashSet<string>(Data.Tasks.Where(t => t.CompletedUtc.HasValue).Select(t => t.Id));
                var tasks = backup.Tasks.Where(task => selected.Contains(task.Id) && !archived.Contains(task.Id)).ToList();
                if (tasks.Count == 0) return;
                BackupTo(Data, null, DateTime.UtcNow);
                Change(data =>
                {
                    foreach (var task in tasks)
                    {
                        int index = data.Tasks.FindIndex(existing => existing.Id == task.Id);
                        if (index < 0) data.Tasks.Add(task);
                        else data.Tasks[index] = task;
                    }
                });
            }
        }

        public void Log(Exception exception)
        {
            lock (gate)
            {
                try
                {
                    string fault = String.Format(CultureInfo.InvariantCulture, "{0:o} {1}{2}",
                        DateTime.UtcNow, exception, Environment.NewLine);
                    File.AppendAllText(Path.Combine(DirectoryPath, "nondara.log"), fault, Utf8);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        public static JavaScriptSerializer Json()
        {
            return new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024, RecursionLimit = 64 };
        }

        private static DateTime Utc(DateTime value)
        {
            return value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : value.ToUniversalTime();
        }

        private static AppData Clone(AppData original)
        {
            return Json().Deserialize<AppData>(Json().Serialize(original));
        }

        private void Load()
        {
            if (File.Exists(statePath))
            {
                try
                {
                    Data = Decode(File.ReadAllText(statePath, Utf8));
                    NormalizeBackupFolder(Data, DirectoryPath, localRoot);
                    primaryValid = true;
                    return;
                }
                catch (Exception exception)
                {
                    Log(exception);
                    RecoveryStatus = "本机数据无法读取。可从设置选择完整备份恢复。";
                }
            }
            if (File.Exists(previousPath))
            {
                try
                {
                    Data = Decode(File.ReadAllText(previousPath, Utf8));
                    NormalizeBackupFolder(Data, DirectoryPath, localRoot);
                    RecoveryStatus = "已读取上一次完整保存的本机数据。";
                    return;
                }
                catch (Exception exception)
                {
                    Log(exception);
                    RecoveryStatus = "本机数据及上次保存均无法读取。可从设置选择完整备份恢复。";
                }
            }
            Data = new AppData();
            Data.SetInitialPresets();
            Data.NormalizePreferences();
            Data.EnsureTerm();
        }

        private void Commit(AppData candidate)
        {
            Validate(candidate);
            var archives = ArchiveSnapshot(candidate);
            string temp = Path.Combine(DirectoryPath, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                WriteThrough(temp, Utf8.GetBytes(Encode(candidate)));
                if (File.Exists(statePath))
                {
                    string previous = primaryValid ? previousPath : Path.Combine(DirectoryPath, "state.corrupt-" + Guid.NewGuid().ToString("N") + ".json");
                    File.Replace(temp, statePath, previous, true);
                }
                else File.Move(temp, statePath);
                primaryValid = true;
                Data = candidate;
                savedArchives = archives;
            }
            catch (Exception exception)
            {
                Log(exception);
                throw StorageError(exception, "保存本机数据");
            }
            finally { DeleteTemp(temp); }
        }

        private static void Validate(AppData data)
        {
            if (data == null || data.Tasks == null || data.Notices == null || data.Snoozed == null ||
                data.Placements == null || data.Panels == null || data.Layouts == null || data.FiredEventKeys == null ||
                data.GlobalReminders == null || data.CategoryReminders == null || data.PriorityReminders == null)
                throw new InvalidDataException("数据缺少必要内容。");
            var ids = new HashSet<string>();
            foreach (var task in data.Tasks)
            {
                if (task == null || String.IsNullOrWhiteSpace(task.Title) || String.IsNullOrWhiteSpace(task.Id))
                    throw new InvalidDataException("任务名称和标识不能为空。");
                if (!ids.Add(task.Id)) throw new InvalidDataException("任务标识重复。");
                if (task.DueUtc == default(DateTime) || task.StartUtc > task.DueUtc)
                    throw new InvalidDataException("任务需要截止时间，开始时间须早于或等于截止时间。");
                if (task.Priority < 0 || task.Priority > 5) throw new InvalidDataException("任务优先级应为 P0 至 P5。");
            }
            data.NormalizePreferences();
            data.ValidateCourses();
            data.ValidateLedger();
            data.ValidateJournal();
            data.NormalizeCompanion();
        }

        private sealed class StorageEnvelope
        {
            public string Format;
            public int Version;
            public string Payload;
            public string Sha256;
        }

        private static string Encode(AppData data)
        {
            var json = Json();
            string payload = json.Serialize(data);
            return json.Serialize(new StorageEnvelope { Format = FormatName, Version = FormatVersion, Payload = payload, Sha256 = Digest(payload) });
        }

        private static AppData Decode(string text)
        {
            StorageEnvelope envelope;
            return Decode(text, out envelope);
        }

        private static AppData Decode(string text, out StorageEnvelope envelope)
        {
            var json = Json();
            envelope = json.Deserialize<StorageEnvelope>(text);
            if (envelope == null || (envelope.Format != FormatName && envelope.Format != LegacyFormat) || envelope.Version != FormatVersion ||
                String.IsNullOrEmpty(envelope.Payload) || envelope.Sha256 != Digest(envelope.Payload))
                throw new InvalidDataException("数据文件格式、版本或校验值无效。");
            var data = json.Deserialize<AppData>(envelope.Payload);
            Validate(data);
            return data;
        }

        private static string Digest(string value)
        {
            using (var sha = SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(Utf8.GetBytes(value)));
        }

        private static void WriteThrough(string path, byte[] bytes)
        {
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
        }

        private string BackupTo(AppData data, string destination, DateTime now)
        {
            string folder = Path.Combine(DirectoryPath, "Backups");
            Directory.CreateDirectory(folder);
            string name = "nondara-" + now.ToLocalTime().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) +
                "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".zip";
            string local = Path.Combine(folder, name);
            string temp = local + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                {
                    using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
                    using (var writer = new StreamWriter(archive.CreateEntry(DataEntry).Open(), Utf8))
                        writer.Write(Encode(data));
                    stream.Flush(true);
                }
                LoadBackup(temp);
                File.Move(temp, local);
            }
            catch (Exception exception)
            {
                Log(exception);
                throw StorageError(exception, "创建本机备份");
            }
            finally { DeleteTemp(temp); }

            BackupStatus = "";
            if (String.IsNullOrWhiteSpace(destination)) return local;
            string targetTemp = null;
            try
            {
                string targetFolder = Path.GetFullPath(destination);
                if (String.Equals(targetFolder.TrimEnd(Path.DirectorySeparatorChar), folder, StringComparison.OrdinalIgnoreCase)) return local;
                Directory.CreateDirectory(targetFolder);
                string target = Path.Combine(targetFolder, name);
                targetTemp = target + ".tmp";
                File.Copy(local, targetTemp, false);
                LoadBackup(targetTemp);
                File.Move(targetTemp, target);
                return target;
            }
            catch (Exception exception)
            {
                Log(exception);
                BackupStatus = "备份目标不可用，已保留本机备份。";
                return local;
            }
            finally { DeleteTemp(targetTemp); }
        }

        private static AppData LoadBackup(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                var entry = archive.GetEntry(DataEntry);
                if (entry == null || entry.Length > 64L * 1024 * 1024) throw new InvalidDataException("缺少有效的未央备份数据。");
                using (var reader = new StreamReader(entry.Open(), Utf8)) return Decode(reader.ReadToEnd());
            }
        }

        public void RunScheduledBackup(DateTime now)
        {
            lock (gate) { AutoBackup(Utc(now)); }
        }

        private void AutoBackup(DateTime now)
        {
            DateTime today = now.ToLocalTime().Date;
            if (!Data.AutoBackup || (Data.Tasks.Count == 0 && Data.Courses.Count == 0) || today <= lastBackupAttempt ||
                (Data.LastBackupUtc.HasValue && Data.LastBackupUtc.Value.ToLocalTime().Date >= today)) return;
            lastBackupAttempt = today;
            try
            {
                BackupTo(Data, Data.BackupFolder, now);
                Change(data => data.LastBackupUtc = now);
                string folder = Path.Combine(DirectoryPath, "Backups");
                foreach (string file in Directory.EnumerateFiles(folder, "nondara-*.zip")
                    .Concat(Directory.EnumerateFiles(folder, "NotYet-*.zip")))
                    if (now - File.GetLastWriteTimeUtc(file) >= Retention) File.Delete(file);
            }
            catch (Exception exception)
            {
                BackupStatus = "自动备份未完成。可在设置中手动重试。";
                Log(exception);
            }
        }

        private static void DeleteTemp(string path)
        {
            if (path == null) return;
            try { File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static Exception StorageError(Exception exception, string action)
        {
            uint code = unchecked((uint)exception.HResult);
            if (code == 0x80070070 || code == 0x80070027)
                return new IOException(action + "失败，磁盘空间不足。", exception);
            return new IOException(action + "失败。" + exception.Message, exception);
        }

        private static void Purge(AppData data, HashSet<string> ids)
        {
            data.Tasks.RemoveAll(task => ids.Contains(task.Id));
            data.Snoozed.RemoveAll(item => ids.Contains(item.TaskId));
            foreach (var panel in data.Panels) panel.TaskIds.RemoveAll(ids.Contains);
            foreach (var id in ids) data.Placements.Remove(id);
            foreach (var layout in data.Layouts)
            {
                layout.HiddenIds.RemoveAll(ids.Contains);
                foreach (var id in ids) layout.Placements.Remove(id);
            }
        }

        private static bool IsRepeating(TaskItem task)
        {
            return task.Type == "repeat" &&
                (task.Repeat == "daily" || task.Repeat == "weekly" || task.Repeat == "monthly" || task.Repeat == "yearly");
        }

        private static void GenerateNext(AppData data, TaskItem task, DateTime now, bool catchUp)
        {
            if (task.NextCycleCreated || !IsRepeating(task)) return;
            if (String.IsNullOrEmpty(task.SeriesId)) task.SeriesId = task.Id;
            DateTime anchor = task.SeriesAnchorUtc ?? task.DueUtc;
            DateTime? planned = Occurrence(anchor, task.Repeat, task.Sequence);
            if (planned != task.DueUtc)
                anchor = Occurrence(task.DueUtc, task.Repeat, -task.Sequence) ?? task.DueUtc;
            task.SeriesAnchorUtc = anchor;

            int next = task.Sequence + 1;
            DateTime? due = Occurrence(anchor, task.Repeat, next);
            if (catchUp && due.HasValue && due.Value <= now)
            {
                int estimate = EstimateSequence(anchor, now, task.Repeat);
                next = Math.Max(next, estimate);
                due = Occurrence(anchor, task.Repeat, next);
                while (due.HasValue && due.Value <= now) due = Occurrence(anchor, task.Repeat, ++next);
            }

            task.NextCycleCreated = true;
            if (!due.HasValue) return;
            if (data.Tasks.Any(item => item.SeriesId == task.SeriesId && item.Sequence == next)) return;
            var copy = task.Clone();
            copy.Id = Guid.NewGuid().ToString("N");
            copy.Sequence = next;
            copy.NextCycleCreated = false;
            copy.CreatedUtc = now;
            copy.StartUtc = due.Value - (task.DueUtc - task.StartUtc);
            copy.DueUtc = due.Value;
            copy.CompletedUtc = null;
            copy.ArchivedPlan = null;
            copy.DeletedUtc = null;
            if (copy.Reminders != null)
            {
                foreach (var rule in copy.Reminders.Where(item => item.Mode == "time"))
                    rule.AtUtc = Add(rule.AtUtc, due.Value - task.DueUtc) ?? due.Value;
            }
            data.Tasks.Add(copy);
            // A completed occurrence has vacated its slot. A deadline-triggered
            // successor with a still open predecessor must not cover that dial.
            if (task.CompletedUtc.HasValue && task.Desktop)
            {
                InheritPosition(data.Placements, task.Id, copy.Id);
                foreach (var layout in data.Layouts)
                {
                    InheritPosition(layout.Placements, task.Id, copy.Id);
                    if (layout.HiddenIds != null && layout.HiddenIds.Contains(task.Id)) layout.HiddenIds.Add(copy.Id);
                }
            }
        }

        private static void InheritPosition(Dictionary<string, WidgetPlacement> positions, string from, string to)
        {
            WidgetPlacement saved;
            if (positions == null || !positions.TryGetValue(from, out saved) || saved == null) return;
            positions[to] = new WidgetPlacement {
                Monitor = saved.Monitor, X = saved.X, Y = saved.Y, Width = saved.Width, Height = saved.Height
            };
        }

        private static DateTime? Occurrence(DateTime anchor, string repeat, int index)
        {
            try
            {
                switch (repeat)
                {
                    case "daily": return anchor.AddDays(index);
                    case "weekly": return anchor.AddDays(index * 7d);
                    case "monthly": return anchor.AddMonths(index);
                    case "yearly": return anchor.AddYears(index);
                    default: return null;
                }
            }
            catch (ArgumentOutOfRangeException) { return null; }
        }

        private static int EstimateSequence(DateTime anchor, DateTime now, string repeat)
        {
            switch (repeat)
            {
                case "daily": return (now - anchor).Days;
                case "weekly": return (now - anchor).Days / 7;
                case "monthly": return (now.Year - anchor.Year) * 12 + now.Month - anchor.Month;
                default: return now.Year - anchor.Year;
            }
        }

        private static bool CanRemind(AppData data, TaskItem task)
        {
            return task != null && !task.CompletedUtc.HasValue && !task.DeletedUtc.HasValue && data.PlanFor(task).Enabled;
        }

        private static DateTime? Add(DateTime date, TimeSpan shift)
        {
            try { return date + shift; }
            catch (ArgumentOutOfRangeException) { return null; }
        }

        private static List<Notice> DueEvents(AppData data, DateTime now, List<SnoozedReminder> snoozed)
        {
            var events = new List<Notice>();
            var active = data.Tasks.Where(t => CanRemind(data, t)).ToDictionary(task => task.Id);
            var seen = new HashSet<string>();
            DateTime minimum = Add(now, -OfflineWindow) ?? DateTime.MinValue;
            foreach (var task in active.Values)
            {
                var plan = data.PlanFor(task);
                foreach (var rule in plan.Rules)
                {
                    if (rule == null) continue;
                    DateTime? at = TriggerTime(task, rule);
                    if (at.HasValue)
                        AddEvent(data, events, seen, task, at.Value, minimum, now, "rule-" + rule.Id, at.Value == task.DueUtc ? "deadline" : "reminder");
                }

                if (now >= task.DueUtc && plan.Overdue == "repeat" && plan.IntervalHours > 0)
                {
                    double hours = plan.IntervalHours * Math.Floor((now - task.DueUtc).TotalHours / plan.IntervalHours);
                    if (hours > 0)
                    {
                        var at = task.DueUtc.AddHours(hours);
                        AddEvent(data, events, seen, task, at, minimum, now, "overdue", "overdue");
                    }
                }
                if (now >= task.DueUtc && plan.Overdue == "daily" && plan.DigestHour >= 0 && plan.DigestHour < 24)
                {
                    DateTime local = now.ToLocalTime();
                    DateTime when = local.Date.AddHours(plan.DigestHour);
                    if (when > local) when = when.AddDays(-1);
                    DateTime at = when.ToUniversalTime();
                    if (at > task.DueUtc) AddEvent(data, events, seen, task, at, minimum, now, "overdue-daily", "overdue");
                }
            }
            foreach (var reminder in snoozed)
            {
                TaskItem task;
                if (reminder.TaskId != null && active.TryGetValue(reminder.TaskId, out task))
                    AddEvent(data, events, seen, task, reminder.AtUtc, minimum, now, "snooze-" + reminder.Id, "snooze");
            }
            return events;
        }

        private static DateTime? TriggerTime(TaskItem task, ReminderRule rule)
        {
            if (rule.Mode == "time") return rule.AtUtc;
            if (Double.IsNaN(rule.Value) || Double.IsInfinity(rule.Value) || rule.Value < 0) return null;
            if (rule.Mode == "offset" && rule.Value <= TimeSpan.MaxValue.TotalMinutes / 2)
                return Add(task.DueUtc, -TimeSpan.FromMinutes(rule.Value));
            if (rule.Mode == "percent" && rule.Value <= 100 && task.DueUtc > task.StartUtc)
            {
                var lead = TimeSpan.FromTicks((long)((task.DueUtc - task.StartUtc).Ticks * (rule.Value / 100)));
                return Add(task.DueUtc, -lead);
            }
            return null;
        }

        private static void AddEvent(AppData data, List<Notice> events, HashSet<string> seen, TaskItem task,
            DateTime at, DateTime min, DateTime now, string ruleKey, string kind)
        {
            long ms = at.Ticks / TimeSpan.TicksPerMillisecond;
            if (ms < task.CreatedUtc.Ticks / TimeSpan.TicksPerMillisecond || at < min || at > now) return;
            string id = task.Id + "/" + ruleKey + "/" + ms.ToString(CultureInfo.InvariantCulture);
            if (data.FiredEventKeys.ContainsKey(id) || !seen.Add(id)) return;
            string label = "任务提醒";
            if (kind == "deadline") label = "任务已截止";
            if (kind == "overdue") label = "逾期任务";
            if (kind == "snooze") label = "稍后提醒";
            events.Add(new Notice { Id = id, TaskId = task.Id, AtUtc = at, Kind = kind, Text = label + " · " + task.Title });
        }

        private static void RecordEvents(AppData data, List<Notice> events, HashSet<string> release, DateTime now,
            bool quiet, List<Notice> delivered)
        {
            var active = data.Tasks.Where(t => CanRemind(data, t)).ToDictionary(task => task.Id);
            var missed = new Dictionary<string, List<Notice>>();
            foreach (var notice in events)
            {
                if (notice.CourseId != null)
                {
                    data.FiredEventKeys[notice.Id] = true;
                    notice.Suppressed = quiet;
                    notice.Delivered = !quiet;
                    notice.DeliveryStatus = quiet ? "suppressed" : "ready";
                    data.Notices.Add(notice);
                    if (!quiet) delivered.Add(notice);
                    continue;
                }
                TaskItem task;
                if (notice.TaskId == null || !active.TryGetValue(notice.TaskId, out task)) continue;
                data.FiredEventKeys[notice.Id] = true;
                notice.Suppressed = quiet && !task.DndException;
                notice.Delivered = !notice.Suppressed && now - notice.AtUtc <= TimelyDelivery;
                notice.DeliveryStatus = notice.Suppressed ? "suppressed" : notice.Delivered ? "ready" : "missed";
                data.Notices.Add(notice);
                if (notice.Delivered) delivered.Add(notice);
                else if (!notice.Suppressed) QueueSummary(missed, notice);
            }
            foreach (var notice in data.Notices.Where(item => release.Contains(item.Id)))
            {
                notice.Summarized = true;
                notice.DeliveryStatus = "suppressed";
                if (notice.CourseId != null) ReleaseClass(data, notice, now, delivered);
                else if (notice.TaskId != null && active.ContainsKey(notice.TaskId) && now - notice.AtUtc <= OfflineWindow) QueueSummary(missed, notice);
            }
            foreach (var group in missed)
            {
                var task = active[group.Key];
                foreach (var notice in group.Value) notice.Summarized = true;
                var summary = new Notice
                {
                    Id = Guid.NewGuid().ToString("N"), TaskId = task.Id, AtUtc = now, Kind = "summary",
                    Text = "补发提醒 · " + task.Title + "（" + group.Value.Count + " 条）",
                    Delivered = true, DeliveryStatus = "ready"
                };
                data.Notices.Add(summary);
                delivered.Add(summary);
            }
        }

        private static void QueueSummary(Dictionary<string, List<Notice>> groups, Notice notice)
        {
            List<Notice> items;
            if (!groups.TryGetValue(notice.TaskId, out items))
            {
                items = new List<Notice>();
                groups.Add(notice.TaskId, items);
            }
            items.Add(notice);
        }
    }
}
