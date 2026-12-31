using System;
using System.Drawing;
using System.Windows.Forms;

namespace nondara
{
    // The widget is drawn behind Explorer. This nearly transparent, non-activating
    // sibling in front of the shell's icon view only handles uncovered pointer input.
    internal sealed class DesktopPointerSurface : Form
    {
        private IntPtr host;
        private Rectangle position;
        private int cornerRadius;
        private Rectangle[] exclusions;
        private bool dialShape, hasCaption;

        internal DesktopPointerSurface()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.Black;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var styles = base.CreateParams;
                styles.ExStyle |= 0x08000080; // No activation or task switcher entry.
                return styles;
            }
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x0021) { message.Result = new IntPtr(3); return; } // MA_NOACTIVATE
            base.WndProc(ref message);
        }

        internal bool NativeAvailable
        {
            get { return !IsDisposed && (!IsHandleCreated || DesktopNative.IsWindow(Handle)); }
        }

        internal void ShowAboveIconView(IntPtr iconViewParent, Rectangle bounds, int radius, Rectangle[] iconBounds, bool dial, bool caption)
        {
            if (iconBounds == null || !DesktopNative.Covers(iconViewParent, bounds)) { Hide(); return; }
            if (Capture && Visible) return;
            if (Visible && host == iconViewParent && position == bounds && cornerRadius == radius && exclusions == iconBounds && dialShape == dial && hasCaption == caption &&
                DesktopNative.PointerSurfaceAboveIcons(Handle, host))
                return;

            if (position != bounds) Hide();
            if (host != iconViewParent || !IsHandleCreated || DesktopNative.GetParent(Handle) != iconViewParent)
            {
                Hide();
                if (!DesktopNative.Attach(Handle, iconViewParent) || !DesktopNative.EnablePointerSurface(Handle)) return;
                host = iconViewParent;
            }
            using (var path = WidgetFace.Rounded(new Rectangle(Point.Empty, bounds.Size), radius))
            {
                var region = new Region(path);
                if (dial)
                {
                    var local = new Rectangle(Point.Empty, bounds.Size);
                    using (var ring = new System.Drawing.Drawing2D.GraphicsPath())
                    {
                        var chart = WidgetFace.ChartBounds(local);
                        chart.Inflate(9, 9);
                        ring.AddEllipse(chart);
                        region.Intersect(ring);
                    }
                    var done = WidgetFace.DoneBounds(local);
                    region.Union(done);
                    // Keep a continuous path to the hover button even on wide widgets.
                    var center = WidgetFace.ChartBounds(local);
                    using (var bridge = new System.Drawing.Drawing2D.GraphicsPath())
                    using (var pen = new Pen(Color.Black, 21))
                    {
                        bridge.AddLine(center.X + center.Width * .80f, center.Y + center.Height * .20f, done.Left + 14, done.Top + 14);
                        bridge.Widen(pen);
                        region.Union(bridge);
                    }
                    var bottom = WidgetFace.CaptionBounds(local);
                    if ((caption || WidgetFace.ChartBounds(local).Width < 218) && bottom.Height > 0)
                        region.Union(bottom);
                }
                foreach (var icon in iconBounds)
                {
                    if (!icon.IntersectsWith(bounds)) continue;
                    var hole = icon;
                    hole.Offset(-bounds.Left, -bounds.Top);
                    region.Exclude(hole);
                }
                using (var g = CreateGraphics())
                {
                    if (region.IsEmpty(g))
                    {
                        region.Dispose();
                        Hide();
                        return;
                    }
                }
                var previous = Region;
                Region = region;
                if (previous != null) previous.Dispose();
            }
            if (!DesktopNative.PlacePointerSurface(Handle, host, bounds)) { Hide(); return; }
            position = bounds;
            cornerRadius = radius;
            exclusions = iconBounds;
            dialShape = dial;
            hasCaption = caption;
            if (!Visible) Show();
        }
    }
}
