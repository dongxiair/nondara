using System;
using System.Globalization;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using nondara;

internal static class CoreTests
{
    private static readonly DateTime Clock = new DateTime(2026, 1, 31, 12, 0, 0, DateTimeKind.Utc);
    private static int passed;

    private static int Main()
    {
        try
        {
            Run("dial boundaries, progress, and frozen completion", Countdown);
            Run("dial typography defaults, validation, persistence and task isolation", Typography);
            Run("Gantt periods, midnight, milestones, clipped intervals, read-only navigation and deleted items", Gantt);
            Run("complete timestamps, date and time shortcuts, leap days and invalid input", DateInputs);
            Run("transaction rollback and restart", Persistence);
            Run("new default directory, legacy store and backup compatibility", StorageNames);
            Run("migration recovery, partial copies, duplicates and damaged originals", MigrationRecovery);
            Run("diary validation, persistence, backup and preservation of retired lists", Notebooks);
            Run("archive trash, retention, restore and frozen metadata", ArchiveTrash);
            Run("ledger cents, month boundaries, filters, edits, validation, restart and backup isolation", Ledger);
            Run("scheduled recurrence, month anchor, and deduplication", Recurring);
            Run("desktop completion waits for the next start, preserves layout and still reminds", DesktopRecurrence);
            Run("reminder precedence, DND release, and event deduplication", Reminders);
            Run("P0-P5 timing, methods, overrides, repeat and daily overdue rules", Presets);
            Run("legacy fields, catalogs, theme unification and rename propagation", Catalogs);
            Run("archived record is immutable across edits and retains reminder snapshot", Archive);
            Run("archive consistency during bulk inserts, import undo and recurring tasks", ArchiveWorkloads);
            Run("CSV and Excel timetable, date expansion, duplicate handling and persistence", Courses);
            Run("semester, non-contiguous weeks, partial week, migration and rollback", Semester);
            Run("course alerts, midnight lead, restart, DND, snooze, edits and opt-out", ClassReminders);
            Run("cat queue, merging, channels and hidden fallback", PetQueue);
            Run("exit backup gating and daily deduplication", ExitBackup);
            Run("backup integrity, selective recovery, and corrupt-store fallback", Backup);
            Run("CSV, JSON, ICS, and XLSX round-trip and validation", DataFormats);
            Console.WriteLine("{0} checks passed.", passed);
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }

    private static void Run(string name, Action<Store> check)
    {
        string folder = Path.Combine(Path.GetTempPath(), "nondara-CoreTests-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new Store(folder);
            store.Change(data => data.AutoBackup = false);
            check(store);
            ++passed;
            Console.WriteLine("PASS " + name);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    private static TaskItem Task(DateTime due, string title = "示例任务")
    {
        return new TaskItem { Title = title, StartUtc = due.AddDays(-10), CreatedUtc = due.AddDays(-10), DueUtc = due };
    }

    private static void StorageNames(Store store)
    {
        string root = store.DirectoryPath;
        var fresh = Path.Combine(root, "nondara");
        var old = Path.Combine(root, "NotYet");
        Equal(fresh, Store.DefaultDirectory(root));
        var legacy = new Store(old);
        legacy.Change(d => d.Tasks.Add(Task(Clock,"历史记录")));
        legacy.SaveJournal(new JournalEntry { Date = Clock, Title = "留存", Body = "迁移前" }, true);
        legacy.Change(d => d.BackupFolder = Path.Combine(old, "Backups"));
        string archive = legacy.Backup(null);
        string original = Path.Combine(old, "Backups", "NotYet-old.zip");
        File.Move(archive, original);
        string state = Path.Combine(old, "state.json");
        string contents = File.ReadAllText(state).Replace("nondara.State", "NotYet.State");
        File.WriteAllText(state, contents);
        string custom = Path.Combine(root, "other", "NotYet");
        Equal(custom, Store.OpenUserData(root, custom).DirectoryPath);
        Equal(false, Directory.Exists(fresh));
        Equal(fresh, Store.ResolveDirectory(root, null));
        Equal(fresh, Store.ResolveDirectory(root, old.ToUpperInvariant() + @"\"));
        var opened = Store.OpenUserData(root, old);
        Equal(fresh, opened.DirectoryPath);
        Equal("", opened.Data.BackupFolder);
        Equal(contents, File.ReadAllText(state));
        Equal(true, File.ReadAllText(Path.Combine(fresh, "state.json")).Contains("nondara.State"));
        Equal(true, File.Exists(Path.Combine(fresh, "state.previous.json")));
        Equal("迁移前",opened.Data.Journal.Single().Body);
        Equal("历史记录",opened.Data.Tasks.Single().Title);
        string copy = Path.Combine(fresh, "Backups", "nondara-old.zip");
        Equal(true, File.ReadAllBytes(original).SequenceEqual(File.ReadAllBytes(copy)));
        opened.Restore(copy);
        Equal("", opened.Data.BackupFolder);
        opened.Change(d => d.Tasks.Single().Title="当前记录");
        Equal("当前记录", Store.OpenUserData(root, old).Data.Tasks.Single().Title);
        Equal("历史记录", new Store(old).Data.Tasks.Single().Title);
        string backup=opened.Backup(null);
        Equal(true,Path.GetFileName(backup).StartsWith("nondara-"));
        var other = new Store(custom);
        other.Restore(backup);
        Equal("当前记录",other.Data.Tasks.Single().Title);
    }

    private static void MigrationRecovery(Store store)
    {
        string root = store.DirectoryPath;
        string old = Store.LegacyDirectory(root);
        string target = Store.DefaultDirectory(root);
        string folder = Path.Combine(target, "Backups");
        Directory.CreateDirectory(folder);
        var legacy = new Store(old);
        string custom = Path.Combine(root, "NotYetFiles", "Backups");
        legacy.Change(d => { d.Tasks.Add(Task(Clock, "上次保存")); d.BackupFolder = custom; });
        string original = legacy.Backup(null);
        string conflict = Path.Combine(folder, Path.GetFileName(original));
        File.WriteAllText(conflict, "keep");
        File.WriteAllText(Path.Combine(old, "state.json"), "{bad");
        var recovered = Store.OpenUserData(root, null);
        Equal("上次保存", recovered.Data.Tasks.Single().Title);
        Equal(custom, recovered.Data.BackupFolder);
        Equal(true, recovered.RecoveryStatus.Length > 0);
        Equal("keep", File.ReadAllText(conflict));
        Equal(2, Directory.GetFiles(folder, "*.zip").Length);
        Equal("上次保存", Store.OpenUserData(root, null).Data.Tasks.Single().Title);
        Equal(2, Directory.GetFiles(folder, "*.zip").Length);
        Equal("{bad", File.ReadAllText(Path.Combine(old, "state.json")));

        string broken = Path.Combine(root, "broken");
        Directory.CreateDirectory(Store.LegacyDirectory(broken));
        string path = Path.Combine(Store.LegacyDirectory(broken), "state.json");
        File.WriteAllText(path, File.ReadAllText(Path.Combine(old, "state.previous.json")).Replace("上次保存","篡改"));
        Throws<InvalidDataException>(() => Store.OpenUserData(broken, null));
        Equal(false, Directory.Exists(Store.DefaultDirectory(broken)));
        Equal(true, File.Exists(path));
    }

    private static void Notebooks(Store store)
    {
        Equal(0,store.Data.Checklists.Count);
        var prior=Store.Json().Deserialize<AppData>(
            @"{""Checklists"":[{""Id"":""l1"",""Name"":""读书"",""Items"":[{""Id"":""i1"",""Text"":""借书"",""Done"":true}]},
            {""Id"":""l2"",""Name"":""备用"",""Items"":[]}]}");
        store.Change(d=>d.Checklists=prior.Checklists);
        var entry = new JournalEntry { Date = new DateTime(2028,2,29), Title = "风景", Body = "今天读书。\r\n  第二段" };
        store.SaveJournal(entry,true);
        store.SaveJournal(new JournalEntry { Date=entry.Date, Body="第二篇" },true);
        entry.Title = "雨后";
        store.SaveJournal(entry,false);
        entry.Body = " ";
        Throws<InvalidDataException>(() => store.SaveJournal(entry,false));
        var data = new Store(store.DirectoryPath).Data;
        Equal(2,data.Journal.Count);
        var read = data.Journal.Single(e=>e.Matches("读书"));
        Equal("雨后",read.Title);
        Equal("2028-02-29",read.Day);
        Equal("今天读书。\r\n  第二段",read.Body);
        Equal(2,data.Checklists.Count);
        Equal("读书",data.Checklists[0].Name);
        Equal("l1",data.Checklists[0].Id);
        Equal("i1",data.Checklists[0].Items.Single().Id);
        Equal(0,data.Checklists[1].Items.Count);
        Equal(true,data.Checklists[0].Items.Single().Done);
        Equal("借书",data.Checklists[0].Items.Single().Text);
        Equal(0,data.Tasks.Count);
        Equal(0,store.Tick(Clock).Count);
        string backup=store.Backup(null);
        store.Change(d=>{d.Journal.Clear(); d.Checklists.Clear();});
        Equal(0,new Store(store.DirectoryPath).Data.Checklists.Count);
        store.Restore(backup);
        Equal(2,store.Data.Journal.Count);
        Equal(true,store.Data.Checklists[0].Items[0].Done);
        var legacy=Store.Json().Deserialize<AppData>("{\"Tasks\":[]}");
        Equal(0,legacy.Journal.Count);
        Equal(0,legacy.Checklists.Count);
    }

    private static void ArchiveTrash(Store store)
    {
        var first = Task(Clock);
        first.Category = "旧分类";
        first.Notes = "完成时的简介";
        var other = Task(Clock.AddDays(2),"其他任务");
        store.Change(d=>d.Tasks.AddRange(new[]{ first,other }));
        store.Complete(first.Id,Clock);
        var frozen = store.Data.Tasks[0].Clone();
        Equal(1,store.MoveToTrash(new[]{ first.Id },Clock));
        Equal(0,store.MoveToTrash(new[]{ first.Id },Clock.AddDays(2)));
        var reopened = new Store(store.DirectoryPath);
        Equal(Clock,reopened.Data.Tasks[0].DeletedUtc.Value);
        Throws<InvalidOperationException>(()=>reopened.Change(d=>{ d.Tasks[0].DeletedUtc=null; d.Tasks[0].Notes="覆盖"; }));
        reopened.Change(d=>d.Tasks[0].DeletedUtc=null);
        Equal(true,frozen.Matches(reopened.Data.Tasks[0]));
        Equal(1,reopened.MoveToTrash(new[]{ first.Id },Clock));
        reopened.Tick(Clock.AddDays(30).AddSeconds(-1));
        Equal(2,reopened.Data.Tasks.Count);
        reopened.Tick(Clock.AddDays(30));
        Equal(other.Id,new Store(store.DirectoryPath).Data.Tasks.Single().Id);
    }

    private static void Ledger(Store store)
    {
        long fen;
        foreach (string invalid in new[]{null,"","0.00","12.000","-1","12,5","1e3","NaN","92233720368547758.08"})
            Equal(false,LedgerEntry.TryAmount(invalid,out fen));
        Equal(true,LedgerEntry.TryAmount("  ￥１,２３４.５０ ",out fen));
        Equal(123450L,fen);
        Equal(true,LedgerEntry.TryAmount(".01",out fen));
        Equal(1L,fen);
        Equal(0,Store.Json().Deserialize<AppData>("{}").Ledger.Count);
        var task=Task(Clock);
        store.Change(d=>{ d.Tasks.Add(task); d.Ledger=null; });
        var day=new DateTime(2028,2,29);
        var first=new LedgerEntry { Date=day, Category="  早餐 ", Note=" 茶 ", Fen=10 };
        var second=new LedgerEntry { Date=day, Category="早餐", Fen=20 };
        var pay=new LedgerEntry { Date=day.AddDays(-28), Category="稿费", Income=true, Fen=20115 };
        store.SaveEntry(first,true);
        store.SaveEntry(second,true);
        store.SaveEntry(pay,true);
        store.SaveEntry(new LedgerEntry { Date=day.AddDays(1), Category="图书", Fen=1500 },true);
        var month=new LedgerMonth(new Store(store.DirectoryPath).Data.Ledger,day);
        Equal(3,month.Entries.Count);
        Equal(.30m,month.Expense);
        Equal(201.15m,month.Income);
        Equal(200.85m,month.Balance);
        Equal(second.Id,month.Entries[0].Id);
        Equal(first.Id,month.Filter(false,"早餐","茶").Single().Id);
        Equal(pay.Id,month.Filter(true,null,"201.15").Single().Id);
        Equal(1,LedgerEntry.Categories(month.Entries,false).Count(c=>c=="早餐"));
        var backup=store.Backup(null);
        first.Date=day.AddDays(2);
        first.Income=true;
        first.Fen=50;
        store.SaveEntry(first,false);
        Equal(200.95m,new LedgerMonth(store.Data.Ledger,day).Balance);
        Equal(-14.5m,new LedgerMonth(store.Data.Ledger,first.Date).Balance);
        Throws<InvalidDataException>(()=>store.SaveEntry(first,true));
        first.Fen=0;
        Throws<InvalidDataException>(()=>store.SaveEntry(first,false));
        Throws<InvalidDataException>(()=>store.Change(d=>d.Ledger.First().Day="2027-02-29"));
        Equal(50L,store.Data.Ledger.First().Fen);
        store.DeleteEntry(second.Id);
        Throws<InvalidOperationException>(()=>store.SaveEntry(second,false));
        store.Restore(backup,new[]{task.Id});
        Equal(3,store.Data.Ledger.Count);
        store.Restore(backup);
        var reopened=new Store(store.DirectoryPath).Data;
        Equal(4,reopened.Ledger.Count);
        Equal(200.85m,new LedgerMonth(reopened.Ledger,day).Balance);
        Equal(task.Id,reopened.Tasks.Single().Id);
        Equal(0,reopened.Notices.Count);
    }

    private static void Gantt(Store store)
    {
        var day = new DateTime(2028, 2, 29, 0, 0, 0, DateTimeKind.Local);
        var task = Task(day.AddDays(1).ToUniversalTime());
        task.StartUtc = day.AddDays(-5).AddMinutes(10).AddSeconds(11).ToUniversalTime();
        var mark = Task(task.DueUtc);
        mark.StartUtc = mark.DueUtc;
        var tasks = new[] { task, mark };
        var month = new GanttRange(day, GanttScale.Month, tasks);
        Equal(29,month.Days);
        Equal(day,month.Last);
        Equal(true,month.Includes(task));
        Equal(false,month.Includes(mark));
        Equal(true,new GanttRange(day.AddDays(1),GanttScale.Day,tasks).Includes(mark));
        Equal(false,new GanttRange(day.AddDays(1),GanttScale.Day,tasks).Includes(task));
        Equal(true,new GanttRange(day.AddDays(-3),GanttScale.Day,tasks).Includes(task));
        var fit = new GanttRange(day,GanttScale.Fit,tasks);
        Equal(7,fit.Days);
        Equal(day.AddDays(-5),fit.First);
        Equal(day.AddDays(1),fit.DayAt(1));
        Equal(1d,month.Fraction(day.AddDays(1)));
        var week = new GanttRange(day,GanttScale.Week,tasks);
        Equal(DayOfWeek.Monday,week.First.DayOfWeek);
        Equal(day.AddDays(-7),week.Shift(day,-1).Value);
        Equal(week.First,week.DayAt(-.1));
        Equal(week.Last,week.DayAt(1.01));
        Equal(false,new GanttRange(DateTime.MaxValue.Date,GanttScale.Week,tasks).Shift(DateTime.MaxValue.Date,1).HasValue);
        Equal(false,new GanttRange(DateTime.MinValue,GanttScale.Month,tasks).Shift(DateTime.MinValue,-1).HasValue);
        var snapshot = task.Clone();
        task.CompletedUtc = task.DueUtc;
        snapshot.CompletedUtc = task.CompletedUtc;
        Equal(true,fit.Includes(task));
        Equal(day,fit.DayAt(fit.Fraction(day.AddHours(12))));
        Equal(true,task.Matches(snapshot));
        mark.DeletedUtc = task.DueUtc;
        Equal(false,fit.Includes(mark));
    }

    private static void Semester(Store store)
    {
        var start = new DateTime(2026, 9, 7);
        var term = AcademicTerm.Create(start, 19);
        term.Name = "秋季学期";
        var linked = new Course { Name = "工程制图", Weekday = 3, Weeks = new List<int> { 1,3,7,19 },
            Campus = "南区", Location = "工科楼", StartPeriod = 3, EndPeriod = 4, TermId = term.Id };
        var old = new Course { Name = "摄影", Weekday = 1, Weeks = new List<int> { 1, 5, 16 },
            StartMinute = 484, EndMinute = 577, FirstMonday = Course.DateKey(start) };
        store.Change(d => { d.ApplyTerm(term, false); d.SaveCourse(linked); d.SaveCourse(old); });
        var course = store.Data.Courses.First();
        Equal(600, course.StartMinute);
        Equal(700, course.EndMinute);
        Equal("南区 工科楼", course.Place());
        Equal(start.AddDays(44), course.Meeting(7));
        var reduced = term.Clone();
        reduced.WeekCount = 18;
        reduced.EndDate = Course.DateKey(start.AddDays(125));
        Throws<FormatException>(() => store.Change(d => d.ApplyTerm(reduced,false)));
        Equal(19, store.Data.Term.WeekCount);
        var tooFew = term.Clone();
        tooFew.Periods.RemoveRange(3,tooFew.Periods.Count-3);
        Throws<FormatException>(() => store.Change(d => d.ApplyTerm(tooFew,false)));
        var overlapping = term.Clone();
        overlapping.Periods[3].Start = 610;
        Throws<FormatException>(() => store.Change(d => d.ApplyTerm(overlapping,false)));
        var adjusted = AcademicTerm.Create(start.AddDays(8),19);
        adjusted.Id = term.Id;
        adjusted.Periods[2].Start = 593;
        adjusted.Periods[3].End = 713;
        store.Change(d => d.ApplyTerm(adjusted,false));
        var check = new Store(store.DirectoryPath).Data;
        course = check.Courses.First();
        Equal(start.AddDays(9),course.Meeting(1));
        Equal("1,3,7,19",String.Join(",",course.Weeks));
        Equal(593,course.StartMinute);
        Equal(713,course.EndMinute);
        Equal(old.Key(),check.Courses.Last().Key());
        var next = AcademicTerm.Create(start.AddDays(196),12);
        store.Change(d => d.ApplyTerm(next,false));
        Equal(course.Key(),store.Data.Courses.First().Key());
        Equal(2,store.Data.Courses.Count);
        Equal(false,adjusted.Includes(1,1));
        Equal(true,adjusted.Includes(1,2));
    }

    private static void ClassReminders(Store store)
    {
        var day = new DateTime(2026,9,7,0,0,0,DateTimeKind.Local);
        var time = day.AddMinutes(5).ToUniversalTime();
        var item = new Course { Name = "跨日提醒", FirstMonday = Course.DateKey(day), Weekday = 1,
            Weeks = new List<int> {1,3,4,5,6}, StartMinute = 5, EndMinute = 70 };
        store.Change(d => { d.SaveCourse(item); d.CourseLeadMinutes = 10; d.CourseReminders = true; });
        Equal(0,store.Tick(time.AddMinutes(-11)).Count);
        var first = store.Tick(time.AddMinutes(-10)).Single();
        Equal(item.Id,first.CourseId);
        Equal(time,first.CourseStartUtc.Value);
        Equal(true,String.IsNullOrEmpty(first.TaskId));
        Equal(0,store.Data.Tasks.Count);
        var reopened = new Store(store.DirectoryPath);
        Equal(0,reopened.Tick(time.AddMinutes(-9)).Count);
        Equal(false,reopened.SnoozeNotice(first,time.AddHours(3)));
        Equal(true,reopened.SnoozeNotice(first,time.AddMinutes(-4)));
        Equal(true,reopened.Data.Notices.Single().Read);
        Equal("class-snooze",reopened.Tick(time.AddMinutes(-4)).Single().Kind);
        Equal(0,reopened.Tick(time.AddDays(7).AddMinutes(-9)).Count);
        reopened.Change(d => d.Dnd = true);
        Equal(0,reopened.Tick(time.AddDays(14).AddMinutes(-9)).Count);
        reopened.Change(d => d.Dnd = false);
        Equal(item.Id,reopened.Tick(time.AddDays(14).AddMinutes(-1)).Single().CourseId);
        Equal(0,reopened.Tick(time.AddDays(14)).Count);
        reopened.Change(d => d.Dnd = true);
        Equal(0,reopened.Tick(time.AddDays(21).AddMinutes(-6)).Count);
        reopened.Change(d => d.Dnd = false);
        Equal(0,reopened.Tick(time.AddDays(21).AddMinutes(4)).Count);
        var soon = reopened.Tick(time.AddDays(28).AddMinutes(-9)).Single();
        Equal(true,reopened.SnoozeNotice(soon,time.AddDays(28).AddMinutes(-2)));
        reopened.Change(d => d.Courses[0].StartMinute = 35);
        Equal(0,reopened.Data.Snoozed.Count);
        Equal(0,reopened.Tick(time.AddDays(28).AddMinutes(-2)).Count);
        reopened.Change(d => d.CourseReminders = false);
        Equal(0,reopened.Tick(time.AddDays(35).AddMinutes(25)).Count);
    }

    private static void PetQueue(Store store)
    {
        var first = Task(Clock.AddMinutes(30));
        var second = Task(Clock.AddDays(1));
        var data = store.Data;
        data.Tasks.AddRange(new[] { first, second });
        var inbox = new PetInbox();
        var a = new Notice { TaskId = first.Id, Id = "a" };
        var b = new Notice { TaskId = second.Id, Id = "b" };
        var c = new Notice { TaskId = first.Id, Id = "c" };
        data.Notices.AddRange(new[] {a,b,c});
        Equal(true,inbox.Offer(a,data,Clock));
        Equal(true,inbox.Offer(b,data,Clock));
        Equal(true,inbox.Offer(c,data,Clock));
        Equal(2,inbox.Count);
        Equal(2,inbox.Current.Ids.Count);
        Equal(true,inbox.Current.Urgent);
        Equal(false,data.NeedsSystem(true));
        Equal(true,data.NeedsSystem(false));
        first.CompletedUtc = Clock;
        inbox.Refresh(data,Clock);
        Equal("b",inbox.Current.Source.Id);
        data.PetVisible = false;
        Equal(false,inbox.Offer(b,data,Clock));
        Equal("b",inbox.Drain().Single().Id);
        data.PetVisible = true;
        data.VisualChannel = "both";
        Equal(true,inbox.Offer(b,data,Clock));
        Equal(true,data.NeedsSystem(true));
        Equal(0,inbox.Drain().Count);
        data.VisualChannel = "system";
        Equal(false,inbox.Offer(b,data,Clock));
        data.VisualChannel = "pet";
        data.Dnd = true;
        Equal(false,inbox.Offer(b,data,Clock));
    }

    private static void ExitBackup(Store store)
    {
        var folder = Path.Combine(store.DirectoryPath,"Backups");
        Equal(false,new AppData().AutoBackup);
        store.Change(d => { d.ConfirmExitBackup = true; d.Tasks.Add(Task(Clock)); });
        Equal(false,store.Data.AskOnExit());
        store.RunScheduledBackup(Clock);
        Equal(false,Directory.Exists(folder));
        store.Change(d => { d.AutoBackup = true; d.ConfirmExitBackup = false; });
        Equal(false,store.Data.AskOnExit());
        store.RunScheduledBackup(Clock);
        store.RunScheduledBackup(Clock.AddMinutes(5));
        Equal(1,Directory.GetFiles(folder,"*.zip").Length);
        store.Change(d => d.ConfirmExitBackup = true);
        Equal(true,new Store(store.DirectoryPath).Data.AskOnExit());
    }

    private static void Countdown(Store store)
    {
        var task = Task(Clock);
        Equal("day", Dial.Read(task, Clock.AddDays(-1)).UnitKey);
        Equal("hour", Dial.Read(task, Clock.AddDays(-1).AddSeconds(1)).UnitKey);
        Equal("12小时30分钟", Dial.Read(task, Clock.AddHours(-12.5)).Display);
        Equal("1天0小时", Dial.Read(task, Clock.AddDays(-1)).Display);
        Equal("1小时0分钟", Dial.Read(task, Clock.AddHours(-1)).Display);
        Equal("59分钟59秒", Dial.Read(task, Clock.AddSeconds(-3599)).Display);
        Equal("0分钟17秒", Dial.Read(task, Clock.AddSeconds(-17)).Display);
        Equal("yellow", Dial.Read(task, Clock.AddHours(-72)).Urgency);
        Equal("orange", Dial.Read(task, Clock.AddHours(-24)).Urgency);
        Equal("red", Dial.Read(task, Clock.AddHours(-1)).Urgency);
        Equal("overdue", Dial.Read(task, Clock).Status);
        Equal("+0分钟17秒", Dial.Read(task, Clock.AddSeconds(17)).Display);
        Equal("pending", Dial.Read(task, Clock.AddDays(-11)).Status);
        var waiting = Dial.Read(task, task.StartUtc.AddDays(-1));
        Equal(true, waiting.UntilStart);
        Equal(task.StartUtc, waiting.TargetUtc);
        Equal("1天0小时", waiting.Display);
        Equal(false, waiting.HasProgress);
        Equal("normal", Dial.Read(task, task.StartUtc.AddSeconds(-1)).Urgency);
        Equal("0分钟1秒", Dial.Read(task, task.StartUtc.AddTicks(-1)).Display);
        Equal("0分钟1秒", Dial.Read(task, task.DueUtc.AddTicks(-1)).Display);
        task.RemainingProgress = true;
        Equal(false, Dial.Read(task, task.StartUtc.AddMinutes(-5)).HasProgress);
        var started = Dial.Read(task, task.StartUtc);
        Equal(false, started.UntilStart);
        Equal(task.DueUtc, started.TargetUtc);
        Equal("active", started.Status);
        Equal("10天0小时", started.Display);
        Equal(true, started.HasProgress);
        Equal(1d, started.Progress);
        task.RemainingProgress = false;
        var instant = Task(Clock);
        instant.StartUtc = instant.DueUtc;
        Equal(true, Dial.Read(instant, Clock.AddSeconds(-1)).UntilStart);
        Equal("overdue", Dial.Read(instant, Clock).Status);
        Equal(false, Dial.Read(instant, Clock).HasProgress);
        Equal(0d, Dial.Read(task, Clock.AddDays(-11)).Progress);
        Equal(.7d, Dial.Read(task, Clock.AddDays(-3)).Progress);
        task.CompletedUtc = Clock.AddDays(-3);
        Equal(.7d, Dial.Read(task, Clock.AddDays(3)).Progress);
        Equal("done", Dial.Read(task, Clock.AddDays(3)).Status);
    }

    private static void Typography(Store store)
    {
        var task=Task(Clock);
        task.CompletedUtc=Clock.AddMinutes(-2);
        store.Change(data=>{data.Tasks.Add(task); data.DialText=null;});
        Equal(100,store.Data.DialText.Scale);
        Equal(true,store.Data.DialText.Bold && store.Data.DialText.Outline);
        Equal(false,store.Data.DialText.HasGold);
        var draft=store.Data.DialText.Copy();
        draft.TextFont=" 楷体 ";
        draft.NumberFont="Consolas";
        draft.TextColor=" e4a0ff ";
        draft.NumberColor="#123AbC";
        draft.NumberFinish="amber";
        draft.TextFinish="champagne";
        draft.Scale=112;
        draft.Bold=false;
        draft.Outline=false;
        Equal("",store.Data.DialText.TextColor);
        store.Change(data=>data.DialText=draft);
        var fresh=new Store(store.DirectoryPath).Data;
        Equal("楷体",fresh.DialText.TextFont);
        Equal("Consolas",fresh.DialText.NumberFont);
        Equal("#E4A0FF",fresh.DialText.TextColor);
        Equal("#123ABC",fresh.DialText.NumberColor);
        Equal("amber",fresh.DialText.NumberFinish);
        Equal("champagne",fresh.DialText.TextFinish);
        Equal(112,fresh.DialText.Scale);
        Equal(false,fresh.DialText.Bold || fresh.DialText.Outline);
        Equal(task.Id,fresh.Tasks.Single().Id);
        Equal(task.DueUtc,fresh.Tasks.Single().DueUtc);
        Equal(task.CompletedUtc,fresh.Tasks.Single().CompletedUtc);
        foreach (string invalid in new string[] {null,"","   ","#1234", "#F GHIJ", "##112233", "#12345678"})
            Equal("",DialTypography.ColorCode(invalid));
        store.Change(data=>{
            data.DialText.Scale=int.MaxValue;
            data.DialText.TextColor="oops";
            data.DialText.NumberFinish="unknown";
            data.DialText.TextFinish=null;
        });
        Equal(false,store.Data.DialText.HasGold);
        Equal("#123ABC",store.Data.DialText.NumberColor);
        Equal("",store.Data.DialText.TextColor);
        Equal(DialTypography.MaximumScale,store.Data.DialText.Scale);
    }

    private static void DateInputs(Store store)
    {
        var basis = new DateTime(2026, 12, 26, 9, 15, 42, 991);
        var expected = new DateTime(2026, 12, 31, 18, 56, 31);
        DateTime result;
        foreach (string value in new[] { "2026-12-31 18:56:31", "20261231185631", "20261231 185631",
            "2026-12-31T18:56:31", "2026年12月31日18时56分31秒", "  ２０２６／１２／３１   １８：５６：３１  " })
        {
            Equal(true, DateEntry.TryParse(value, basis, out result));
            Equal(expected, result);
            Equal(DateTimeKind.Unspecified, result.Kind);
        }
        foreach (string value in new[] { "2026/12/31 18:56", "2026.12.31 1856", "202612311856" })
        {
            Equal(true, DateEntry.TryParse(value, basis, out result));
            Equal(expected.AddSeconds(-31), result);
        }
        foreach (string value in new[] { "18:56", "1856", "18时56分" })
        {
            Equal(true, DateEntry.TryParse(value, basis, out result));
            Equal(new DateTime(2026, 12, 26, 18, 56, 0), result);
        }
        Equal(true, DateEntry.TryParse("000000", basis, out result));
        Equal(basis.Date, result);
        Equal(true, DateEntry.TryParse("2024-2-29", basis, out result));
        Equal(new DateTime(2024, 2, 29, 9, 15, 42), result);
        foreach (string value in new[] { "", " ", "2026-02-29", "202604311500", "2026123118563",
            "202612312400", "24:00", "18:60", "09:10:60", "bad", "2026-01-01 a", "10:00 11:00",
            "2026-01-01T", "T1856", "20261231秒", "2026年1月31", "18:56:", "1856 20261231" })
            Equal(false, DateEntry.TryParse(value, basis, out result));
    }

    private static void Persistence(Store store)
    {
        var task = Task(Clock);
        store.Change(data => data.Tasks.Add(task));
        Throws<InvalidDataException>(() => store.Change(data =>
        {
            data.Tasks[0].Title = "Changed in invalid transaction";
            data.Tasks.Add(data.Tasks[0].Clone());
        }));
        Equal("示例任务", store.Data.Tasks.Single().Title);
        var restarted = new Store(store.DirectoryPath);
        Equal(task.DueUtc, restarted.Data.Tasks.Single().DueUtc);
        Equal(DateTimeKind.Utc, restarted.Data.Tasks.Single().DueUtc.Kind);
    }

    private static void Recurring(Store store)
    {
        var task = Task(Clock);
        task.Type = "repeat";
        task.Repeat = "monthly";
        task.RepeatTrigger = "deadline";
        store.Change(data => data.Tasks.Add(task));
        store.Complete(task.Id, Clock.AddHours(-1));
        Equal(1, store.Data.Tasks.Count);
        store.Tick(Clock);
        store.Tick(Clock);
        Equal(2, store.Data.Tasks.Count);
        var february = store.Data.Tasks.Single(item => item.Id != task.Id);
        Equal(Clock.AddMonths(1), february.DueUtc);
        var restarted = new Store(store.DirectoryPath);
        restarted.Tick(february.DueUtc);
        Equal(Clock.AddMonths(2), restarted.Data.Tasks.Max(item => item.DueUtc));
        Equal(3, restarted.Data.Tasks.Count);
        restarted.Tick(Clock.AddMonths(5));
        Equal(4, restarted.Data.Tasks.Count);
        Equal(Clock.AddMonths(6), restarted.Data.Tasks.Max(item => item.DueUtc));

        var completion = Task(Clock, "Complete trigger");
        completion.Type = "repeat";
        completion.Repeat = "daily";
        restarted.Change(data => data.Tasks.Add(completion));
        restarted.Tick(Clock.AddHours(2));
        Equal(5, restarted.Data.Tasks.Count);
        restarted.Complete(completion.Id, Clock.AddHours(3));
        restarted.Complete(completion.Id, Clock.AddHours(4));
        Equal(6, restarted.Data.Tasks.Count);
        Equal(Clock.AddDays(1), restarted.Data.Tasks.Single(item => item.SeriesId == completion.Id && item.Sequence == 1).DueUtc);
    }

    private static void DesktopRecurrence(Store store)
    {
        var task = Task(Clock.AddHours(1));
        task.Type = "repeat";
        task.Repeat = "daily";
        task.StartUtc = Clock.AddHours(-1);
        task.Reminders = new List<ReminderRule> { new ReminderRule { Mode = "time", AtUtc = Clock.AddHours(-2) } };
        var layout = new LayoutDefinition();
        layout.Placements[task.Id] = new WidgetPlacement { Monitor = "secondary", X = -350, Y = 60, Width = 310, Height = 326 };
        var hidden = new LayoutDefinition();
        hidden.HiddenIds.Add(task.Id);
        store.Change(data => {
            data.Tasks.Add(task);
            data.Placements[task.Id] = new WidgetPlacement { Monitor = "primary", X = 56, Y = 30, Width = 260, Height = 280 };
            data.Layouts.Add(layout);
            data.Layouts.Add(hidden);
        });
        store.Complete(task.Id, Clock);
        store.Complete(task.Id, Clock.AddSeconds(1));
        var reopened = new Store(store.DirectoryPath);
        var saved = reopened.Data;
        var first = saved.Tasks.Single(t => t.Id == task.Id);
        var next = saved.Tasks.Single(t => t.Id != task.Id);
        Equal(Clock, first.CompletedUtc.Value);
        Equal(task.DueUtc, first.DueUtc);
        Equal(task.StartUtc.AddDays(1), next.StartUtc);
        Equal(task.DueUtc.AddDays(1), next.DueUtc);
        Equal(false, next.CompletedUtc.HasValue);
        Equal(true, next.Desktop);
        Equal(true, next.WaitingForDesktop(Clock));
        Equal(true, next.WaitingForDesktop(next.StartUtc.AddTicks(-1)));
        Equal(false, next.WaitingForDesktop(next.StartUtc));
        Equal(false, first.WaitingForDesktop(task.StartUtc.AddMinutes(-1)));
        Equal("primary", saved.Placements[next.Id].Monitor);
        Equal(-350, saved.Layouts[0].Placements[next.Id].X);
        Equal("secondary", saved.Layouts[0].Placements[next.Id].Monitor);
        Equal(true, saved.Layouts[1].HiddenIds.Contains(next.Id));
        var beforeStart = next.StartUtc.AddHours(-1);
        Equal(next.Id, reopened.Tick(beforeStart).Single().TaskId);
        Equal(0, reopened.Tick(beforeStart).Count);
        var draft = next.Clone();
        draft.Type = "deadline";
        Equal(false, draft.WaitingForDesktop(Clock));
        draft.Type = "repeat";
        draft.ResetSeries();
        Equal(false, draft.WaitingForDesktop(Clock));

        // A series triggered by the clock may have two open occurrences.
        var late = Task(Clock);
        late.Type = "repeat";
        late.Repeat = "weekly";
        late.RepeatTrigger = "deadline";
        reopened.Change(d => {
            d.Tasks.Add(late);
            d.Placements[late.Id] = new WidgetPlacement { Monitor = "primary" };
        });
        reopened.Tick(beforeStart);
        var overlapping = reopened.Data.Tasks.Single(t => t.SeriesId == late.Id && t.Sequence == 1);
        Equal(false, overlapping.WaitingForDesktop(beforeStart));
        Equal(false, reopened.Data.Placements.ContainsKey(overlapping.Id));
    }

    private static void Reminders(Store store)
    {
        var task = Task(Clock);
        task.Category = "Work";
        task.Reminders = new System.Collections.Generic.List<ReminderRule> { new ReminderRule { Mode = "percent", Value = 10 } };
        store.Change(data =>
        {
            data.Tasks.Add(task);
            data.CategoryReminders["Work"] = new System.Collections.Generic.List<ReminderRule> { new ReminderRule { Value = 5 } };
            data.Dnd = true;
        });
        Equal(0, store.Tick(Clock.AddDays(-1)).Count);
        Equal(true, store.Data.Notices.Single().Suppressed);
        var restarted = new Store(store.DirectoryPath);
        restarted.Change(data => data.Dnd = false);
        Equal("summary", restarted.Tick(Clock.AddDays(-1).AddMinutes(10)).Single().Kind);
        Equal(0, restarted.Tick(Clock).Count);
        restarted.Change(data => data.Notices.Clear());
        Equal(0, restarted.Tick(Clock).Count);
        restarted.Snooze(task.Id, Clock.AddMinutes(5));
        Equal("snooze", restarted.Tick(Clock.AddMinutes(5)).Single().Kind);
    }

    private static void Presets(Store store)
    {
        Equal("5,4,3,2,1,1", String.Join(",", store.Data.ReminderPresets.Select(p => p.Rules.Count)));
        Equal("center", store.Data.Preset(5).Method);
        var task = Task(Clock);
        task.Priority = 5;
        store.Change(data =>
        {
            data.Tasks.Add(task);
            Equal(6, data.ReminderPresets.Count);
            var plan = data.Preset(5);
            plan.Enabled = false;
            plan.Rules = new System.Collections.Generic.List<ReminderRule> {
                new ReminderRule { Value = 30 }, new ReminderRule { Value = 0 }
            };
            plan.Method = "both";
            plan.Overdue = "repeat";
            plan.IntervalHours = 2;
        });
        Equal(0, store.Tick(Clock.AddMinutes(-30)).Count);
        store.Change(data => data.Preset(5).Enabled = true);
        var reopened = new Store(store.DirectoryPath);
        var effective = reopened.Data.PlanFor(reopened.Data.Tasks.Single());
        Equal(true, effective.NotifySystem());
        Equal(true, effective.PlaySound());
        Equal(2, effective.Rules.Count);
        Equal("reminder", reopened.Tick(Clock.AddMinutes(-30)).Single().Kind);
        Equal("deadline", reopened.Tick(Clock).Single().Kind);
        Equal(0, reopened.Tick(Clock.AddHours(1)).Count);
        Equal("overdue", reopened.Tick(Clock.AddHours(2)).Single().Kind);
        Equal(0, reopened.Tick(Clock.AddHours(2)).Count);
        reopened.Change(data =>
        {
            var plan = data.Preset(5).Clone();
            plan.Method = "center";
            plan.Overdue = "daily";
            plan.DigestHour = Clock.ToLocalTime().Hour;
            plan.ApplyTo(data.Tasks[0]);
            data.Preset(5).Enabled = false;
        });
        effective = reopened.Data.PlanFor(reopened.Data.Tasks.Single());
        Equal(false, effective.PlaySound());
        Equal(false, effective.NotifySystem());
        Equal("overdue", reopened.Tick(Clock.AddDays(1)).Single().Kind);
        reopened.Change(d => d.Tasks[0].Mute = true);
        Equal(0, reopened.Tick(Clock.AddDays(2)).Count);
        Equal(4, reopened.Data.Notices.Count);
        for (int i = 0; i <= 5; i++)
        {
            var data = new AppData();
            data.NormalizePreferences();
            data.Preset(i).Rules.Clear();
            Equal(0, data.EffectiveReminders(new TaskItem { Priority = i }).Count);
            Equal(5, data.EffectiveReminders(new TaskItem { Priority = (i + 1) % 6 }).Count);
        }
    }

    private static void Catalogs(Store store)
    {
        var task = Task(Clock);
        task.Category = "研究";
        task.Tags = "A, a，B；C";
        task.Subtasks = "historical subtasks";
        task.Links = @"D:\project\test.txt";
        task.Notes = "简介";
        task.OverduePolicy = "interval";
        store.Change(data =>
        {
            data.ReminderPresets = null;
            data.Theme = "dark";
            data.InterfaceTheme = "light";
            data.Tasks.Add(task);
            data.CategoryReminders["研究"] = new System.Collections.Generic.List<ReminderRule> { new ReminderRule { Value = 42 } };
            data.Panels.Add(new PanelDefinition { Category = "研究", Tag = "B" });
        });
        Equal("light", store.Data.Theme);
        Equal(42d, store.Data.EffectiveReminders(store.Data.Tasks[0]).Single().Value);
        Equal("repeat", store.Data.PlanFor(store.Data.Tasks[0]).Overdue);
        Equal(3, store.Data.Tags.Count);
        Throws<ArgumentException>(() => store.Change(d => d.EditName(true, null, " a ")));
        store.Change(data =>
        {
            data.EditName(false, "研究", "项目");
            data.EditName(true, "B", "会议");
            data.EditName(true, "A", null);
            data.EditName(true, null, "空闲");
        });
        var loaded = new Store(store.DirectoryPath);
        var restored = loaded.Data.Tasks.Single();
        Equal("项目", restored.Category);
        Equal("会议,C", restored.Tags);
        Equal("项目", loaded.Data.Panels.Single().Category);
        Equal("会议", loaded.Data.Panels.Single().Tag);
        Equal(true, loaded.Data.Tags.Contains("空闲"));
        Equal(task.Subtasks, restored.Subtasks);
        Equal(task.Links, restored.Links);
        Equal("简介", restored.Notes);
        loaded.Change(d => d.EditName(false, "项目", null));
        Equal("", loaded.Data.Tasks.Single().Category);
        Equal(false, loaded.Data.Categories.Contains("项目"));
        Equal(42d, loaded.Data.EffectiveReminders(loaded.Data.Tasks.Single()).Single().Value);
    }

    private static void Archive(Store store)
    {
        var task = Task(Clock);
        task.Category = "原分类";
        task.Tags = "旧标签";
        task.Notes = "原始简介";
        task.Links = "历史资料";
        store.Change(d => d.Tasks.Add(task));
        var backup = store.Backup(null);
        store.Complete(task.Id, Clock);
        var frozen = store.Data.Tasks.Single().Clone();
        Throws<InvalidOperationException>(() => store.Change(d => d.Tasks[0].Title = "rewrite"));
        Throws<InvalidOperationException>(() => store.Change(d => d.Tasks[0].DueUtc = Clock.AddMinutes(2)));
        Throws<InvalidOperationException>(() => store.Change(d => d.Tasks[0].Priority = 0));
        Throws<InvalidOperationException>(() => store.Change(d => d.Tasks[0].ArchivedPlan.Rules[0].Value++));
        Throws<InvalidOperationException>(() => store.Change(d => d.Tasks[0].CompletedUtc = null));
        Throws<InvalidOperationException>(() => store.Change(d => d.Tasks[0].DeletedUtc = Clock));
        Throws<InvalidOperationException>(() => store.Change(d => d.Tasks.RemoveAt(0)));
        Throws<InvalidOperationException>(() => store.Change(d => d.Tasks[0] = task.Clone()));
        store.Change(d => {
            d.EditName(false, "原分类", "新分类");
            d.EditName(true, "旧标签", null);
            d.Preset(2).Enabled = false;
        });
        store.Restore(backup, new[] { task.Id });
        var reopened = new Store(store.DirectoryPath).Data;
        Equal(true, frozen.Matches(reopened.Tasks.Single()));
        Equal(true, reopened.PlanFor(reopened.Tasks.Single()).Enabled);
        Equal(false, reopened.Tags.Contains("旧标签"));
        Equal(false, reopened.Categories.Contains("原分类"));
        Equal(0, store.Tick(Clock.AddSeconds(1)).Count);
    }

    private static void ArchiveWorkloads(Store store)
    {
        var task = Task(Clock);
        task.Type = "repeat";
        task.Repeat = "daily";
        task.RepeatTrigger = "deadline";
        task.Urgency = new UrgencyRule();
        task.Reminders = new List<ReminderRule> { new ReminderRule { Mode = "offset", Value = 25 } };
        store.Change(d => d.Tasks.Add(task));
        store.Complete(task.Id, Clock.AddMinutes(-16).AddTicks(1234));
        var untouched = store.Data.Tasks.Single().Clone();
        store.Change(d =>
        {
            for (int i = 0; i < 72; i++) d.Tasks.Add(Task(Clock.AddDays(30), "普通任务 " + i));
            GC.Collect();
            // Recreating reflection metadata in a different order must not change task identity.
            typeof(TaskItem).GetField("DeletedUtc");
        });
        store.Change(d => d.Tasks.Last().Desktop = !d.Tasks.Last().Desktop);
        Equal(true, untouched.Matches(store.Data.Tasks.First()));
        Throws<InvalidOperationException>(() => store.Change(d => d.Tasks[0].Urgency.Red += 2));
        Throws<InvalidOperationException>(() => store.Change(d => d.Tasks[0].Reminders[0].Mode = "percent"));
        Throws<InvalidOperationException>(() => store.Change(d => d.Tasks[0].Notes = "改变简介"));
        Throws<InvalidOperationException>(() => store.Change(d => d.Tasks[0].ArchivedPlan.Method = "sound"));
        store.Tick(Clock);
        var next = store.Data.Tasks.Single(t => t.SeriesId == task.Id && t.Id != task.Id);
        Equal(null, next.CompletedUtc);
        Equal(null, next.ArchivedPlan);
        Equal(Clock.AddDays(1), next.DueUtc);
        var incoming = Task(Clock.AddDays(20), "导入完成项");
        incoming.CompletedUtc = Clock;
        store.Change(d => d.Tasks.Add(incoming));
        var before = new Dictionary<string, TaskItem> { { incoming.Id, null }, { next.Id, null } };
        var after = store.Data.Tasks.Where(t => before.ContainsKey(t.Id)).ToDictionary(t => t.Id, t => t.Clone());
        store.Change(d => d.Tasks.Single(t => t.Id == next.Id).Title = "保留我");
        Equal(1, store.UndoImported(before, after));
        Equal(false, store.Data.Tasks.Any(t => t.Id == incoming.Id));
        Equal("保留我", store.Data.Tasks.Single(t => t.Id == next.Id).Title);
        // Mutating a reference obtained outside Change must never reach storage.
        store.Data.Tasks.First().Notes = "外部更改";
        Throws<InvalidOperationException>(() => store.Change(d => d.Dnd = true));
        Equal("", new Store(store.DirectoryPath).Data.Tasks.First().Notes);
    }

    private static void Courses(Store store)
    {
        var start = Course.Monday(new DateTime(2026, 12, 27));
        Equal(new DateTime(2026, 12, 21), start);
        Equal(7, CourseSheet.ParseDay("星期天"));
        Equal(6, CourseSheet.ParseDay("Sat"));
        Equal(630, CourseSheet.ParseMinute("10：30"));
        Equal(720, CourseSheet.ParseMinute("0.5"));
        Equal(480, CourseSheet.ParseMinute("0800"));
        Equal(1440, CourseSheet.ParseMinute("24:00", true));
        Equal("1,3,5,7,12,13", String.Join(",", CourseSheet.ParseWeeks("第1-8周（单）、5、12至13")));
        foreach (var bad in new[] { "0", "10-3", "1-54", "一", "1-1双", "1,,2" })
            Throws<FormatException>(() => CourseSheet.ParseWeeks(bad));
        Throws<FormatException>(() => CourseSheet.ParseMinute("24:00"));
        Throws<FormatException>(() => CourseSheet.ParseMinute("18:61"));
        var csv = Path.Combine(store.DirectoryPath, "测试.csv");
        var xlsx = Path.ChangeExtension(csv, "xlsx");
        CourseSheet.SaveTemplate(csv);
        CourseSheet.SaveTemplate(xlsx);
        var sheet = CourseSheet.Load(xlsx, start);
        Equal(3, sheet.Count);
        var fromCsv = CourseSheet.Load(csv, start);
        Equal(String.Join("|", sheet.Select(c => c.Key())), String.Join("|", fromCsv.Select(c => c.Key())));
        Equal(0, sheet[1].WeekAt(start.AddDays(-1)));
        Equal(3, sheet[1].WeekAt(new DateTime(2027, 1, 10)));
        Equal(2, sheet[1].Dates(start, start.AddDays(27)).Count());
        Equal(new DateTime(2027, 1, 6), sheet[1].Dates(start.AddDays(7), start.AddDays(27)).Single());
        Equal("2,4,6,8,10,13,15", String.Join(",", sheet[2].Weeks));
        foreach (var course in sheet)
            Equal(String.Join(",", course.Weeks), String.Join(",", CourseSheet.ParseWeeks(course.WeekLabel())));
        store.Change(d => Equal(3, d.ImportCourses(sheet)));
        store.Change(d => Equal(0, d.ImportCourses(fromCsv)));
        Equal(0, store.Tick(Clock).Count);
        Equal(0, store.Data.Tasks.Count);
        Equal(0, store.Data.Notices.Count);
        var restored = new Store(store.DirectoryPath);
        Equal(3, restored.Data.Courses.Count);
        Equal(3, restored.PreviewBackup(restored.Backup(null)).Courses.Count);
        var edited = restored.Data.Courses[0].Clone();
        edited.Name = "数学选讲";
        restored.Change(d => d.SaveCourse(edited));
        Equal("数学选讲", restored.Data.Courses[0].Name);
        File.WriteAllText(csv, "课程名,星期,上课时间,周次,教室,教师\r\n\"设计,基础\",7,14:00-16:00,\"2,4,6\",A201,刘老师");
        var item = CourseSheet.Load(csv, start).Single();
        Equal("设计,基础", item.Name);
        Equal(960, item.EndMinute);
        Equal("刘老师", item.Teacher);
        File.AppendAllText(csv, "\r\n错误行,7,15:00-10:00,1-5,B,王老师");
        Throws<InvalidDataException>(() => CourseSheet.Load(csv, start));
        Throws<FormatException>(() => restored.Change(d => d.Courses[0].FirstMonday = Course.DateKey(start.AddDays(1))));
        Equal(3, new Store(store.DirectoryPath).Data.Courses.Count);
        Equal(Course.DateKey(start), restored.Data.Courses[0].FirstMonday);
    }

    private static void Backup(Store store)
    {
        var first = Task(Clock, "Original");
        var second = Task(Clock, "Second");
        store.Change(data => data.Tasks.Add(first));
        string backup = store.Backup(null);
        store.Change(data =>
        {
            data.Tasks[0].Title = "Edited";
            data.Tasks.Add(second);
        });
        store.Restore(backup, new[] { first.Id });
        Equal(2, store.Data.Tasks.Count);
        Equal("Original", store.Data.Tasks[0].Title);
        store.Restore(backup);
        Equal(1, store.Data.Tasks.Count);
        string broken = Path.Combine(store.DirectoryPath, "broken.zip");
        File.WriteAllText(broken, "invalid");
        Throws<InvalidDataException>(() => store.Restore(broken));
        Equal(1, store.Data.Tasks.Count);
        File.WriteAllText(Path.Combine(store.DirectoryPath, "state.json"), "invalid");
        var recovered = new Store(store.DirectoryPath);
        Equal(2, recovered.Data.Tasks.Count);
        Equal(true, recovered.RecoveryStatus.Length > 0);
    }

    private static void DataFormats(Store store)
    {
        var task = Task(Clock, "含标点、引号\"和长标题 " + new String('长', 50));
        task.Notes = "第一行，带逗号,\n第二行 \"带引号\"";
        task.Category = "工作";
        task.Priority = 5;
        task.Tags = " '=literal";
        foreach (string extension in new[] { ".csv", ".json", ".ics", ".xlsx" })
        {
            string path = Path.Combine(store.DirectoryPath, "exchange" + extension);
            DataExchange.Write(path, new[] { task });
            var restored = DataExchange.Read(path).Single();
            Equal(task.Id, restored.Id);
            Equal(task.Title, restored.Title);
            Equal(task.StartUtc, restored.StartUtc);
            Equal(task.DueUtc, restored.DueUtc);
            Equal(task.Category, restored.Category);
            Equal(task.Notes, restored.Notes);
            Equal(task.Priority, restored.Priority);
            if (extension != ".ics") Equal(task.Tags, restored.Tags);
            else
            {
                string calendar = File.ReadAllText(path);
                Equal(true,calendar.Contains("PRODID:-//nondara//nondara Tasks//EN"));
                File.WriteAllText(path,calendar.Replace("X-NONDARA-PRIORITY","X-NOTYET-PRIORITY"));
                Equal(5,DataExchange.Read(path).Single().Priority);
            }
        }

        string imported = Path.Combine(store.DirectoryPath, "manual.json");
        File.WriteAllText(imported, "[{\"title\":\"Manual\",\"dueUtc\":\"2026-01-31T12:00:00Z\"}]");
        Equal(Clock, DataExchange.Read(imported).Single().DueUtc);
        File.WriteAllText(imported, "[{\"title\":\"Missing deadline\"}]");
        Throws<InvalidDataException>(() => DataExchange.Read(imported));
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!Object.Equals(expected, actual))
            throw new InvalidOperationException(String.Format(CultureInfo.InvariantCulture, "Expected {0}, got {1}.", expected, actual));
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException("Expected " + typeof(T).Name + ".");
    }
}
