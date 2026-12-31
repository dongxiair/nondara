using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace nondara
{
    public sealed class LessonPeriod
    {
        public int Start, End;
        public LessonPeriod() { }
        public LessonPeriod(int start, int end) { Start = start; End = end; }
    }

    // A schedule refers to civil days. Only explicitly linked classes follow a timetable change.
    public sealed class AcademicTerm
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Name = "本学期";
        public string StartDate, EndDate;
        public int WeekCount;
        public List<LessonPeriod> Periods = new List<LessonPeriod>();

        public static AcademicTerm Create(DateTime start, int weeks)
        {
            var term = new AcademicTerm { StartDate = Course.DateKey(start), WeekCount = weeks };
            term.EndDate = Course.DateKey(term.Monday().AddDays(7 * weeks - 1));
            // Editable initial values only. Courses and the week view always use the saved times.
            term.Periods.AddRange(new[] {
                new LessonPeriod(480, 525), new LessonPeriod(535, 580),
                new LessonPeriod(600, 645), new LessonPeriod(655, 700),
                new LessonPeriod(840, 885), new LessonPeriod(890, 935),
                new LessonPeriod(955, 1000), new LessonPeriod(1010, 1055),
                new LessonPeriod(1140, 1185), new LessonPeriod(1195, 1240)
            });
            return term;
        }

        public AcademicTerm Clone()
        {
            var copy = (AcademicTerm)MemberwiseClone();
            copy.Periods = Periods.Select(p => new LessonPeriod(p.Start, p.End)).ToList();
            return copy;
        }

        private static DateTime Date(string date)
        {
            DateTime d;
            if (!DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d))
                throw new FormatException("请选择有效的学期日期。");
            return d;
        }

        public DateTime Start() { return Date(StartDate); }
        public DateTime End() { return Date(EndDate); }
        public DateTime Monday() { return Course.Monday(Start()); }
        public static int WeeksBetween(DateTime start, DateTime end)
        {
            return end < start ? 0 : (end.Date - Course.Monday(start)).Days / 7 + 1;
        }

        public bool Includes(int week, int day)
        {
            if (week < 1 || week > WeekCount || day < 1 || day > 7) return false;
            int delta = 7 * (week - 1) + day - 1;
            var monday = Monday();
            return delta >= (Start() - monday).Days && delta <= (End() - monday).Days;
        }

        public void Validate()
        {
            Name = (Name ?? "").Trim();
            if (Name.Length == 0) throw new FormatException("请输入学期名称。");
            if (String.IsNullOrWhiteSpace(Id)) throw new FormatException("学期编号无效。");
            if (End() < Start()) throw new FormatException("学期结束日期不能早于开始日期。");
            if (WeekCount < 1 || WeekCount > 53 || WeeksBetween(Start(), End()) != WeekCount)
                throw new FormatException("学期日期和教学周数不一致，支持 1 至 53 周。");
            if (Periods == null || Periods.Count < 1 || Periods.Count > 1440)
                throw new FormatException("请至少设置一节课，每节课至少 1 分钟。");
            int previous = 0;
            for (int i = 0; i < Periods.Count; i++)
            {
                var p = Periods[i];
                if (p == null || p.Start < 0 || p.End > 1440 || p.Start >= p.End)
                    throw new FormatException("第 " + (i + 1) + " 节的结束时间须晚于开始时间。");
                if (p.Start < previous)
                    throw new FormatException("第 " + (i + 1) + " 节与上一节时间重叠或顺序颠倒。");
                previous = p.End;
            }
        }

        public void Assign(Course course)
        {
            string title = String.IsNullOrWhiteSpace(course.Name) ? "课程" : "「" + course.Name.Trim() + "」";
            if (course.Weeks == null || course.Weeks.Count == 0) throw new FormatException("请至少选择一个教学周。");
            foreach (int week in course.Weeks)
                if (!Includes(week, course.Weekday))
                    throw new FormatException(title + "第 " + week + " 周的上课日期超出学期。");
            if (course.StartPeriod != 0 || course.EndPeriod != 0)
            {
                if (course.StartPeriod < 1 || course.EndPeriod < course.StartPeriod || course.EndPeriod > Periods.Count)
                    throw new FormatException(title + "的节次不在范围内，请先调整课程。");
                course.StartMinute = Periods[course.StartPeriod - 1].Start;
                course.EndMinute = Periods[course.EndPeriod - 1].End;
            }
            course.TermId = Id;
            course.FirstMonday = Course.DateKey(Monday());
            course.Validate();
        }

        // Exact matching only. Importing a 09:37 end must never round it to the next bell.
        public void MatchPeriods(Course course)
        {
            int first = Periods.FindIndex(p => p.Start == course.StartMinute);
            int last = Periods.FindIndex(p => p.End == course.EndMinute);
            if (first < 0 || last < first) return;
            course.StartPeriod = first + 1;
            course.EndPeriod = last + 1;
        }
    }

    public sealed partial class AppData
    {
        public AcademicTerm Term;
        public bool CourseReminders = true;
        public int CourseLeadMinutes = 10;

        internal void EnsureTerm()
        {
            if (Term == null)
            {
                var today = Course.Monday(DateTime.Today);
                var latest = Courses.GroupBy(c => c.TermStart())
                    .OrderByDescending(g => g.Key <= today && g.Any(c => c.Meeting(c.Weeks.Last()) >= today))
                    .ThenByDescending(g => g.Key).FirstOrDefault();
                var start = latest == null ? today : latest.Key;
                int length = latest == null ? 16 : Math.Max(16, latest.Max(c => c.Weeks.Last()));
                if ((DateTime.MaxValue.Date - start).Days < 7 * length - 1) start = today;
                Term = AcademicTerm.Create(start, length);
            }
            Term.Validate();
            CourseLeadMinutes = Math.Max(0, Math.Min(1440, CourseLeadMinutes));
        }

        internal void ApplyTerm(AcademicTerm next, bool includeLegacy)
        {
            var proposed = next.Clone();
            proposed.Validate();
            var updated = new List<Course>();
            foreach (var item in Courses)
            {
                var course = item.Clone();
                if (includeLegacy && String.IsNullOrEmpty(course.TermId) && course.TermStart() == Term.Monday())
                {
                    Term.MatchPeriods(course);
                    if (course.StartPeriod == 0) proposed.MatchPeriods(course);
                    course.TermId = proposed.Id;
                }
                if (course.TermId == proposed.Id) proposed.Assign(course);
                updated.Add(course);
            }
            Term = proposed;
            Courses = updated;
        }
    }
}
