using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace nondara
{
    // Local calendar days are independent of UTC and daylight-saving changes.
    // Amounts are positive integer fen. Direction is stored separately.
    public sealed class LedgerEntry
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Day, Category, Note = "";
        public bool Income;
        public long Fen;

        internal const int CategoryLength = 20, NoteLength = 200;
        internal const string DateFormat = "yyyy-MM-dd";
        internal decimal Amount { get { return Fen / 100m; } }
        internal string SignedAmount { get { return (Income ? "+" : "−") + Money(Amount); } }
        internal DateTime Date
        {
            get { return DateTime.ParseExact(Day, DateFormat, CultureInfo.InvariantCulture); }
            set { Day = value.ToString(DateFormat, CultureInfo.InvariantCulture); }
        }
        internal LedgerEntry Copy() { return (LedgerEntry)MemberwiseClone(); }

        internal bool Matches(bool? income, string category, string query)
        {
            if (income.HasValue && Income != income.Value) return false;
            if (!String.IsNullOrEmpty(category) && !String.Equals(Category, category, StringComparison.OrdinalIgnoreCase)) return false;
            return String.IsNullOrEmpty(query) || Category.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
                Note.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0 || Day.Contains(query) ||
                Amount.ToString("F2", CultureInfo.InvariantCulture).Contains(query) || SignedAmount.Contains(query);
        }

        internal static bool TryAmount(string text, out long fen)
        {
            fen = 0;
            if (String.IsNullOrWhiteSpace(text) || text.Length > 48) return false;
            string value = text.Normalize(NormalizationForm.FormKC).Trim();
            if (value.StartsWith("¥", StringComparison.Ordinal)) value = value.Substring(1).TrimStart();
            if (value.StartsWith(".", StringComparison.Ordinal)) value = "0" + value;
            // Do not silently round fractional fen or misread a decimal comma.
            if (!Regex.IsMatch(value, @"\A(?:[0-9]+|[0-9]{1,3}(?:,[0-9]{3})+)(?:\.[0-9]{1,2})?\z")) return false;
            decimal amount;
            if (!Decimal.TryParse(value.Replace(",", ""), NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out amount) || amount<=0 || amount>Int64.MaxValue/100m) return false;
            fen = (long)(amount*100m);
            return true;
        }

        internal static string Money(decimal amount)
        {
            return (amount<0 ? "−¥" : "¥") + Math.Abs(amount).ToString("N2", CultureInfo.InvariantCulture);
        }

        internal static string[] Categories(IEnumerable<LedgerEntry> entries, bool income)
        {
            string[] names = income
                ? new[] { "工资", "奖金", "兼职", "生活费", "礼金", "退款", "理财", "其他" }
                : new[] { "餐饮", "交通", "购物", "居家", "学习", "娱乐", "医疗", "旅行", "人情", "其他" };
            return names.Concat(entries.Where(e=>e.Income==income).Select(e=>e.Category))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }
    }

    internal sealed class LedgerMonth
    {
        internal readonly List<LedgerEntry> Entries;
        internal readonly decimal Income, Expense;
        internal decimal Balance { get { return Income-Expense; } }

        internal LedgerMonth(IEnumerable<LedgerEntry> all, DateTime date)
        {
            string prefix = date.ToString("yyyy-MM-", CultureInfo.InvariantCulture);
            Entries = all.Where(e=>e.Day.StartsWith(prefix, StringComparison.Ordinal)).Reverse()
                .OrderByDescending(e=>e.Day, StringComparer.Ordinal).ToList();
            Income = Entries.Where(e=>e.Income).Sum(e=>e.Amount);
            Expense = Entries.Where(e=>!e.Income).Sum(e=>e.Amount);
        }

        internal List<LedgerEntry> Filter(bool? income, string category, string query)
        {
            query = (query ?? "").Trim();
            return Entries.Where(e => e.Matches(income, category, query)).ToList();
        }
    }

    public sealed partial class AppData
    {
        public List<LedgerEntry> Ledger = new List<LedgerEntry>();

        internal void ValidateLedger()
        {
            if (Ledger==null) Ledger = new List<LedgerEntry>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var e in Ledger)
            {
                DateTime date;
                if (e==null || String.IsNullOrWhiteSpace(e.Id) || !ids.Add(e.Id))
                    throw new InvalidDataException("账目标识缺失或重复。");
                if (e.Fen<=0 || !DateTime.TryParseExact(e.Day,LedgerEntry.DateFormat,CultureInfo.InvariantCulture,
                    DateTimeStyles.None,out date)) throw new InvalidDataException("账目日期或金额无效。");
                e.Category = (e.Category ?? "").Trim();
                e.Note = (e.Note ?? "").Trim();
                if (e.Category.Length==0 || e.Category.Length>LedgerEntry.CategoryLength || e.Note.Length>LedgerEntry.NoteLength)
                    throw new InvalidDataException("请检查账目分类和备注。");
            }
        }
    }

    public sealed partial class Store
    {
        internal void SaveEntry(LedgerEntry entry, bool create)
        {
            Change(data=>
            {
                if (create) data.Ledger.Add(entry.Copy());
                else
                {
                    int index = data.Ledger.FindIndex(e=>e.Id==entry.Id);
                    if (index<0) throw new InvalidOperationException("这笔账目已不存在。");
                    data.Ledger[index] = entry.Copy();
                }
            });
        }

        internal void DeleteEntry(string id)
        {
            Change(data=>
            {
                if (data.Ledger.RemoveAll(e=>e.Id==id)!=1) throw new InvalidOperationException("这笔账目已不存在。");
            });
        }
    }
}
