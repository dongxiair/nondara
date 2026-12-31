using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace nondara
{
    public sealed class ReminderPlan
    {
        public bool Enabled = true;
        public List<ReminderRule> Rules = new List<ReminderRule>();
        public string Method = "system";
        public string Overdue = "once";
        public int IntervalHours = 24;
        public int DigestHour = 9;

        public ReminderPlan Clone()
        {
            var plan = (ReminderPlan)MemberwiseClone();
            plan.Rules = Rules.Select(r => r.Clone()).ToList();
            return plan;
        }

        public bool NotifySystem() { return Method == "system" || Method == "both"; }
        public bool PlaySound() { return Method == "sound" || Method == "both"; }

        public static string Policy(string stored)
        {
            if (stored == "interval" || stored == "repeat") return "repeat";
            if (stored == "digest" || stored == "daily") return "daily";
            return "once";
        }

        public static string MethodLabel(string method)
        {
            switch (method)
            {
                case "both": return "消息通知和声音";
                case "sound": return "声音";
                case "system": return "消息通知";
                default: return "仅通知中心";
            }
        }

        public static string RuleLabel(ReminderRule rule)
        {
            if (rule.Mode == "time") return rule.AtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
            if (rule.Mode == "percent") return "剩余 " + rule.Value + "%";
            if (rule.Value == 0) return "截止时";
            if (rule.Value % 1440 == 0) return "提前 " + rule.Value / 1440 + " 天";
            if (rule.Value % 60 == 0) return "提前 " + rule.Value / 60 + " 小时";
            return "提前 " + rule.Value + " 分钟";
        }

        public string Schedule()
        {
            if (Rules.Count == 0) return "无提前或截止提醒";
            var parts = new List<string>();
            var before = Rules.Where(r => r.Mode == "offset" && r.Value > 0).OrderByDescending(r => r.Value)
                .Select(r => RuleLabel(r).Substring("提前 ".Length)).ToArray();
            if (before.Length > 0) parts.Add("提前 " + String.Join("、", before));
            parts.AddRange(Rules.Where(r => r.Mode != "offset").Select(RuleLabel));
            if (Rules.Any(r => r.Mode == "offset" && r.Value == 0)) parts.Add("截止时");
            return String.Join("  ·  ", parts);
        }

        public void ApplyTo(TaskItem task)
        {
            task.Reminders = Rules.Select(r => r.Clone()).ToList();
            task.ReminderMethod = Method;
            task.OverduePolicy = Overdue;
            task.OverdueIntervalHours = IntervalHours;
            task.OverdueDigestHour = DigestHour;
            task.Mute = !Enabled;
        }
    }

    // Empty names and colours follow the app defaults. Fonts are resolved on the
    // rendering machine so a backup remains usable when a typeface is missing.
    public sealed class DialTypography
    {
        public string TextFont = "", NumberFont = "", TextColor = "", NumberColor = "";
        // A finish never replaces the saved solid colour.
        public string TextFinish = "", NumberFinish = "";
        public int Scale = 100;
        public bool Bold = true, Outline = true;
        internal const int MinimumScale = 85, MaximumScale = 120;
        internal bool HasGold { get { return !String.IsNullOrEmpty(NumberFinish) || !String.IsNullOrEmpty(TextFinish); } }

        internal DialTypography Copy() { return (DialTypography)MemberwiseClone(); }

        internal static string ColorCode(string input)
        {
            string value = (input ?? "").Trim();
            if (value.StartsWith("#",StringComparison.Ordinal)) value = value.Substring(1);
            return value.Length == 6 && value.All(Uri.IsHexDigit) ? "#" + value.ToUpperInvariant() : "";
        }

        private static string Finish(string value)
        {
            return value=="amber" || value=="champagne" || value=="rose" ? value : "";
        }

        internal void Normalize()
        {
            TextFont = (TextFont ?? "").Trim();
            NumberFont = (NumberFont ?? "").Trim();
            TextColor = ColorCode(TextColor);
            NumberColor = ColorCode(NumberColor);
            TextFinish = Finish(TextFinish);
            NumberFinish = Finish(NumberFinish);
            Scale = Math.Max(MinimumScale,Math.Min(MaximumScale,Scale));
        }
    }

    public sealed partial class AppData
    {
        public DialTypography DialText = new DialTypography();
        // Null identifies a snapshot written before the per-priority settings existed.
        public List<ReminderPlan> ReminderPresets;
        public List<string> Categories = new List<string> {
            "产品/发布", "工作/项目", "工作/例会", "设计/协作", "个人/学习", "个人/整理"
        };
        public List<string> Tags = new List<string>();

        private string LegacyMethod()
        {
            return SystemNotifications ? (Sound ? "both" : "system") : (Sound ? "sound" : "center");
        }

        private ReminderPlan LegacyPlan(int priority)
        {
            List<ReminderRule> rules;
            if (!PriorityReminders.TryGetValue(priority.ToString(CultureInfo.InvariantCulture), out rules) || rules == null)
                rules = GlobalReminders;
            return new ReminderPlan {
                Method = LegacyMethod(),
                Rules = rules.Where(r => r != null).Select(r => r.Clone()).ToList()
            };
        }

        internal void SetInitialPresets()
        {
            // Only new installations get graduated schedules. Existing snapshots retain
            // the user's original global, category and per-priority timing and channels.
            ReminderPresets = Enumerable.Range(0, 6).Select(LegacyPlan).ToList();
            for (int level = 0; level < 6; level++)
                ReminderPresets[level].Rules = ReminderPresets[level].Rules.Skip(Math.Min(level, 4)).ToList();
            ReminderPresets[5].Method = "center";
        }

        public ReminderPlan Preset(int priority)
        {
            return ReminderPresets == null ? LegacyPlan(priority) : ReminderPresets[priority];
        }

        public ReminderPlan PlanFor(TaskItem task)
        {
            if (task.CompletedUtc.HasValue && task.ArchivedPlan != null) return task.ArchivedPlan;
            var preset = Preset(task.Priority);
            if (task.Reminders == null && !task.Mute) return preset;
            return new ReminderPlan {
                Enabled = !task.Mute,
                Rules = task.Reminders ?? preset.Rules,
                Method = String.IsNullOrEmpty(task.ReminderMethod) ? LegacyMethod() : task.ReminderMethod,
                Overdue = ReminderPlan.Policy(task.OverduePolicy),
                IntervalHours = task.OverdueIntervalHours, DigestHour = task.OverdueDigestHour
            };
        }

        public static string[] TagNames(string tags)
        {
            return (tags ?? "").Split(new[] { ',', '，', ';', '；', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        private static Dictionary<string,string> Names(List<string> names)
        {
            var result = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in names) Register(result, name);
            return result;
        }

        private static string Register(Dictionary<string,string> names, string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0) return "";
            string stored;
            if (names.TryGetValue(name, out stored)) return stored;
            names[name] = name;
            return name;
        }

        internal void NormalizePreferences()
        {
            if (DialText == null) DialText = new DialTypography();
            DialText.Normalize();
            if (InterfaceTheme == "light" || InterfaceTheme == "dark") Theme = InterfaceTheme;
            InterfaceTheme = "";
            if (Theme != "light" && Theme != "system") Theme = "dark";

            bool legacy = ReminderPresets == null;
            if (legacy) ReminderPresets = Enumerable.Range(0, 6).Select(LegacyPlan).ToList();
            if (ReminderPresets.Count != 6 || ReminderPresets.Any(p => p == null || p.Rules == null ||
                p.Rules.Any(r => r == null) || p.IntervalHours < 1 || p.DigestHour < 0 || p.DigestHour > 23))
                throw new InvalidDataException("提醒预设无效。");

            var categories = Names(Categories ?? new List<string>());
            var tags = Names(Tags ?? new List<string>());
            foreach (var task in Tasks)
            {
                // Materialize old category and overdue overrides once, before canonicalizing names.
                if (legacy && task.Reminders == null && task.ArchivedPlan == null)
                {
                    List<ReminderRule> prior;
                    if (!String.IsNullOrEmpty(task.Category) && CategoryReminders.TryGetValue(task.Category, out prior) && prior != null)
                        task.Reminders = prior.Select(r => r.Clone()).ToList();
                    else if (ReminderPlan.Policy(task.OverduePolicy) != "once")
                        task.Reminders = Preset(task.Priority).Clone().Rules;
                }
                if (task.CompletedUtc.HasValue)
                {
                    if (task.ArchivedPlan != null && (task.ArchivedPlan.Rules == null || task.ArchivedPlan.Rules.Any(r => r == null)))
                        throw new InvalidDataException("归档任务的提醒规则无效。");
                    if (task.ArchivedPlan == null)
                    {
                        task.ArchivedPlan = PlanFor(task).Clone();
                        Register(categories, task.Category);
                        foreach (var name in TagNames(task.Tags)) Register(tags, name);
                    }
                    continue;
                }
                task.ArchivedPlan = null;
                task.Category = Register(categories, task.Category);
                task.Tags = String.Join(",", TagNames(task.Tags).Select(t => Register(tags, t)));
            }
            foreach (var panel in Panels)
            {
                panel.Category = Register(categories, panel.Category);
                panel.Tag = Register(tags, panel.Tag);
            }
            Categories = categories.Values.ToList();
            Tags = tags.Values.ToList();
        }

        // Keep the original task fields for older backups, CSV and JSON interchange.
        public void EditName(bool tag, string original, string replacement)
        {
            var names = tag ? Tags : Categories;
            bool remove = replacement == null;
            string next = (replacement ?? "").Trim();
            if (!remove && (next.Length == 0 || (tag && next.IndexOfAny(new[] { ',', '，', ';', '；', '\r', '\n' }) >= 0)))
                throw new ArgumentException(tag ? "请输入单个标签名，不含分隔符。" : "请输入分类名称。");
            if (!tag && (next == "未分类" || next == "所有分类")) throw new ArgumentException("请换一个分类名。");
            if (!remove && names.Any(n => n != original && String.Equals(n, next, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("名称已存在。");
            if (original == null) { if (!remove) names.Add(next); return; }
            int index = names.IndexOf(original);
            if (index < 0) throw new ArgumentException("找不到原名称。");
            if (remove) names.RemoveAt(index); else names[index] = next;
            foreach (var task in Tasks)
            {
                if (task.CompletedUtc.HasValue) continue;
                if (tag) task.Tags = String.Join(",", TagNames(task.Tags).Select(t => t == original ? next : t).Where(t => t.Length > 0));
                else if (task.Category == original) task.Category = next;
            }
            foreach (var panel in Panels)
            {
                if (tag && panel.Tag == original) panel.Tag = next;
                if (!tag && panel.Category == original) panel.Category = next;
            }
            if (!tag && CategoryReminders.ContainsKey(original))
            {
                var rules = CategoryReminders[original];
                CategoryReminders.Remove(original);
                if (!remove) CategoryReminders[next] = rules;
            }
        }
    }
}
