using System;
using System.Collections.Generic;
using System.Linq;

namespace nondara
{
    internal enum GanttScale { Day, Week, Month, Fit }

    // Dates on the axis are local calendar dates. Keep the original UTC
    // instants on the tasks, including their seconds and reminder settings.
    internal sealed class GanttRange
    {
        internal readonly DateTime First, Last;
        internal readonly int Days;
        internal readonly GanttScale Scale;

        internal GanttRange(DateTime focus, GanttScale scale, IList<TaskItem> tasks)
        {
            Scale = scale;
            First = Last = focus.Date;
            if (scale == GanttScale.Fit && tasks.Count != 0)
            {
                First = tasks.Min(t => t.StartUtc.ToLocalTime().Date);
                Last = tasks.Max(t => LastDay(t));
            }
            else if (scale == GanttScale.Month)
            {
                First = First.AddDays(1 - First.Day);
                Last = First.AddDays(DateTime.DaysInMonth(First.Year, First.Month) - 1);
            }
            else if (scale != GanttScale.Day)
            {
                First = Course.Monday(First);
                Last = First.AddDays(Math.Min(6, (DateTime.MaxValue.Date - First).Days));
            }
            Days = (Last - First).Days + 1;
        }

        // An interval ending exactly at midnight occupies the previous day.
        // A zero-length milestone at midnight belongs to the new day.
        private static DateTime LastDay(TaskItem task)
        {
            return (task.DueUtc > task.StartUtc ? task.DueUtc.AddTicks(-1) : task.StartUtc).ToLocalTime().Date;
        }

        internal bool Includes(TaskItem task)
        {
            return !task.DeletedUtc.HasValue && task.StartUtc.ToLocalTime().Date <= Last && LastDay(task) >= First;
        }

        internal double Fraction(DateTime local)
        {
            return (local - First).TotalDays / Days;
        }

        internal DateTime DayAt(double fraction)
        {
            return First.AddDays(Math.Min(Days-1, Math.Max(0, Math.Floor(fraction*Days))));
        }

        internal DateTime? Shift(DateTime focus, int direction)
        {
            if (Scale == GanttScale.Fit || (direction < 0 ? First == DateTime.MinValue.Date : Last == DateTime.MaxValue.Date))
                return null;
            if (Scale == GanttScale.Month) return focus.AddMonths(direction);
            int step = direction * (Scale == GanttScale.Day ? 1 : 7);
            return focus.AddDays(Math.Min((DateTime.MaxValue.Date-focus.Date).Days,
                Math.Max((DateTime.MinValue.Date-focus.Date).Days, step)));
        }
    }
}
