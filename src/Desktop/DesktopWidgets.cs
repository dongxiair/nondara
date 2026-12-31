using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace nondara
{
    internal static partial class WidgetFace
    {
        internal static readonly Color Iris = Color.FromArgb(181, 171, 255);
        internal static readonly Color Indigo = Color.FromArgb(85, 62, 201);

        private sealed class Appearance
        {
            internal Color Surface, Text, Muted, Accent;
        }

        internal static void Paint(Graphics graphics, Rectangle bounds, TaskItem task, DateTime now, string theme, bool compact)
        {
            Paint(graphics, bounds, task, Dial.Read(task, now), theme, compact);
        }

        internal static string ReadingKey(DialReading dial)
        {
            return dial.Display + dial.Status + dial.Urgency +
                (int)(dial.Progress * 1000) + "/" + (int)(dial.Ring * 750);
        }

        private static Appearance GetAppearance(string theme, TaskItem task, DialReading dial)
        {
            theme = (theme ?? "").ToLowerInvariant();
            bool light = ThemeIsLight(theme);
            bool reference = theme == "reference" || theme.Contains("参考");
            Color accent = Accent(task, dial, light, reference);
            Color surface = reference ? Color.FromArgb(38, 55, 76) : light ? Color.FromArgb(224, 229, 249) : Color.FromArgb(15, 19, 38);
            if (dial.Urgency != "normal") surface = Mix(surface, accent, .035);
            return new Appearance
            {
                Accent = accent,
                Surface = surface,
                Text = DefaultInk(light),
                Muted = light ? Color.FromArgb(71, 86, 103) : Color.FromArgb(183, 198, 221)
            };
        }

        internal static Color DefaultInk(bool light)
        {
            return light ? Color.FromArgb(22,34,49) : Color.FromArgb(242,246,252);
        }

        internal static Color Accent(TaskItem task, DialReading dial, string theme)
        {
            return Accent(task, dial, ThemeIsLight(theme), theme == "reference");
        }

        private static Color Accent(TaskItem task, DialReading dial, bool light, bool reference)
        {
            Color custom;
            if (dial.UntilStart)
                return TryColor(task.Color, out custom) ? custom :
                    light ? Color.FromArgb(38,103,177) : Color.FromArgb(141,202,255);
            if (dial.Urgency != "normal" && TryColor(dial.UrgencyColor, out custom)) return custom;
            switch (dial.Urgency)
            {
                case "yellow": return light ? Color.FromArgb(136, 100, 12) : Color.FromArgb(244, 208, 113);
                case "orange": return light ? Color.FromArgb(164, 68, 12) : Color.FromArgb(255, 161, 102);
                case "red": return light ? Color.FromArgb(165, 44, 68) : Color.FromArgb(255, 126, 137);
                default:
                    if (TryColor(task.Color, out custom)) return custom;
                    return reference ? Color.FromArgb(139, 185, 235) : light ? Indigo : Iris;
            }
        }

        internal static string Local(AppData data, string simplified, string traditional, string english)
        {
            var language = data == null ? "zh-CN" : data.Language ?? "zh-CN";
            if (language.StartsWith("en", StringComparison.OrdinalIgnoreCase)) return english;
            return language == "zh-TW" || language == "zh-HK" || language == "zh-Hant" ? traditional : simplified;
        }

        private static string DateText(DateTime utc, AppData settings)
        {
            string pattern = settings == null || String.IsNullOrWhiteSpace(settings.DateFormat) ? "yyyy.MM.dd" : settings.DateFormat;
            string clock = settings != null && !settings.Use24Hour ? "h:mm tt" : "HH:mm";
            try
            {
                CultureInfo culture = settings == null || String.IsNullOrWhiteSpace(settings.Language) ? CultureInfo.CurrentCulture :
                    CultureInfo.GetCultureInfo(settings.Language);
                return utc.ToLocalTime().ToString(pattern + "  " + clock, culture);
            }
            catch (FormatException) { return utc.ToLocalTime().ToString("yyyy-MM-dd  HH:mm", CultureInfo.InvariantCulture); }
            catch (CultureNotFoundException) { return utc.ToLocalTime().ToString("yyyy-MM-dd  HH:mm", CultureInfo.InvariantCulture); }
        }

        internal static bool ThemeIsLight(string theme)
        {
            theme = (theme ?? "").ToLowerInvariant();
            bool follow = theme == "system" || theme.Contains("系统") || theme.Contains("系統");
            return theme == "light" || theme.Contains("浅") || theme.Contains("淺") || (follow && SystemLight());
        }

        internal static Color Mix(Color first, Color second, double fraction)
        {
            return Color.FromArgb((int)(first.R + (second.R - first.R) * fraction),
                (int)(first.G + (second.G - first.G) * fraction), (int)(first.B + (second.B - first.B) * fraction));
        }

        internal static Color WithOpacity(Color color, int percent)
        {
            return Color.FromArgb((Math.Max(0, Math.Min(100, percent)) * 255 + 50) / 100, color);
        }

        private static bool TryColor(string value, out Color color)
        {
            int rgb;
            if (!String.IsNullOrWhiteSpace(value) && value.Length == 7 && value[0] == '#' &&
                Int32.TryParse(value.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb))
            {
                color = Color.FromArgb(rgb >> 16, (rgb >> 8) & 255, rgb & 255);
                return true;
            }
            color = Color.Empty;
            return false;
        }

        private static bool SystemLight()
        {
            try
            {
                return Object.Equals(Microsoft.Win32.Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0), 1);
            }
            catch (System.Security.SecurityException) { return false; }
        }

        internal static GraphicsPath Rounded(RectangleF bounds, int radius)
        {
            float size = Math.Max(1, Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height) - 1));
            var path = new GraphicsPath();
            path.AddArc(bounds.Left, bounds.Top, size, size, 180, 90);
            path.AddArc(bounds.Right - size - 1, bounds.Top, size, size, 270, 90);
            path.AddArc(bounds.Right - size - 1, bounds.Bottom - size - 1, size, size, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - size - 1, size, size, 90, 90);
            path.CloseFigure();
            return path;
        }

        internal static void Text(Graphics graphics, string value, float size, Color color, RectangleF bounds,
            FontStyle style = FontStyle.Regular, StringAlignment alignment = StringAlignment.Near, string family = null)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0 || String.IsNullOrEmpty(value)) return;
            using (var font = new Font(family ?? Ui.ChineseFace, Math.Max(1, size), style, GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat(StringFormatFlags.NoWrap)
            { Alignment = alignment, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                graphics.DrawString(value, font, brush, bounds, format);
        }

        internal static void DrawButton(Graphics graphics, Rectangle bounds, Color surface, Color accent, string label)
        {
            using (var shape = Rounded(bounds, 6))
            using (var background = new SolidBrush(surface)) graphics.FillPath(background, shape);
            Text(graphics, label, 13, accent, bounds, FontStyle.Bold, StringAlignment.Center, "Segoe UI Symbol");
        }
    }

    internal sealed class DesktopWidgets : IDisposable
    {
        private readonly Dictionary<string, WidgetWindow> windows = new Dictionary<string, WidgetWindow>(StringComparer.Ordinal);
        private readonly Action<string> open, complete, hide, togglePanel;
        private readonly Action<string, WidgetPlacement> persist;
        private readonly Action<string, string, bool> changePanelTask;
        private readonly Action add;
        private readonly DesktopIconObserver iconObserver;
        private readonly Timer animation = new Timer();
        private readonly System.Diagnostics.Stopwatch elapsed = System.Diagnostics.Stopwatch.StartNew();
        private readonly List<WidgetWindow> moving = new List<WidgetWindow>();
        private int nextDial;
        private AppData data;
        private DesktopNative.ShellLayer host;
        private IntPtr requestedShell;
        private bool hidden, editing;
        private DateTime nextHostCheck;
        private DateTime? nextOccurrence;
        private DateTime lastTick;
        private string screenSignature;

        internal DesktopWidgets(Action<string> open, Action<string> complete, Action<string, WidgetPlacement> persist,
            Action add, Action<string> hide, Action<string> togglePanel, Action<string, string, bool> changePanelTask = null)
        {
            this.open = open;
            this.complete = complete;
            this.persist = persist;
            this.add = add;
            this.hide = hide;
            this.togglePanel = togglePanel;
            this.changePanelTask = changePanelTask;
            iconObserver = new DesktopIconObserver(RefreshPointerSurfaces);
            animation.Tick += delegate
            {
                if (moving.Count == 0) { animation.Stop(); return; }
                // Avoid a burst of desktop-sized uploads in a dense layout.
                int allowed = Math.Min(moving.Count, 3);
                long pixels = 0;
                double time = elapsed.Elapsed.TotalSeconds;
                for (int i = 0; i < allowed && pixels < 380000; i++)
                {
                    if (nextDial >= moving.Count) nextDial = 0;
                    var item = moving[nextDial++];
                    pixels += (long)item.Width * item.Height;
                    item.AnimateDial(time);
                }
            };
        }

        internal bool LayerAvailable { get { return host.Parent != IntPtr.Zero; } }
        internal bool DirectInputAvailable { get { return LayerAvailable && iconObserver.Bounds != null; } }

        internal void Sync(AppData snapshot, bool hidden, bool editing, DateTime now)
        {
            data = snapshot;
            this.hidden = hidden;
            this.editing = editing;
            Tick(now, true);
        }

        internal void Tick(DateTime now) { Tick(now, false); }

        private void Tick(DateTime now, bool force)
        {
            if (data == null) return;
            // The tray clock drives this too, including when there are no open
            // windows. Re-evaluate the schedule after sleep or a clock change.
            if (now < lastTick || (nextOccurrence.HasValue && now >= nextOccurrence.Value)) force = true;
            lastTick = now;
            moving.Clear();
            if (hidden)
            {
                animation.Stop();
                iconObserver.Observe(IntPtr.Zero);
                foreach (var window in windows.Values) window.Hide();
                return;
            }
            bool inspectDesktop = force || now >= nextHostCheck || now < nextHostCheck.AddSeconds(-3);
            if (inspectDesktop)
            {
                nextHostCheck = now.AddSeconds(2);
                var current = DesktopNative.FindLayer();
                if (current.Parent == IntPtr.Zero && (data.Panels.Count != 0 || data.Tasks.Any(task => task.Desktop && !task.CompletedUtc.HasValue && !task.DeletedUtc.HasValue)))
                {
                    IntPtr shell = DesktopNative.ProgramManager();
                    if (shell != IntPtr.Zero && shell != requestedShell)
                    {
                        requestedShell = shell;
                        DesktopNative.RequestDesktopLayer(shell);
                        current = DesktopNative.FindLayer();
                    }
                    else if (shell == IntPtr.Zero) requestedShell = IntPtr.Zero;
                }
                string signature = String.Join("|", Screen.AllScreens.Select(screen => screen.DeviceName + ":" + screen.WorkingArea));
                if (!current.Equals(host) || signature != screenSignature)
                {
                    host = current;
                    screenSignature = signature;
                    force = true;
                }
                if (windows.Values.Any(window => !window.Usable || !window.Visible || !DesktopNative.IsBelowIcons(window.Handle, host))) force = true;
            }
            if (host.Parent == IntPtr.Zero)
            {
                animation.Stop();
                iconObserver.Observe(IntPtr.Zero);
                foreach (var window in windows.Values) window.Hide();
                return;
            }
            if (force) SynchronizeWindows(now);
            if (inspectDesktop)
            {
                iconObserver.Observe(windows.Count == 0 ? IntPtr.Zero : DesktopNative.IconList(host.IconOwner));
                iconObserver.Refresh();
            }
            RefreshPointerSurfaces();
            Rectangle covered = DesktopNative.ForegroundBounds(host);
            bool animate = data.DialMotion > 0 && !editing && !data.ReduceMotion && Motion.Enabled;
            foreach (var window in windows.Values.ToArray())
            {
                if (!window.Usable) continue;
                if (window.Panel != null) window.SetTasks(PanelTasks(window.Panel, now));
                bool obscured = covered.Contains(window.DropBounds);
                window.UpdateTime(now, force, obscured);
                if (animate && !obscured && window.Visible && window.Task!=null &&
                    (WidgetFace.IsOrbit(window.Task) || data.DialText.HasGold) &&
                    (long)window.Width * window.Height <= 950000) moving.Add(window);
            }
            animation.Interval = data.DialMotion == 2 ? 48 : 88;
            animation.Enabled = moving.Count > 0;
        }

        private void RefreshPointerSurfaces()
        {
            Rectangle[] icons = hidden || !LayerAvailable ? null : iconObserver.Bounds;
            foreach (var window in windows.Values.ToArray())
                window.UpdatePointerSurface(host.IconOwner, icons);
        }

        private void SynchronizeWindows(DateTime now)
        {
            var layout = data.Layouts == null ? null : data.Layouts.FirstOrDefault(entry => entry.Id == data.ActiveLayout);
            var excluded = new HashSet<string>(layout == null || layout.HiddenIds == null ? new List<string>() : layout.HiddenIds);
            var active = new List<TaskItem>();
            nextOccurrence = null;
            foreach (var task in data.Tasks)
            {
                if (!task.Desktop || task.CompletedUtc.HasValue || task.DeletedUtc.HasValue || excluded.Contains(task.Id)) continue;
                if (!task.WaitingForDesktop(now)) active.Add(task);
                else if (!nextOccurrence.HasValue || task.StartUtc < nextOccurrence.Value) nextOccurrence = task.StartUtc;
            }
            var panels = (data.Panels ?? new List<PanelDefinition>()).Where(panel => !excluded.Contains(panel.Id));
            var desired = new HashSet<string>(active.Select(task => task.Id).Concat(panels.Select(panel => panel.Id)), StringComparer.Ordinal);
            foreach (var key in windows.Keys.ToArray())
            {
                if (desired.Contains(key) && windows[key].Usable) continue;
                windows[key].Dispose();
                windows.Remove(key);
            }
            int index = 0;
            foreach (var task in active) Show(task.Id, task, null, layout, index++, now);
            foreach (var panel in panels) Show(panel.Id, null, panel, layout, index++, now);
        }

        private void Show(string id, TaskItem task, PanelDefinition panel, LayoutDefinition layout, int index, DateTime now)
        {
            WidgetWindow window;
            if (!windows.TryGetValue(id, out window))
            {
                window = new WidgetWindow(this, id);
                windows.Add(id, window);
            }
            window.Apply(task, panel, data, now, editing);
            window.SetDesktopHost(host, Placement(id, layout, index, panel != null, task == null ? 2 : task.Priority));
        }

        private Rectangle Placement(string id, LayoutDefinition layout, int index, bool panel, int priority)
        {
            WidgetPlacement saved = null;
            if (layout != null && layout.Placements != null) layout.Placements.TryGetValue(id, out saved);
            if (saved == null && data.Placements != null) data.Placements.TryGetValue(id, out saved);
            Screen primary = Screen.PrimaryScreen ?? Screen.AllScreens.First();
            if (saved == null) return DefaultBounds(primary.WorkingArea, index, panel, priority);
            Screen screen = Screen.AllScreens.FirstOrDefault(item => item.DeviceName == saved.Monitor) ?? primary;
            var rect = new Rectangle(saved.X, saved.Y, Math.Max(172, saved.Width), Math.Max(panel ? 105 : 208, saved.Height));
            if (!String.IsNullOrEmpty(saved.Monitor) && screen.DeviceName != saved.Monitor)
            {
                var fallback = DefaultBounds(primary.WorkingArea, index, panel, priority);
                rect.Location = fallback.Location;
            }
            return Clamp(rect, screen.WorkingArea);
        }

        private List<TaskItem> PanelTasks(PanelDefinition panel, DateTime now)
        {
            bool automatic = !String.IsNullOrWhiteSpace(panel.Category) || !String.IsNullOrWhiteSpace(panel.Tag) || panel.MaxHours > 0 || panel.Priority >= 0;
            return data.Tasks.Where(task => !task.CompletedUtc.HasValue && !task.DeletedUtc.HasValue &&
                ((panel.TaskIds != null && panel.TaskIds.Contains(task.Id)) || (automatic && !task.WaitingForDesktop(now) &&
                (String.IsNullOrWhiteSpace(panel.Category) || String.Equals(task.Category, panel.Category, StringComparison.CurrentCultureIgnoreCase)) &&
                (String.IsNullOrWhiteSpace(panel.Tag) || TagsContain(task.Tags, panel.Tag)) &&
                (panel.MaxHours <= 0 || (task.DueUtc - now).TotalHours <= panel.MaxHours) && (panel.Priority < 0 || task.Priority == panel.Priority))))
                .OrderBy(task => task.CountdownTarget(now)).ToList();
        }

        private static bool TagsContain(string tags, string expected)
        {
            return !String.IsNullOrWhiteSpace(tags) && tags.Split(new[] { ',', '，', ';', '；', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Any(tag => String.Equals(tag.Trim(), expected.Trim(), StringComparison.CurrentCultureIgnoreCase));
        }

        private const int Gap = 12;
        private static readonly Size TaskSize = new Size(300, 326);
        private static readonly Size PanelSize = new Size(310, 330);

        internal static Rectangle DefaultBounds(Rectangle area, int index, bool panel, int priority = 2)
        {
            return Tile(area, index, panel ? PanelSize : TaskSize, PanelSize);
        }

        // Fill a column downwards before moving left. The same cell is used for
        // every task regardless of title, priority, remaining time or description.
        private static Rectangle Tile(Rectangle area, int index, Size item, Size cell)
        {
            int rows = Math.Max(1, (area.Height - Gap) / (cell.Height + Gap));
            int columns = Math.Max(1, (area.Width - Gap) / (cell.Width + Gap));
            int col = index / rows % columns;
            int row = index % rows;
            int offset = index / (rows * columns) * 18;
            return Clamp(new Rectangle(area.Right - Gap - item.Width - col * (cell.Width + Gap) - offset,
                area.Top + Gap + row * (cell.Height + Gap) + offset, item.Width, item.Height), area);
        }

        internal static Rectangle[] ArrangeBounds(Rectangle area, Size[] desired)
        {
            if (desired.Length == 0) return new Rectangle[0];
            var cell = new Size(desired.Max(s => s.Width), desired.Max(s => s.Height));
            int slots = Math.Max(1, (area.Height - Gap) / (cell.Height + Gap)) *
                        Math.Max(1, (area.Width - Gap) / (cell.Width + Gap));
            if (slots < desired.Length)
            {
                // Keep manual sizes whenever they fit. Only tighten the grid
                // when the complete layout would run off this monitor.
                var best = cell;
                double scale = 0;
                for (int rows = 1; rows <= desired.Length; rows++)
                {
                    int columns = (desired.Length + rows - 1) / rows;
                    int w = Math.Min(cell.Width, (area.Width - Gap) / columns - Gap);
                    int h = Math.Min(cell.Height, (area.Height - Gap) / rows - Gap);
                    double fit = Math.Min(w / (double)cell.Width, h / (double)cell.Height);
                    if (fit < scale) continue;
                    scale = fit;
                    best = new Size(Math.Max(172, w), Math.Max(Math.Min(208, cell.Height), h));
                }
                cell = best;
            }
            return desired.Select((s, i) => Tile(area, i,
                new Size(Math.Min(s.Width, cell.Width), Math.Min(s.Height, cell.Height)), cell)).ToArray();
        }

        private static Rectangle Clamp(Rectangle bounds, Rectangle area)
        {
            bounds.Width = Math.Max(1, Math.Min(bounds.Width, area.Width));
            bounds.Height = Math.Max(1, Math.Min(bounds.Height, area.Height));
            bounds.X = Math.Max(area.Left, Math.Min(area.Right - bounds.Width, bounds.X));
            bounds.Y = Math.Max(area.Top, Math.Min(area.Bottom - bounds.Height, bounds.Y));
            return bounds;
        }

        internal void Arrange()
        {
            var groups = windows.Values.Where(window => window.Usable && window.Visible)
                .GroupBy(window => Screen.FromRectangle(window.ScreenBounds).DeviceName).Select(group => group.ToArray()).ToArray();
            foreach (var members in groups)
            {
                var area = Screen.FromRectangle(members[0].ScreenBounds).WorkingArea;
                var tiles = ArrangeBounds(area, members.Select(w => w.ScreenBounds.Size).ToArray());
                for (int i = 0; i < members.Length; i++)
                {
                    members[i].SetDesktopHost(host, tiles[i]);
                    StorePlacement(members[i], tiles[i]);
                }
            }
        }

        private void FinishDrag(WidgetWindow window, bool resizing, Point cursor)
        {
            if (!resizing && window.Task != null && changePanelTask != null)
            {
                var receiver = windows.Values.LastOrDefault(candidate => candidate.Panel != null && candidate.Visible && candidate.DropBounds.Contains(cursor));
                if (receiver != null)
                {
                    window.SetDesktopHost(host, window.StartBounds);
                    changePanelTask(receiver.Id, window.Id, true);
                    return;
                }
            }
            var bounds = window.ScreenBounds;
            var screen = Screen.FromRectangle(bounds);
            if (!resizing) bounds = Snap(window, bounds, screen.WorkingArea);
            bounds = Clamp(bounds, screen.WorkingArea);
            window.SetDesktopHost(host, bounds);
            StorePlacement(window, bounds);
        }

        private void FinishMemberDrag(WidgetWindow source, string taskId, Point cursor)
        {
            if (changePanelTask == null || source.DropBounds.Contains(cursor)) return;
            var receiver = windows.Values.LastOrDefault(candidate => candidate.Panel != null && candidate.Visible && candidate.DropBounds.Contains(cursor));
            if (receiver == null) changePanelTask(source.Id, taskId, false);
            else changePanelTask(receiver.Id, taskId, true);
        }

        private Rectangle Snap(WidgetWindow window, Rectangle bounds, Rectangle area)
        {
            var x = new List<int> { area.Left, area.Right };
            var y = new List<int> { area.Top, area.Bottom };
            foreach (var other in windows.Values)
            {
                if (other == window || !other.Visible) continue;
                var target = other.ScreenBounds;
                if (target.Bottom > bounds.Top - 12 && target.Top < bounds.Bottom + 12) { x.Add(target.Left); x.Add(target.Right); }
                if (target.Right > bounds.Left - 12 && target.Left < bounds.Right + 12) { y.Add(target.Top); y.Add(target.Bottom); }
            }
            bounds.Offset(SnapOffset(bounds.Left, bounds.Right, x), SnapOffset(bounds.Top, bounds.Bottom, y));
            return bounds;
        }

        private static int SnapOffset(int start, int end, IEnumerable<int> points)
        {
            int best = 0, distance = 10;
            foreach (int point in points)
            {
                int first = point - start;
                int last = point - end;
                int candidate = Math.Abs(first) < Math.Abs(last) ? first : last;
                if (Math.Abs(candidate) >= distance) continue;
                best = candidate;
                distance = Math.Abs(candidate);
            }
            return best;
        }

        private void StorePlacement(WidgetWindow window, Rectangle bounds)
        {
            if (persist == null) return;
            persist(window.Id, new WidgetPlacement { X = bounds.X, Y = bounds.Y, Width = bounds.Width, Height = bounds.Height,
                Monitor = Screen.FromRectangle(bounds).DeviceName });
        }

        public void Dispose()
        {
            animation.Dispose();
            moving.Clear();
            iconObserver.Dispose();
            foreach (var window in windows.Values) window.Dispose();
            windows.Clear();
        }

        private sealed class WidgetWindow : Form
        {
            private readonly DesktopWidgets owner;
            private readonly LayeredWidgetSurface layered = new LayeredWidgetSurface();
            private readonly Motion sweep, actions;
            private bool hovering;
            private int pressed;
            private double waveTime;
            private Bitmap lettering;
            private GoldSparkles sparkles;
            private DialReading cachedReading;
            private Color cachedInk, cachedSurface, cachedAccent;
            internal readonly string Id;
            internal TaskItem Task { get; private set; }
            internal PanelDefinition Panel { get; private set; }
            internal Rectangle ScreenBounds { get; private set; }
            internal Rectangle StartBounds { get; private set; }
            internal Rectangle DropBounds { get { return DisplayBounds(ScreenBounds); } }
            private readonly List<KeyValuePair<Rectangle, TaskItem>> rows = new List<KeyValuePair<Rectangle, TaskItem>>();
            private List<TaskItem> tasks = new List<TaskItem>();
            private AppData data;
            private DateTime now;
            private DateTime nextCoveredFrame;
            private IntPtr attached;
            private bool editing, dragging, resizing;
            private bool attachmentAttempted;
            private int shapeRadius;
            private bool perPixel, mustLayer, placing;
            private int opacity = 100;
            private Point pointer;
            private DesktopPointerSurface input;
            private Control dragSurface;
            private Timer dragTimer;
            private string draggedTaskId;
            private string frame, lastPhase;
            private int scroll;

            internal WidgetWindow(DesktopWidgets owner, string id)
            {
                this.owner = owner;
                sweep = new Motion(this, 1, RenderFrame);
                actions = new Motion(this, 0, RenderFrame);
                MouseEnter += delegate { HoverActions(true); };
                MouseLeave += delegate { HoverActions(false); };
                Id = id;
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                DoubleBuffered = true;
                BackColor = Color.FromArgb(22, 29, 43);
                AutoScaleMode = AutoScaleMode.None;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            }

            protected override bool ShowWithoutActivation { get { return true; } }
            internal bool Usable { get { return !IsDisposed && IsHandleCreated && DesktopNative.IsWindow(Handle); } }

            protected override CreateParams CreateParams
            {
                get
                {
                    var parameters = base.CreateParams;
                    parameters.ExStyle |= 0x08000080;
                    return parameters;
                }
            }

            protected override void WndProc(ref Message message)
            {
                if (message.Msg == 0x0021) { message.Result = new IntPtr(3); return; }
                base.WndProc(ref message);
            }

            internal void Apply(TaskItem task, PanelDefinition panel, AppData snapshot, DateTime time, bool edit)
            {
                ClearLettering();
                Task = task;
                Panel = panel;
                if (edit || snapshot.DialMotion == 0 || snapshot.ReduceMotion || !Motion.Enabled) waveTime = 0;
                data = snapshot;
                now = time;
                editing = edit;
                Text = task != null ? task.Title : panel.Name;
                if (!edit && dragging)
                {
                    StopDrag();
                    SetDesktopHost(owner.host, StartBounds);
                }
            }

            internal void UpdatePointerSurface(IntPtr iconHost, Rectangle[] icons)
            {
                if (IsDisposed) return;
                if (!Usable || !Visible || icons == null)
                {
                    if (input != null && input.NativeAvailable) input.Hide();
                    return;
                }
                if (dragging) return;
                if (input != null && !input.NativeAvailable) { input.Dispose(); input = null; }
                if (input == null)
                {
                    input = new DesktopPointerSurface();
                    input.MouseEnter += delegate { HoverActions(true); };
                    input.MouseLeave += delegate { HoverActions(false); };
                    input.VisibleChanged += delegate { if (!input.Visible) HoverActions(false); };
                    input.MouseDown += delegate(object sender, MouseEventArgs e) { PointerDown(input, e); };
                    input.MouseMove += delegate(object sender, MouseEventArgs e) { PointerMove(input, e); };
                    input.MouseUp += delegate(object sender, MouseEventArgs e) { PointerUp(input, e); };
                    input.MouseDoubleClick += delegate(object sender, MouseEventArgs e) { OpenFromPointer(e); };
                    input.MouseWheel += delegate(object sender, MouseEventArgs e) { ScrollPanel(e.Delta); };
                }
                input.ShowAboveIconView(iconHost, DropBounds, Math.Max(8, shapeRadius), icons,
                    Task != null && !editing, Task != null && !String.IsNullOrWhiteSpace(Task.Notes));
            }

            internal void SetDesktopHost(DesktopNative.ShellLayer desiredHost, Rectangle bounds)
            {
                if (IsDisposed || dragging) return;
                bool showing = !Visible;
                ScreenBounds = bounds;
                var display = DisplayBounds(bounds);
                if (!DesktopNative.Covers(desiredHost.Parent, display)) { Hide(); return; }
                placing = true;
                try
                {
                    if (!IsHandleCreated) Bounds = display;
                    if (!attachmentAttempted || DesktopNative.GetParent(Handle) != desiredHost.Parent || attached != desiredHost.Parent)
                    {
                        Hide();
                        if (!DesktopNative.Attach(Handle, desiredHost.Parent)) return;
                        attached = desiredHost.Parent;
                        attachmentAttempted = true;
                    }
                    if (!Usable) return;
                    opacity = Math.Max(0, Math.Min(100, data.WidgetOpacity));
                    // The orbit and lettering leave the wallpaper itself untouched.
                    mustLayer = Task != null || desiredHost.RequiresLayered || opacity < 100;
                    perPixel = DesktopNative.UseLayeredRendering(Handle, mustLayer) && mustLayer;
                    if ((mustLayer && !perPixel) || !DesktopNative.Place(Handle, desiredHost, display)) { Hide(); return; }
                    if (!Visible) Show();
                    if (!DesktopNative.Place(Handle, desiredHost, display)) { Hide(); return; }
                    bool reference = String.Equals(data.Theme, "reference", StringComparison.OrdinalIgnoreCase);
                    int radius = reference ? 12 : Panel == null ? 16 : 15;
                    if (shapeRadius != radius)
                    {
                        shapeRadius = radius;
                        UpdateRegion();
                    }
                }
                finally { placing = false; }
                // Bound the cost of showing large layouts. Never replay while
                // adjusting placement, synchronizing data or ticking the clock.
                if (showing && Task != null && !editing && data.DialMotion != 0 && !data.ReduceMotion && owner.windows.Count <= 6 &&
                    (long)ClientSize.Width * ClientSize.Height <= 400000)
                    sweep.Animate(0, 1, 360);
                else RenderFrame();
            }

            private Rectangle DisplayBounds(Rectangle bounds)
            {
                if (Panel != null && Panel.Collapsed) bounds.Height = Math.Min(bounds.Height, 54);
                return bounds;
            }

            protected override void OnSizeChanged(EventArgs args)
            {
                base.OnSizeChanged(args);
                UpdateRegion();
                if (!placing) RenderFrame();
            }

            private void UpdateRegion()
            {
                if (ClientRectangle.Width < 1 || ClientRectangle.Height < 1 || shapeRadius <= 0) return;
                var previous = Region;
                using (var shape = WidgetFace.Rounded(ClientRectangle, shapeRadius)) Region = new Region(shape);
                if (previous != null) previous.Dispose();
            }

            internal void SetTasks(List<TaskItem> items)
            {
                tasks = items;
                scroll = Math.Max(0, Math.Min(scroll, tasks.Count - 1));
            }

            internal void UpdateTime(DateTime time, bool force, bool covered)
            {
                now = time;
                if (!Visible) return;
                if (covered && !force && time < nextCoveredFrame && time >= nextCoveredFrame.AddSeconds(-10)) return;
                nextCoveredFrame = covered ? time.AddSeconds(10) : DateTime.MinValue;
                string current;
                if (Task != null)
                {
                    var reading = Dial.Read(Task, now, data);
                    current = WidgetFace.ReadingKey(reading);
                    string phase = reading.UnitKey + "/" + reading.Status;
                    if (!force && !covered && !editing && lastPhase != null && phase != lastPhase &&
                        data.DialMotion != 0 && !data.ReduceMotion && owner.windows.Count <= 6 && (long)Width * Height <= 400000)
                        sweep.Animate(.86f, 1, 280);
                    lastPhase = phase;
                }
                else if (Panel.Collapsed) current = tasks.Count.ToString(CultureInfo.InvariantCulture);
                else current = tasks.Count.ToString(CultureInfo.InvariantCulture) + ":" + String.Join("|", tasks.Skip(scroll).Take(RowCapacity()).Select(task => task.Id + ":" + WidgetFace.ReadingKey(Dial.Read(task, now, data))));
                if (!force && frame == current) return;
                frame = current;
                cachedReading = null;
                RenderFrame();
            }

            protected override void OnPaint(PaintEventArgs args)
            {
                base.OnPaint(args);
                if (!perPixel) DrawContents(args.Graphics, 100);
            }

            private void RenderFrame()
            {
                if (!Usable || !Visible || data == null || ClientSize.Width < 1 || ClientSize.Height < 1) return;
                if (mustLayer)
                {
                    if (!perPixel || !layered.Draw(Handle, ClientSize, graphics => DrawContents(graphics, editing ? Math.Max(1, opacity) : opacity)))
                        Hide();
                    return;
                }
                layered.Dispose();
                Invalidate();
            }

            internal void AnimateDial(double seconds)
            {
                if (!Visible || !Usable || editing || dragging || Task==null) return;
                waveTime = seconds + (Id.GetHashCode() & 127) * .079;
                RenderFrame();
            }

            private void HoverActions(bool value)
            {
                if (IsDisposed || Disposing) return;
                hovering = value;
                if (!value) pressed = 0;
                actions.To(value ? 1 : 0, data != null && data.DialMotion == 0 ? 0 : value ? 145 : 195);
            }

            private void ClearLettering()
            {
                if (lettering != null) { lettering.Dispose(); lettering = null; }
                sparkles = null;
                cachedReading = null;
            }

            private void DrawMovingDial(Graphics graphics, int backgroundOpacity)
            {
                if (lettering == null || lettering.Size != ClientSize)
                {
                    ClearLettering();
                    lettering = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
                }
                if (cachedReading == null)
                {
                    cachedReading = Dial.Read(Task, now, data);
                    bool light = WidgetFace.ThemeIsLight(data.Theme);
                    cachedInk = WidgetFace.DefaultInk(light);
                    cachedSurface = light ? Color.FromArgb(224, 229, 249) : Color.FromArgb(15, 19, 38);
                    cachedAccent = WidgetFace.Accent(Task, cachedReading, data.Theme);
                    sparkles = data.DialText.HasGold && data.DialMotion>0 && !data.ReduceMotion && !editing && Motion.Enabled
                        ? new GoldSparkles() : null;
                    using (var g = Graphics.FromImage(lettering))
                    {
                        g.Clear(Color.Transparent);
                        WidgetFace.Paint(g, ClientRectangle, Task, cachedReading, data.Theme, Height < 242,
                            data, backgroundOpacity, letteringOnly: true, cachedGold: sparkles);
                    }
                }
                var chart = WidgetFace.ChartBounds(ClientRectangle);
                if (WidgetFace.IsOrbit(Task))
                    WidgetFace.PaintOrbit(graphics, chart, cachedAccent, cachedReading,
                        sweep.Value, (5 - Task.Priority) / 5f, waveTime, data.DialMotion != 1 && Width >= 218);
                graphics.DrawImageUnscaled(lettering, 0, 0);
                if (sparkles!=null) sparkles.Paint(graphics,waveTime);
                WidgetFace.PaintActions(graphics, ClientRectangle, actions.Value, false, cachedSurface, cachedInk, cachedAccent);
            }

            private void DrawContents(Graphics graphics, int backgroundOpacity)
            {
                if (Task!=null && !dragging && (long)Width * Height <= 950000 &&
                    (WidgetFace.IsOrbit(Task) || data.DialText.HasGold && sweep.Value==1))
                    DrawMovingDial(graphics, backgroundOpacity);
                else if (Task != null) WidgetFace.Paint(graphics, ClientRectangle, Task, Dial.Read(Task, now, data),
                    data.Theme, Height < 242, data, backgroundOpacity, sweep.Value, false, actions.Value, waveTime);
                else if (Panel != null) DrawPanel(graphics, backgroundOpacity);
                if (editing && (Panel == null || !Panel.Collapsed)) DrawResizeHandle(graphics);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    StopDrag();
                    if (dragTimer != null) dragTimer.Dispose();
                    if (input != null) input.Dispose();
                    ClearLettering();
                    layered.Dispose();
                }
                base.Dispose(disposing);
            }

            protected override void OnVisibleChanged(EventArgs args)
            {
                base.OnVisibleChanged(args);
                if (Visible) return;
                ClearLettering();
                HoverActions(false);
                if (input != null && input.NativeAvailable) input.Hide();
                if (!dragging) return;
                StopDrag();
                ScreenBounds = StartBounds;
            }

            private Rectangle AddBounds { get { return new Rectangle(ClientSize.Width - 68, 13, 25, 25); } }
            private Rectangle FoldBounds { get { return new Rectangle(ClientSize.Width - 37, 13, 25, 25); } }

            private int RowCapacity()
            {
                int columns = Panel.Orientation == "grid" ? (ClientSize.Width >= 270 ? 2 : 1) : Panel.Orientation == "horizontal" ? Math.Max(1, (ClientSize.Width - 16) / 138) : 1;
                return columns * (Panel.Orientation == "horizontal" ? 1 : Math.Max(1, (ClientSize.Height - 62) / 54));
            }

            private void DrawPanel(Graphics graphics, int backgroundOpacity)
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                bool light = WidgetFace.ThemeIsLight(data.Theme);
                bool reference = data.Theme == "reference";
                var edge = light ? Color.FromArgb(200, 214, 222) : Color.FromArgb(61, 83, 106);
                var text = light ? Color.FromArgb(22, 34, 49) : Color.FromArgb(232, 242, 249);
                var muted = light ? Color.FromArgb(71, 86, 103) : Color.FromArgb(156, 177, 200);
                var baseColor = reference ? Color.FromArgb(38, 55, 76) : light ? Color.FromArgb(223, 227, 246) : BackColor;
                var cardColor = light ? Color.FromArgb(226, 234, 241) : Color.FromArgb(31, 43, 60);
                var controlColor = reference ? Color.FromArgb(139, 185, 235) : light ? WidgetFace.Indigo : WidgetFace.Iris;
                using (var shape = WidgetFace.Rounded(ClientRectangle, reference ? 12 : 15))
                using (var background = new SolidBrush(WidgetFace.WithOpacity(baseColor, backgroundOpacity)))
                using (var outline = new Pen(Color.FromArgb(125, edge)))
                {
                    graphics.FillPath(background, shape);
                    graphics.DrawPath(outline, shape);
                }
                WidgetFace.Text(graphics, Panel.Name, 17, text, new RectangleF(14, 10, ClientSize.Width - 90, 28), FontStyle.Bold);
                if (actions.Value > .01f)
                {
                    var back = Color.FromArgb((int)(255 * actions.Value), edge);
                    var ink = Color.FromArgb((int)(255 * actions.Value), controlColor);
                    WidgetFace.DrawButton(graphics, AddBounds, back, ink, "+");
                    WidgetFace.DrawButton(graphics, FoldBounds, back, ink, Panel.Collapsed ? "⌄" : "⌃");
                }
                rows.Clear();
                if (Panel.Collapsed) return;
                if (tasks.Count == 0)
                {
                    WidgetFace.Text(graphics, WidgetFace.Local(data, "没有符合条件的任务", "沒有符合條件的任務", "No matching tasks"), 12, muted, new RectangleF(12, 52, ClientSize.Width - 24, 31),
                        FontStyle.Regular, StringAlignment.Center);
                    return;
                }
                int columns = Panel.Orientation == "grid" ? (ClientSize.Width >= 270 ? 2 : 1) : Panel.Orientation == "horizontal" ? Math.Max(1, (ClientSize.Width - 16) / 138) : 1;
                int width = (ClientSize.Width - 17 - 6 * (columns - 1)) / columns;
                int index = 0;
                foreach (var task in tasks.Skip(scroll).Take(RowCapacity()))
                {
                    var card = new Rectangle(8 + (index % columns) * (width + 6), 49 + (index / columns) * 54, width, 47);
                    rows.Add(new KeyValuePair<Rectangle, TaskItem>(card, task));
                    using (var shape = WidgetFace.Rounded(card, 7))
                    using (var fill = new SolidBrush(WidgetFace.WithOpacity(cardColor, backgroundOpacity))) graphics.FillPath(fill, shape);
                    var dial = Dial.Read(task, now, data);
                    Color accent = WidgetFace.Accent(task, dial, data.Theme);
                    WidgetFace.Text(graphics, task.Title, 15, text, new RectangleF(card.Left + 8, card.Top + 3, card.Width - 16, 21), task.Priority <= 2 ? FontStyle.Bold : FontStyle.Regular);
                    string line = dial.Display;
                    if (dial.UntilStart)
                    {
                        string stamp = WidgetFace.TargetText(dial,data,true);
                        line = card.Width < 225 ? WidgetFace.Local(data,"开始 ","開始 ","Start ") + stamp :
                            WidgetFace.StartLabel(data) + " " + dial.Display + "  ·  " + stamp;
                    }
                    WidgetFace.Text(graphics, line, Math.Max(11, Math.Min(15, (card.Width - 19) / (float)Math.Max(8, line.Length))), accent,
                        new RectangleF(card.Left + 8, card.Top + 23, card.Width - 16, 19));
                    index++;
                }
                if (tasks.Count > RowCapacity() && rows.Count > 0 && rows[rows.Count - 1].Key.Bottom <= ClientSize.Height - 16)
                    WidgetFace.Text(graphics, (scroll + 1) + "–" + (scroll + index) + " / " + tasks.Count, 11, muted,
                    new RectangleF(12, ClientSize.Height - 16, ClientSize.Width - 24, 14), FontStyle.Regular, StringAlignment.Center);
            }

            private void DrawResizeHandle(Graphics graphics)
            {
                using (var pen = new Pen(WidgetFace.ThemeIsLight(data.Theme) ? WidgetFace.Indigo : WidgetFace.Iris))
                {
                    for (int offset = 9; offset <= 19; offset += 4)
                        graphics.DrawLine(pen, Width - offset, Height - 5, Width - 5, Height - offset);
                }
            }

            protected override void OnMouseWheel(MouseEventArgs args)
            {
                base.OnMouseWheel(args);
                ScrollPanel(args.Delta);
            }

            private void ScrollPanel(int delta)
            {
                if (Panel == null || Panel.Collapsed || tasks.Count <= RowCapacity()) return;
                scroll = Math.Max(0, Math.Min(tasks.Count - RowCapacity(), scroll - Math.Sign(delta)));
                RenderFrame();
            }

            protected override void OnMouseDown(MouseEventArgs args)
            {
                base.OnMouseDown(args);
                PointerDown(this, args);
            }

            private void PointerDown(Control surface, MouseEventArgs args)
            {
                if (args.Button == MouseButtons.Right) { ContextAt(surface, args.Location); return; }
                if (args.Button != MouseButtons.Left) return;
                int action = ActionAt(args.Location);
                if (action != 0)
                {
                    pressed = hovering && actions.Value >= .5f ? action : 0;
                    return;
                }
                if (!editing) return;
                var row = Panel == null ? null : HitRow(args.Location);
                if (row != null && (owner.changePanelTask == null || Panel.TaskIds == null || !Panel.TaskIds.Contains(row.Id))) return;
                draggedTaskId = row == null ? null : row.Id;
                StartBounds = ScreenBounds;
                pointer = surface.PointToScreen(args.Location);
                resizing = InResizeCorner(args.Location);
                dragging = true;
                dragSurface = surface;
                surface.Capture = true;
                if (dragTimer == null)
                {
                    dragTimer = new Timer { Interval = 16 };
                    dragTimer.Tick += delegate
                    {
                        // Explorer's non-activating child may lose capture outside its bounds.
                        // Follow only an already-started gesture until that button is released.
                        if (!dragging) return;
                        Point cursor = Cursor.Position;
                        if ((MouseButtons & MouseButtons.Left) == 0) EndDrag(cursor);
                        else MoveDrag(cursor);
                    };
                }
                dragTimer.Start();
            }

            protected override void OnMouseMove(MouseEventArgs args)
            {
                base.OnMouseMove(args);
                PointerMove(this, args);
            }

            private bool InResizeCorner(Point local)
            {
                return local.X >= Width - 22 && local.Y >= Height - 22 && (Panel == null || !Panel.Collapsed);
            }

            private void PointerMove(Control surface, MouseEventArgs args)
            {
                if (dragging) MoveDrag(surface.PointToScreen(args.Location));
                else if (hovering && ActionAt(args.Location) == 1)
                {
                    surface.Cursor = Cursors.Hand;
                    // A direct approach to the checkmark can arrive before the
                    // first animation frame. Make the target visible on that move.
                    if (actions.Value < .5f) actions.Animate(.5f, 1, 85);
                }
                else surface.Cursor = editing && InResizeCorner(args.Location) ? Cursors.SizeNWSE : Cursors.Default;
            }

            private void MoveDrag(Point cursor)
            {
                int dx = cursor.X - pointer.X, dy = cursor.Y - pointer.Y;
                if (draggedTaskId != null)
                {
                    if (Math.Abs(dx) + Math.Abs(dy) > 8 && dragSurface != null) dragSurface.Cursor = Cursors.Hand;
                    return;
                }
                var position = StartBounds;
                if (resizing)
                {
                    position.Width = Math.Max(172, position.Width + dx);
                    position.Height = Math.Max(Panel == null ? 208 : 105, position.Height + dy);
                }
                else position.Offset(dx, dy);
                if (position != ScreenBounds && DesktopNative.Place(Handle, owner.host, DisplayBounds(position)))
                    ScreenBounds = position;
            }

            protected override void OnMouseUp(MouseEventArgs args)
            {
                base.OnMouseUp(args);
                PointerUp(this, args);
            }

            private int ActionAt(Point pt)
            {
                if (Task != null)
                {
                    var r = WidgetFace.DoneBounds(ClientRectangle);
                    int x = pt.X - r.X - 14, y = pt.Y - r.Y - 14;
                    return x*x + y*y <= 14*14 ? 1 : 0;
                }
                return AddBounds.Contains(pt) ? 2 : FoldBounds.Contains(pt) ? 3 : 0;
            }

            private void PointerUp(Control surface, MouseEventArgs args)
            {
                if (args.Button != MouseButtons.Left) return;
                if (dragging) { EndDrag(surface.PointToScreen(args.Location)); return; }
                int action = pressed;
                pressed = 0;
                if (!hovering || action == 0 || ActionAt(args.Location) != action) return;
                if (action == 1 && owner.complete != null) owner.complete(Id);
                if (action == 2 && owner.add != null) owner.add();
                if (action == 3 && owner.togglePanel != null) owner.togglePanel(Id);
            }

            private void StopDrag()
            {
                dragging = false;
                if (dragTimer != null) dragTimer.Stop();
                if (dragSurface != null && !dragSurface.IsDisposed)
                {
                    dragSurface.Capture = false;
                    dragSurface.Cursor = Cursors.Default;
                }
                dragSurface = null;
                draggedTaskId = null;
            }

            private void EndDrag(Point cursor)
            {
                string taskId = draggedTaskId;
                MoveDrag(cursor);
                StopDrag();
                if (taskId != null) owner.FinishMemberDrag(this, taskId, cursor);
                else if (StartBounds != ScreenBounds) owner.FinishDrag(this, resizing, cursor);
                owner.RefreshPointerSurfaces();
            }

            protected override void OnMouseDoubleClick(MouseEventArgs args)
            {
                base.OnMouseDoubleClick(args);
                OpenFromPointer(args);
            }

            private void OpenFromPointer(MouseEventArgs args)
            {
                if (args.Button != MouseButtons.Left || owner.open == null || ActionAt(args.Location) != 0) return;
                var task = Task ?? HitRow(args.Location);
                if (task != null) owner.open(task.Id);
            }

            private TaskItem HitRow(Point location)
            {
                return rows.FirstOrDefault(entry => entry.Key.Contains(location)).Value;
            }

            private void ContextAt(Control surface, Point location)
            {
                var menu = BuildWidgetMenu(location);
                if (menu.Items.Count == 0) { menu.Dispose(); return; }
                menu.Closed += delegate { menu.Dispose(); };
                menu.Show(surface, location);
            }

            private QuickMenu BuildWidgetMenu(Point location)
            {
                bool english = (data.Language ?? "").StartsWith("en", StringComparison.OrdinalIgnoreCase);
                var menu = new QuickMenu(english ? 232 : 174);
                var task = Task ?? HitRow(location);
                if (task != null)
                {
                    if (owner.open != null) menu.Command(WidgetFace.Local(data, "打开任务详情", "開啟任務詳情", "Open task"), Glyph.Tasks, delegate { owner.open(task.Id); });
                    if (owner.complete != null)
                    {
                        string label = task.Type == "repeat" ? WidgetFace.Local(data, "完成本期", "完成本期", "Complete this occurrence")
                            : WidgetFace.Local(data, "标记完成", "標記完成", "Mark complete");
                        menu.Command(label, Glyph.Check, delegate { owner.complete(task.Id); });
                    }
                    if (Task != null && owner.hide != null) menu.Command(WidgetFace.Local(data, "隐藏此组件", "隱藏此元件", "Hide widget"), Glyph.EyeOff, delegate { owner.hide(task.Id); });
                    if (Panel != null && Panel.TaskIds != null && Panel.TaskIds.Contains(task.Id) && owner.changePanelTask != null)
                        menu.Command(WidgetFace.Local(data, "移出此面板", "移出此面板", "Remove from panel"), Glyph.Back, delegate { owner.changePanelTask(Id, task.Id, false); });
                }
                else if (Panel != null)
                {
                    if (owner.add != null) menu.Command(WidgetFace.Local(data, "新建任务", "新增任務", "New task"), Glyph.Add, delegate { owner.add(); });
                    if (owner.togglePanel != null) menu.Command(Panel.Collapsed ? WidgetFace.Local(data, "展开面板", "展開面板", "Expand panel") :
                        WidgetFace.Local(data, "折叠面板", "摺疊面板", "Collapse panel"), Glyph.Down, delegate { owner.togglePanel(Id); });
                }
                return menu;
            }
        }
    }

    internal sealed class LayeredWidgetSurface : IDisposable
    {
        private IntPtr dc, image, previous;
        private Bitmap bitmap;

        internal bool Draw(IntPtr window, Size size, Action<Graphics> paint, Point? screenPosition = null)
        {
            if (bitmap == null || bitmap.Size != size)
            {
                Dispose();
                if (!Create(size)) return false;
            }
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.Clear(Color.Transparent);
                graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                paint(graphics);
            }
            var dimensions = new PointPair { X = size.Width, Y = size.Height };
            var origin = new PointPair();
            var blend = new Blend { Opacity = 255, AlphaFormat = 1 };
            // Only top-level surfaces supply a screen position. The embedded
            // widgets keep their existing position relative to Explorer.
            if (screenPosition.HasValue)
            {
                var target = new PointPair { X = screenPosition.Value.X, Y = screenPosition.Value.Y };
                return UpdateLayeredWindow(window, IntPtr.Zero, ref target, ref dimensions, dc, ref origin, 0, ref blend, 2);
            }
            return UpdateLayeredWindow(window, IntPtr.Zero, IntPtr.Zero, ref dimensions, dc, ref origin, 0, ref blend, 2);
        }

        private bool Create(Size size)
        {
            dc = CreateCompatibleDC(IntPtr.Zero);
            if (dc == IntPtr.Zero) return false;
            var info = new BitmapInfo { Size = 40, Width = size.Width, Height = -size.Height, Planes = 1, BitCount = 32 };
            IntPtr scan;
            image = CreateDIBSection(dc, ref info, 0, out scan, IntPtr.Zero, 0);
            if (image == IntPtr.Zero) return false;
            previous = SelectObject(dc, image);
            if (previous == IntPtr.Zero || previous == new IntPtr(-1)) { previous = IntPtr.Zero; return false; }
            bitmap = new Bitmap(size.Width, size.Height, size.Width * 4, PixelFormat.Format32bppPArgb, scan);
            return true;
        }

        public void Dispose()
        {
            if (bitmap != null) { bitmap.Dispose(); bitmap = null; }
            if (previous != IntPtr.Zero) { SelectObject(dc, previous); previous = IntPtr.Zero; }
            if (image != IntPtr.Zero) { DeleteObject(image); image = IntPtr.Zero; }
            if (dc != IntPtr.Zero) { DeleteDC(dc); dc = IntPtr.Zero; }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PointPair { internal int X, Y; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct Blend { internal byte Operation, Flags, Opacity, AlphaFormat; }
        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapInfo
        {
            internal uint Size;
            internal int Width, Height;
            internal ushort Planes, BitCount;
            internal uint Compression, ImageSize;
            internal int XPelsPerMeter, YPelsPerMeter;
            internal uint ColorsUsed, ColorsImportant, FirstColor;
        }

        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr source);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo bitmapInfo, uint flags,
            out IntPtr bits, IntPtr section, uint offset);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr element);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr element);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
        [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr destinationDc, IntPtr destination,
            ref PointPair size, IntPtr sourceDc, ref PointPair source, uint colorKey, ref Blend blend, uint flags);
        [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr destinationDc, ref PointPair destination,
            ref PointPair size, IntPtr sourceDc, ref PointPair source, uint colorKey, ref Blend blend, uint flags);
    }

    internal static class DesktopNative
    {
        private const int Style = -16;
        private const int ExtendedStyle = -20;
        private const int LayeredStyle = 0x00080000;
        private const int NoRedirectionBitmap = 0x00200000;
        private const int ChildStyle = 0x40000000;
        private const int PopupStyle = unchecked((int)0x80000000);
        private const uint NoActivate = 0x0010;
        private const uint NoZOrder = 0x0004;
        private const uint FrameChanged = 0x0020;
        private const uint PreviousWindow = 3;

        internal struct ShellLayer : IEquatable<ShellLayer>
        {
            internal readonly IntPtr Parent, InsertBelow, IconOwner;
            internal bool RequiresLayered { get { return InsertBelow != IntPtr.Zero; } }

            internal ShellLayer(IntPtr parent, IntPtr insertBelow, IntPtr iconOwner)
            {
                Parent = parent;
                InsertBelow = insertBelow;
                IconOwner = iconOwner;
            }

            public bool Equals(ShellLayer other) { return Parent == other.Parent && InsertBelow == other.InsertBelow && IconOwner == other.IconOwner; }
        }

        internal static IntPtr ProgramManager()
        {
            IntPtr shell = GetShellWindow();
            if (shell == IntPtr.Zero) return IntPtr.Zero;
            if (WindowClass(shell) == "Progman") return shell;
            IntPtr programManager = FindWindow("Progman", null);
            return programManager != IntPtr.Zero && ProcessOf(programManager) == ProcessOf(shell) ? programManager : IntPtr.Zero;
        }

        internal static void RequestDesktopLayer(IntPtr programManager)
        {
            // Older Explorer versions initialize the wallpaper host on demand.
            UIntPtr result;
            SendMessageTimeout(programManager, 0x052C, new UIntPtr(0xD), new IntPtr(1), 0x0003, 150, out result);
        }

        internal static ShellLayer FindLayer()
        {
            IntPtr programManager = ProgramManager();
            if (programManager == IntPtr.Zero) return default(ShellLayer);
            if ((GetWindowLong(programManager, ExtendedStyle) & NoRedirectionBitmap) != 0)
            {
                IntPtr icons = FindWindowEx(programManager, IntPtr.Zero, "SHELLDLL_DefView", null);
                IntPtr wallpaper = icons == IntPtr.Zero ? IntPtr.Zero : FindWindowEx(programManager, icons, "WorkerW", null);
                return wallpaper == IntPtr.Zero ? default(ShellLayer) : new ShellLayer(programManager, icons, programManager);
            }

            uint shellProcess = ProcessOf(programManager);
            var found = default(ShellLayer);
            EnumWindows(delegate(IntPtr candidate, IntPtr parameter)
            {
                string name = WindowClass(candidate);
                if ((name != "WorkerW" && name != "Progman") || ProcessOf(candidate) != shellProcess ||
                    FindWindowEx(candidate, IntPtr.Zero, "SHELLDLL_DefView", null) == IntPtr.Zero) return true;
                var worker = FindWindowEx(IntPtr.Zero, candidate, "WorkerW", null);
                while (worker != IntPtr.Zero)
                {
                    if (ProcessOf(worker) == shellProcess && IsWindowVisible(worker) &&
                        FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", null) == IntPtr.Zero)
                    {
                        found = new ShellLayer(worker, IntPtr.Zero, candidate);
                        return false;
                    }
                    worker = FindWindowEx(IntPtr.Zero, worker, "WorkerW", null);
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        private static uint ProcessOf(IntPtr window)
        {
            uint pid;
            GetWindowThreadProcessId(window, out pid);
            return pid;
        }

        private static string WindowClass(IntPtr window)
        {
            var name = new StringBuilder(32);
            GetClassName(window, name, name.Capacity);
            return name.ToString();
        }

        internal static bool IsBelowIcons(IntPtr window, ShellLayer layer)
        {
            if (layer.Parent == IntPtr.Zero || GetParent(window) != layer.Parent) return false;
            IntPtr item = layer.RequiresLayered ? window : layer.Parent;
            IntPtr icons = layer.RequiresLayered ? layer.InsertBelow : layer.IconOwner;
            for (IntPtr previous = GetWindow(item, PreviousWindow); previous != IntPtr.Zero; previous = GetWindow(previous, PreviousWindow))
                if (previous == icons) return true;
            return false;
        }

        internal static bool Covers(IntPtr parent, Rectangle bounds)
        {
            if (parent == IntPtr.Zero) return false;
            NativeRect client;
            var top = new NativePoint { X = bounds.Left, Y = bounds.Top };
            var end = new NativePoint { X = bounds.Right, Y = bounds.Bottom };
            return GetClientRect(parent, out client) && ScreenToClient(parent, ref top) && ScreenToClient(parent, ref end) &&
                top.X >= client.Left && top.Y >= client.Top && end.X <= client.Right && end.Y <= client.Bottom;
        }

        internal static Rectangle ForegroundBounds(ShellLayer desktop)
        {
            IntPtr foreground = GetForegroundWindow();
            NativeRect bounds;
            if (foreground == IntPtr.Zero || foreground == desktop.Parent || foreground == desktop.IconOwner ||
                IsIconic(foreground) || !GetWindowRect(foreground, out bounds))
                return Rectangle.Empty;
            return Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
        }

        internal static bool Attach(IntPtr window, IntPtr parent)
        {
            if (parent == IntPtr.Zero || !IsWindow(parent)) return false;
            int style = GetWindowLong(window, Style);
            SetWindowLong(window, Style, (style & ~PopupStyle) | ChildStyle);
            SetParent(window, parent);
            if (GetParent(window) == parent)
            {
                SetWindowPos(window, IntPtr.Zero, 0, 0, 0, 0, NoActivate | FrameChanged | NoZOrder | 0x0003);
                return true;
            }
            SetWindowLong(window, Style, style);
            return false;
        }

        internal static bool UseLayeredRendering(IntPtr window, bool enabled)
        {
            int style = GetWindowLong(window, ExtendedStyle);
            int changed = enabled ? style | LayeredStyle : style & ~LayeredStyle;
            if (style != changed) SetWindowLong(window, ExtendedStyle, changed);
            return ((GetWindowLong(window, ExtendedStyle) & LayeredStyle) != 0) == enabled;
        }

        internal static IntPtr IconList(IntPtr iconOwner)
        {
            if (iconOwner == IntPtr.Zero) return IntPtr.Zero;
            IntPtr view = FindWindowEx(iconOwner, IntPtr.Zero, "SHELLDLL_DefView", null);
            return view == IntPtr.Zero ? IntPtr.Zero : FindWindowEx(view, IntPtr.Zero, "SysListView32", null);
        }

        internal static bool EnablePointerSurface(IntPtr window)
        {
            // Layered areas with alpha zero forward all input. Alpha one keeps the
            // remaining region targetable while the punched-out icon regions pass through.
            return UseLayeredRendering(window, true) && SetLayeredWindowAttributes(window, 0, 1, 2);
        }

        internal static bool PlacePointerSurface(IntPtr window, IntPtr parent, Rectangle bounds)
        {
            var location = new NativePoint { X = bounds.X, Y = bounds.Y };
            return GetParent(window) == parent && ScreenToClient(parent, ref location) &&
                SetWindowPos(window, IntPtr.Zero, location.X, location.Y, bounds.Width, bounds.Height, NoActivate);
        }

        internal static bool PointerSurfaceAboveIcons(IntPtr window, IntPtr parent)
        {
            if (GetParent(window) != parent) return false;
            IntPtr icons = FindWindowEx(parent, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (icons == IntPtr.Zero) return true;
            for (IntPtr previous = GetWindow(icons, PreviousWindow); previous != IntPtr.Zero; previous = GetWindow(previous, PreviousWindow))
                if (previous == window) return true;
            return false;
        }

        internal static bool Place(IntPtr window, ShellLayer layer, Rectangle bounds)
        {
            if (layer.Parent == IntPtr.Zero || GetParent(window) != layer.Parent) return false;
            if (layer.RequiresLayered && GetParent(layer.InsertBelow) != layer.Parent) return false;
            var location = new NativePoint { X = bounds.X, Y = bounds.Y };
            if (!ScreenToClient(layer.Parent, ref location)) return false;
            return SetWindowPos(window, layer.InsertBelow, location.X, location.Y, bounds.Width, bounds.Height, NoActivate) && IsBelowIcons(window, layer);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint { internal int X, Y; }
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { internal int Left, Top, Right, Bottom; }
        private delegate bool WindowEnumerator(IntPtr handle, IntPtr parameter);

        [DllImport("user32.dll")] private static extern bool EnumWindows(WindowEnumerator callback, IntPtr parameter);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string className, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder className, int capacity);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out NativeRect rectangle);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out NativeRect rectangle);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint command);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] internal static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] internal static extern IntPtr GetParent(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr SetParent(IntPtr window, IntPtr parent);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong(IntPtr window, int index, int value);
        [DllImport("user32.dll")] private static extern bool ScreenToClient(IntPtr window, ref NativePoint point);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr window, uint colorKey, byte alpha, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, UIntPtr wParam,
            IntPtr lParam, uint flags, uint timeout, out UIntPtr result);
    }
}
