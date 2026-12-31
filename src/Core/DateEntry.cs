using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace nondara
{
    // An editor value is local wall time. The task editor checks the time zone
    // and converts to UTC only when saving the task.
    internal static class DateEntry
    {
        internal const string Format = "yyyy-MM-dd HH:mm:ss";
        private static readonly string[] Dates = { "yyyy-M-d", "yyyy/M/d", "yyyy.M.d", "yyyy年M月d日", "yyyyMMdd" };
        private static readonly string[] Times = { "H:m", "H:m:s", "HHmm", "HHmmss", "H时m分", "H时m分s秒" };

        internal static DateTime WholeSecond(DateTime value)
        {
            return new DateTime(value.Ticks - value.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Unspecified);
        }

        internal static bool TryParse(string text, DateTime basis, out DateTime result)
        {
            result = default(DateTime);
            if (String.IsNullOrWhiteSpace(text) || text.Length > 80) return false;
            string normalized;
            try { normalized = text.Normalize(NormalizationForm.FormKC); }
            catch (ArgumentException) { return false; }
            normalized = normalized.Trim().Replace("日", "日 ");
            int separator = normalized.IndexOf('T');
            if (separator >= 0)
            {
                if (separator == 0 || separator == normalized.Length - 1 ||
                    !Char.IsDigit(normalized[separator - 1]) || !Char.IsDigit(normalized[separator + 1])) return false;
                normalized = normalized.Replace('T', ' ');
            }
            string[] parts = normalized.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0 || parts.Length > 2) return false;
            string first = parts[0];
            if (parts.Length == 1 && (first.Length == 12 || first.Length == 14) && first.All(Char.IsDigit))
                parts = new[] { first.Substring(0, 8), first.Substring(8) };

            DateTime date;
            bool hasDate = DateTime.TryParseExact(parts[0], Dates, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out date);
            if (!hasDate && parts.Length > 1) return false;
            if (!hasDate) date = basis.Date;
            var time = WholeSecond(basis).TimeOfDay;
            if (!hasDate || parts.Length == 2)
            {
                DateTime clock;
                if (!DateTime.TryParseExact(parts[parts.Length - 1], Times, CultureInfo.InvariantCulture,
                    DateTimeStyles.NoCurrentDateDefault, out clock)) return false;
                time = clock.TimeOfDay;
            }
            result = DateTime.SpecifyKind(date + time, DateTimeKind.Unspecified);
            return true;
        }
    }
}
