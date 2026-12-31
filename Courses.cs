using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace nondara
{
    // A course is a weekly meeting, not a task. Civil dates and minutes keep
    // a class at 08:00 local time, even across DST and time-zone changes.
    public sealed class Course
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Name = "", Location = "", Teacher = "";
        public string FirstMonday = "", Campus = "", TermId = "";
        public int StartPeriod, EndPeriod;
        public string Place() { return String.Join(" ", new[] { Campus, Location }.Where(x => !String.IsNullOrWhiteSpace(x))); }
        public int Weekday, StartMinute, EndMinute;
        public List<int> Weeks = new List<int>();

        public Course Clone()
        {
            var copy = (Course)MemberwiseClone();
            copy.Weeks = new List<int>(Weeks);
            return copy;
        }

        public static DateTime Monday(DateTime day)
        {
            return day.Date.AddDays(-(((int)day.DayOfWeek + 6) % 7));
        }

        public static string DateKey(DateTime day) { return day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }

        public DateTime TermStart()
        {
            DateTime date;
            if (!DateTime.TryParseExact(FirstMonday, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
                || date.DayOfWeek != DayOfWeek.Monday)
                throw new FormatException("请选择第一教学周的周一。");
            return date;
        }

        public static string DayLabel(int day) { return "周" + "一二三四五六日"[day - 1]; }
        public static string TimeLabel(int minute) { return (minute / 60).ToString("00") + ":" + (minute % 60).ToString("00"); }
        public string Hours() { return TimeLabel(StartMinute) + " – " + TimeLabel(EndMinute); }

        public string WeekLabel()
        {
            var spans = new List<string>();
            for (int i = 0; i < Weeks.Count; i++)
            {
                int first = Weeks[i];
                int step = i + 1 < Weeks.Count ? Weeks[i + 1] - Weeks[i] : 0;
                if (step == 1 || (step == 2 && i + 2 < Weeks.Count && Weeks[i + 2] == first + 4))
                {
                    while (i + 1 < Weeks.Count && Weeks[i + 1] - Weeks[i] == step) i++;
                    spans.Add(first + "-" + Weeks[i] + (step == 2 ? (first % 2 == 0 ? "双" : "单") : ""));
                }
                else spans.Add(first.ToString(CultureInfo.InvariantCulture));
            }
            return String.Join("、", spans);
        }

        public DateTime Meeting(int week) { return TermStart().AddDays(7 * (week - 1) + Weekday - 1); }

        public int WeekAt(DateTime date)
        {
            int days = (date.Date - TermStart()).Days;
            return days < 0 ? 0 : 1 + days / 7;
        }

        public IEnumerable<DateTime> Dates(DateTime from, DateTime through)
        {
            var first = TermStart().AddDays(Weekday - 1);
            foreach (int week in Weeks)
            {
                var day = first.AddDays(7 * (week - 1));
                if (day > through.Date) yield break;
                if (day >= from.Date) yield return day;
            }
        }

        public void Validate()
        {
            if (String.IsNullOrWhiteSpace(Id) || String.IsNullOrWhiteSpace(Name)) throw new FormatException("请输入课程名称。");
            if (Weekday < 1 || Weekday > 7) throw new FormatException("星期应为周一至周日。");
            if (StartMinute < 0 || StartMinute >= 1440 || EndMinute > 1440 || EndMinute <= StartMinute)
                throw new FormatException("下课时间须晚于上课时间，且在同一天内。");
            if (Weeks == null || Weeks.Count == 0 || Weeks.Any(w => w < 1 || w > 53))
                throw new FormatException("教学周须在 1 至 53 之间。");
            Name = Name.Trim();
            Location = (Location ?? "").Trim();
            Teacher = (Teacher ?? "").Trim();
            Campus = (Campus ?? "").Trim();
            Weeks = Weeks.Distinct().OrderBy(w => w).ToList();
            if ((DateTime.MaxValue.Date - TermStart()).Days < 7 * (Weeks.Last() - 1) + Weekday - 1)
                throw new FormatException("教学周超出日历范围。");
        }

        internal string Key()
        {
            return String.Join("\n", FirstMonday, Weekday.ToString(), StartMinute.ToString(), EndMinute.ToString(),
                String.Join(",", Weeks), Name, Campus, Location, Teacher);
        }
    }

    public sealed partial class AppData
    {
        public List<Course> Courses = new List<Course>();

        internal void ValidateCourses()
        {
            if (Courses == null) Courses = new List<Course>();
            var ids = new HashSet<string>();
            foreach (var course in Courses)
            {
                if (course == null || !ids.Add(course.Id)) throw new InvalidDataException("课程数据无效或编号重复。");
                course.Validate();
            }
            EnsureTerm();
            foreach (var course in Courses.Where(c => c.TermId == Term.Id)) Term.Assign(course);
        }

        public int ImportCourses(IEnumerable<Course> items)
        {
            var keys = new HashSet<string>(Courses.Select(c => c.Key()), StringComparer.OrdinalIgnoreCase);
            var fresh = new List<Course>();
            foreach (var item in items)
            {
                var course = item.Clone();
                course.Validate();
                if (!keys.Add(course.Key())) continue;
                course.Id = Guid.NewGuid().ToString("N");
                fresh.Add(course);
            }
            Courses.AddRange(fresh);
            return fresh.Count;
        }

        internal void SaveCourse(Course value)
        {
            var copy = value.Clone();
            if (Term != null && copy.TermId == Term.Id) Term.Assign(copy);
            copy.Validate();
            if (Courses.Any(c => c.Id != copy.Id && String.Equals(c.Key(), copy.Key(), StringComparison.OrdinalIgnoreCase)))
                throw new FormatException("这门课的时间和教学周已存在。");
            int index = Courses.FindIndex(c => c.Id == copy.Id);
            if (index >= 0) Courses[index] = copy;
            else Courses.Add(copy);
        }
    }

    public static class CourseSheet
    {
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        private static readonly string[][] Template = {
            new[] { "课程名称", "星期", "开始时间", "结束时间", "教学周", "上课地点", "授课教师" },
            new[] { "高等数学", "周一", "08:00", "09:40", "1-16", "明德楼 201", "林老师" },
            new[] { "设计基础", "周三", "14:00", "15:35", "1-16单", "美术馆 102", "陈老师" },
            new[] { "大学英语", "周五", "10:00", "11:40", "2-10双、13、15", "文科楼 305", "周老师" }
        };

        public static void SaveTemplate(string path)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                if (Path.GetExtension(path).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
                    DataExchange.WriteSheet(temp, "课程表", Template, template: true);
                else File.WriteAllLines(temp, Template.Select(row => String.Join(",", row)), new UTF8Encoding(true));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        public static int ParseMinute(string input, bool allowEnd = false)
        {
            string text = (input ?? "").Trim().Replace('：', ':');
            int minutes = -1;
            var match = Regex.Match(text, @"^([0-9]{1,2}):?([0-9]{2})(?::00)?$");
            if (match.Success)
            {
                int m = Int32.Parse(match.Groups[2].Value);
                if (m < 60) minutes = 60 * Int32.Parse(match.Groups[1].Value) + m;
            }
            else
            {
                // Excel stores a time-only cell as a fraction of a local day.
                double serial;
                if (Double.TryParse(text, NumberStyles.Float, Invariant, out serial) && serial >= 0 && serial <= 1)
                    minutes = (int)Math.Round(serial * 1440);
            }
            if (minutes < 0 || minutes > (allowEnd ? 1440 : 1439)) throw new FormatException("时间格式应为 08:30 或 0830。");
            return minutes;
        }

        public static int ParseDay(string input)
        {
            string value = (input ?? "").Trim().Replace("星期", "").Replace("周", "").Replace("礼拜", "").Replace("天", "日");
            if (value.Length == 1)
            {
                int i = "一二三四五六日".IndexOf(value[0]);
                if (i >= 0) return i + 1;
                if (value[0] >= '1' && value[0] <= '7') return value[0] - '0';
            }
            for (int day = 1; day <= 7; day++)
            {
                string name = ((DayOfWeek)(day % 7)).ToString();
                if (String.Equals(name, value, StringComparison.OrdinalIgnoreCase) ||
                    String.Equals(name.Substring(0, 3), value, StringComparison.OrdinalIgnoreCase)) return day;
            }
            throw new FormatException("星期应为周一至周日或 1 至 7。");
        }

        public static List<int> ParseWeeks(string input)
        {
            var weeks = new SortedSet<int>();
            string value = Regex.Replace(input ?? "", @"\s+", "").Replace("第", "").Replace("周", "")
                .Replace('（', '(').Replace('）', ')').Replace("(单)", "单").Replace("(双)", "双");
            foreach (string part in value.Split(',', '，', '、', ';', '；'))
            {
                var match = Regex.Match(part, @"^([0-9]{1,2})(?:[-~—–－～至]([0-9]{1,2}))?([单双]?)$");
                if (!match.Success) throw new FormatException("教学周示例为 1-16、1-16单 或 2、5、8-12。");
                int first = Int32.Parse(match.Groups[1].Value);
                int last = match.Groups[2].Success ? Int32.Parse(match.Groups[2].Value) : first;
                if (first < 1 || last > 53 || first > last) throw new FormatException("教学周须从小到大填写，范围为 1 至 53。");
                string parity = match.Groups[3].Value;
                int begin = first;
                if (parity != "" && first % 2 != (parity == "单" ? 1 : 0)) begin++;
                if (begin > last) throw new FormatException("指定范围内没有符合单双周条件的日期。");
                for (int week = begin; week <= last; week += parity == "" ? 1 : 2) weeks.Add(week);
            }
            return weeks.ToList();
        }

        private static string Column(string text)
        {
            switch ((text ?? "").Trim().TrimStart('\uFEFF').ToLowerInvariant().Replace(" ", ""))
            {
                case "课程名称": case "课程名": case "课程": case "名称": case "name": case "course": return "name";
                case "上课时间": case "开始时间": case "开始": case "start": case "time": return "start";
                case "结束时间": case "下课时间": case "结束": case "end": return "end";
                case "星期": case "星期几": case "周几": case "weekday": case "day": return "day";
                case "教学周": case "周次": case "上课周次": case "weeks": case "week": return "weeks";
                case "教学区": case "校区": case "campus": return "campus";
                case "地点": case "教室": case "上课地点": case "location": case "room": return "location";
                case "教师": case "老师": case "任课教师": case "授课教师": case "teacher": return "teacher";
                default: return "";
            }
        }

        private static List<List<string>> ReadRows(string path)
        {
            if (new FileInfo(path).Length > 64 * 1024 * 1024) throw new InvalidDataException("课表文件过大。");
            int unused;
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".xlsx": return DataExchange.ReadSheet(path, out unused);
                case ".csv":
                    string text;
                    try { text = File.ReadAllText(path, new UTF8Encoding(false, true)); }
                    catch (DecoderFallbackException) { text = File.ReadAllText(path, Encoding.GetEncoding(54936)); }
                    return DataExchange.ParseCsv(text);
                default: throw new InvalidDataException("请选择 .xlsx 或 .csv 课表。");
            }
        }

        public static List<Course> Load(string path, DateTime monday)
        {
            var rows = ReadRows(path);
            int header = rows.FindIndex(row => row.Any(v => !String.IsNullOrWhiteSpace(v)));
            if (header < 0) throw new InvalidDataException("课表为空。");
            var columns = new Dictionary<string, int>();
            for (int i = 0; i < rows[header].Count; i++)
            {
                var field = Column(rows[header][i]);
                if (field.Length == 0) continue;
                if (columns.ContainsKey(field)) throw new InvalidDataException("表头重复：" + rows[header][i]);
                columns.Add(field, i);
            }
            if (!new[] { "name", "day", "start", "weeks" }.All(columns.ContainsKey))
                throw new InvalidDataException("请检查表头，需要课程名称、星期、开始时间和教学周。");
            var courses = new List<Course>();
            for (int i = header + 1; i < rows.Count; i++)
            {
                var row = rows[i];
                if (row.All(String.IsNullOrWhiteSpace)) continue;
                try
                {
                    Func<string, string> get = col => columns.ContainsKey(col) && columns[col] < row.Count
                        ? row[columns[col]].Trim() : "";
                    string start = get("start"), end = get("end");
                    if (end.Length == 0)
                    {
                        string[] times = start.Split('-', '~', '–', '—', '至', '～');
                        if (times.Length != 2) throw new FormatException("请填写结束时间或时间段，如 08:00-09:40。");
                        start = times[0];
                        end = times[1];
                    }
                    var course = new Course {
                        Name = get("name"), Campus = get("campus"), Location = get("location"), Teacher = get("teacher"),
                        FirstMonday = Course.DateKey(monday), Weekday = ParseDay(get("day")),
                        StartMinute = ParseMinute(start), EndMinute = ParseMinute(end, true),
                        Weeks = ParseWeeks(get("weeks"))
                    };
                    course.Validate();
                    courses.Add(course);
                }
                catch (FormatException problem)
                {
                    throw new InvalidDataException("课表第 " + (i + 1) + " 行：" + problem.Message, problem);
                }
            }
            if (courses.Count == 0) throw new InvalidDataException("没有可导入的课程。");
            return courses;
        }
    }
}
