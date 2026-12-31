using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace nondara
{
    internal sealed partial class MainWindow
    {
        private void EditDesktopPlacement(string id, string title, bool panel)
        {
            AppData data = store.Data;
            LayoutDefinition layout = data.Layouts.FirstOrDefault(item => item.Id == data.ActiveLayout);
            WidgetPlacement saved = null;
            if (layout != null) layout.Placements.TryGetValue(id, out saved);
            if (saved == null) data.Placements.TryGetValue(id, out saved);

            var screens = Screen.AllScreens.OrderByDescending(screen => screen.Primary)
                .ThenBy(screen => screen.Bounds.Left).ThenBy(screen => screen.Bounds.Top).ToArray();
            int screenIndex = saved == null ? 0 : Math.Max(0, Array.FindIndex(screens, screen => screen.DeviceName == saved.Monitor));
            var screenArea = screens[screenIndex].WorkingArea;
            int index = DesktopPlacementIndex(data, layout, id, panel);
            var task = data.Tasks.Find(t => t.Id == id);
            var defaults = DesktopWidgets.DefaultBounds(screenArea, index, panel, task == null ? 2 : task.Priority);
            bool savedDisplay = saved != null && (String.IsNullOrEmpty(saved.Monitor) || saved.Monitor == screens[screenIndex].DeviceName);
            var initialLocation = savedDisplay ? new Point(saved.X, saved.Y) : defaults.Location;

            using (var dialog = new SimpleDialog("组件位置与尺寸", 485, 363))
            {
                Ui.Place(dialog, Ui.Text(title, 10, Ui.Muted, true), 22, 43, 441, 26);
                var display = Ui.Select(screens.Select((screen, i) => "显示器 " + (i + 1) +
                    (screen.Primary ? "（主屏）" : "") + "  ·  " + screen.WorkingArea.Width + " × " + screen.WorkingArea.Height).ToArray(), screenIndex);
                dialog.AddField("显示器", display, 82, 30);
                var left = DesktopMeasure(dialog, "左侧距离", 22, 148);
                var top = DesktopMeasure(dialog, "顶部距离", 254, 148);
                var width = DesktopMeasure(dialog, "宽度", 22, 216);
                var height = DesktopMeasure(dialog, "高度", 254, 216);
                Ui.Place(dialog, Ui.Text("距离以所选显示器可用区域为基准，单位为像素。", 8.5f, Ui.Muted),
                    22, 276, 441, 25);

                Action constrainPosition = delegate
                {
                    Rectangle area = screens[display.SelectedIndex].WorkingArea;
                    SetDesktopMeasure(left, 0, area.Width - (int)width.Value, (int)left.Value);
                    SetDesktopMeasure(top, 0, area.Height - (int)height.Value, (int)top.Value);
                };
                Action<int, int> constrainSize = (desiredWidth, desiredHeight) =>
                {
                    Rectangle area = screens[display.SelectedIndex].WorkingArea;
                    SetDesktopMeasure(width, 172, area.Width, desiredWidth);
                    SetDesktopMeasure(height, panel ? 105 : 208, area.Height, desiredHeight);
                    constrainPosition();
                };
                constrainSize(saved == null ? defaults.Width : saved.Width, saved == null ? defaults.Height : saved.Height);
                left.Value = Math.Min(left.Maximum, Math.Max(0, initialLocation.X - screenArea.Left));
                top.Value = Math.Min(top.Maximum, Math.Max(0, initialLocation.Y - screenArea.Top));
                width.ValueChanged += delegate { constrainPosition(); };
                height.ValueChanged += delegate { constrainPosition(); };
                display.SelectedIndexChanged += delegate { constrainSize((int)width.Value, (int)height.Value); };

                var save = (Button)dialog.AcceptButton;
                save.Text = save.AccessibleName = "保存位置";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                Screen target = screens[display.SelectedIndex];
                Rectangle targetArea = target.WorkingArea;
                var placement = new WidgetPlacement {
                    X = targetArea.Left + (int)left.Value, Y = targetArea.Top + (int)top.Value,
                    Width = (int)width.Value, Height = (int)height.Value, Monitor = target.DeviceName
                };
                if (saved != null && saved.X == placement.X && saved.Y == placement.Y && saved.Width == placement.Width &&
                    saved.Height == placement.Height && saved.Monitor == placement.Monitor) return;
                SavePlacement(id, placement);
            }
        }

        private static int DesktopPlacementIndex(AppData data, LayoutDefinition layout, string id, bool panel)
        {
            var hidden = layout == null ? null : layout.HiddenIds;
            var now = DateTime.UtcNow;
            int taskCount = (panel ? data.Tasks : data.Tasks.TakeWhile(task => task.Id != id))
                .Count(task => task.Desktop && IsOpen(task) && !task.WaitingForDesktop(now) && (hidden == null || !hidden.Contains(task.Id)));
            if (!panel) return taskCount;
            return taskCount + data.Panels.TakeWhile(item => item.Id != id)
                .Count(item => hidden == null || !hidden.Contains(item.Id));
        }

        private static NumericUpDown DesktopMeasure(Control parent, string label, int x, int y)
        {
            Ui.Place(parent, Ui.Text(label, 9, Ui.Muted), x, y, 209, 25);
            var field = new SafeNumber {
                Font = Ui.Font(9), BackColor = Ui.Field, ForeColor = Ui.Ink,
                AccessibleName = label, TextAlign = HorizontalAlignment.Left
            };
            Ui.RoundField(parent, field, x, y + 27, 209, 32);
            return field;
        }

        private static void SetDesktopMeasure(NumericUpDown field, int min, int max, int value)
        {
            max = Math.Max(0, max);
            field.Minimum = Math.Min(min, max);
            field.Maximum = max;
            field.Value = Math.Max(field.Minimum, Math.Min(field.Maximum, value));
        }
    }
}
