using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace nondara
{
    // A journal day is a local calendar date, independent of the time zone.
    public sealed class JournalEntry
    {
        internal const int TitleLimit = 100, BodyLimit = 60000;
        private const string Format = "yyyy-MM-dd";
        public string Id = Guid.NewGuid().ToString("N");
        public string Day, Title = "", Body = "";

        internal DateTime Date
        {
            get { return DateTime.ParseExact(Day, Format, CultureInfo.InvariantCulture); }
            set { Day = value.ToString(Format, CultureInfo.InvariantCulture); }
        }

        internal JournalEntry Copy() { return (JournalEntry)MemberwiseClone(); }

        internal bool Matches(string query)
        {
            return String.IsNullOrWhiteSpace(query) || Day.Contains(query) ||
                Title.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
                Body.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        internal void Validate()
        {
            DateTime date;
            if (!DateTime.TryParseExact(Day, Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
                throw new InvalidDataException("日记日期无效。");
            Title = (Title ?? "").Trim();
            if (String.IsNullOrWhiteSpace(Body)) throw new InvalidDataException("请填写日记正文。");
            if (Title.Length > TitleLimit || Body.Length > BodyLimit)
                throw new InvalidDataException("日记标题或正文过长。");
        }
    }

    // Data-only compatibility with 0.1.35. A save or full backup must preserve
    // existing lists, but new profiles do not create any.
    public sealed class ChecklistItem
    {
        public string Id, Text;
        public bool Done;
    }

    public sealed class Checklist
    {
        public string Id, Name;
        public List<ChecklistItem> Items;
    }

    public sealed partial class AppData
    {
        public List<JournalEntry> Journal = new List<JournalEntry>();
        public List<Checklist> Checklists = new List<Checklist>();

        internal void ValidateJournal()
        {
            if (Journal == null) Journal = new List<JournalEntry>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in Journal)
            {
                if (entry == null || String.IsNullOrWhiteSpace(entry.Id) || !ids.Add(entry.Id))
                    throw new InvalidDataException("日记标识缺失或重复。");
                entry.Validate();
            }
        }
    }

    public sealed partial class Store
    {
        internal void SaveJournal(JournalEntry entry, bool create)
        {
            Change(data =>
            {
                if (create) data.Journal.Add(entry.Copy());
                else
                {
                    int index = data.Journal.FindIndex(e => e.Id == entry.Id);
                    if (index < 0) throw new InvalidOperationException("这篇日记已不存在。");
                    data.Journal[index] = entry.Copy();
                }
            });
        }
    }
}
