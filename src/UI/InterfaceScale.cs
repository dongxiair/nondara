using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace nondara
{
    // The manager and its dialogs share one layout grid. Windows, scrollbars and
    // saved desktop widget positions always use physical pixels.
    internal static partial class Ui
    {
        internal static int Zoom = 100;
        internal static float Scale { get { return Zoom / 100f; } }
        internal static int Px(int units) { return (int)Math.Round(units * Scale); }
        internal static int Units(int pixels) { return (int)Math.Round(pixels / Scale); }
        internal static int ScrollWidth { get { return (int)Math.Ceiling(SystemInformation.VerticalScrollBarWidth / Scale); } }

        internal static Size DeviceSize(int width, int height)
        {
            return new Size(Px(width), Px(height));
        }

        internal static Rectangle DeviceRect(Rectangle bounds)
        {
            return new Rectangle(Px(bounds.X), Px(bounds.Y), Px(bounds.Width), Px(bounds.Height));
        }

        internal static Padding Spacing(int left, int top, int right, int bottom)
        {
            return new Padding(Px(left), Px(top), Px(right), Px(bottom));
        }

        internal static Size BeginDraw(Graphics graphics, Size client)
        {
            graphics.ScaleTransform(Scale, Scale);
            return new Size(Units(client.Width), Units(client.Height));
        }
    }

    internal sealed partial class MainWindow
    {
        private readonly int systemZoom;

        // The compact view needs room for the navigation footer and five task rows.
        internal static int MaximumZoom(Size client)
        {
            double fit = Math.Min(client.Width / 950d, client.Height / 615d);
            return Math.Max(100, Math.Min(400, (int)Math.Floor(20 * fit) * 5));
        }

        internal static int PreferredZoom(Size client, int dpiPercent, int preference)
        {
            double fit = Math.Min(client.Width / 1210d, client.Height / 720d);
            int automatic = (int)Math.Round(fit * 20) * 5;
            if (Math.Abs(automatic - dpiPercent) <= 10) automatic = dpiPercent;
            int desired = preference > 0 ? preference : automatic;
            return Math.Min(MaximumZoom(client), Math.Max(100, desired));
        }

        private int CurrentZoom()
        {
            return PreferredZoom(ClientSize, systemZoom, store.Data.InterfaceZoom);
        }

        private int? pendingZoom;

        private void ApplyZoom()
        {
            if (!pendingZoom.HasValue) return;
            int value = pendingZoom.Value;
            if (!RunAction(delegate { store.Change(data => data.InterfaceZoom = value); })) return;
            pendingZoom = null;
            Render();
            SetFlash((value == 0 ? "自动缩放  " : "界面缩放  ") + Ui.Zoom + "%", zoom: true);
        }

        private void AddZoomSetting(Panel group, int width)
        {
            int limit = MaximumZoom(ClientSize);
            int automatic = PreferredZoom(ClientSize, systemZoom, 0);
            int preference = pendingZoom ?? store.Data.InterfaceZoom;
            var slider = new PercentSlider("界面缩放", 100, Math.Max(200, Math.Max(limit, preference)),
                preference == 0 ? automatic : preference);
            var percent = Ui.Text("", 10, Ui.Accent, true);
            percent.Name = "ZoomValue";
            var apply = Ui.Button("应用", ApplyZoom, true);
            var auto = Ui.Button("自动", null);
            Action refresh = delegate
            {
                int chosen = pendingZoom ?? store.Data.InterfaceZoom;
                percent.Text = slider.Value + "%";
                apply.Enabled = chosen != store.Data.InterfaceZoom;
                auto.Enabled = chosen != 0;
                auto.Text = chosen == 0 ? "自动 ✓" : "自动";
            };
            slider.Changed += value => { pendingZoom = value; refresh(); };
            auto.Click += delegate { slider.Value = automatic; pendingZoom = 0; refresh(); };
            refresh();
            Ui.Place(group, Ui.Text("界面缩放", 9, Ui.Ink), 20, 98, 142, 34);
            Ui.Place(group, slider, 165, 98, width - 422, 34);
            Ui.Place(group, percent, width - 245, 98, 69, 34);
            Ui.Place(group, auto, width - 174, 97, 70, 36);
            Ui.Place(group, apply, width - 96, 97, 76, 36);
            var limitLabel = Ui.Text("", 8, Ui.Muted);
            Ui.Place(group, limitLabel, 20, 132, width - 40, 22);
            Action showLimit = delegate
            {
                limitLabel.Text = slider.Value > limit ? "当前窗口最多显示 " + limit + "%，放大窗口后恢复所选比例。" : "";
            };
            slider.Changed += delegate { showLimit(); };
            showLimit();
        }
    }
}
