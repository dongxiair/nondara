using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace nondara
{
    internal static partial class Ui
    {
        // ComboBox and UpDownBase consume WM_MOUSEWHEEL in different native paths.
        // Give the nearest scrolling surface the wheel without forwarding to the editor.
        internal static void ScrollPage(Control source, MouseEventArgs e)
        {
            var handled = e as HandledMouseEventArgs;
            if (handled != null) handled.Handled = true;
            for (var parent = source.Parent; parent != null; parent = parent.Parent)
            {
                var host = parent as ScrollableControl;
                if (host == null || !host.AutoScroll || !host.VerticalScroll.Visible) continue;
                int lines = SystemInformation.MouseWheelScrollLines;
                int page = lines < 0 ? host.ClientSize.Height : lines * Px(22);
                int delta = (int)Math.Round(page * (double)e.Delta / SystemInformation.MouseWheelScrollDelta);
                host.AutoScrollPosition = new Point(-host.AutoScrollPosition.X, Math.Max(0, -host.AutoScrollPosition.Y - delta));
                break;
            }
        }
    }

    internal sealed class SafeNumber : NumericUpDown
    {
        internal SafeNumber()
        {
            Font = Ui.Typeface(TextRole.Input);
            BackColor = Ui.Field;
            ForeColor = Ui.Ink;
        }

        protected override void OnMouseWheel(MouseEventArgs e) { Ui.ScrollPage(this, e); }
    }

    internal sealed class PercentSlider : Control
    {
        internal readonly int Minimum, Maximum;
        private int value;
        private bool dragging;
        private readonly Motion emphasis, thumb, grip;
        internal event Action<int> Changed, Committed;

        internal PercentSlider(string label, int min, int max, int initial)
        {
            AccessibleName = label;
            AccessibleRole = AccessibleRole.Slider;
            DoubleBuffered = ResizeRedraw = TabStop = true;
            Cursor = Cursors.Hand;
            BackColor = Ui.Surface;
            Minimum = min;
            Maximum = max;
            emphasis = new Motion(this);
            thumb = new Motion(this,initial);
            grip = new Motion(this);
            Value = initial;
        }

        internal int Value
        {
            get { return value; }
            set
            {
                int next = Math.Max(Minimum, Math.Min(Maximum, value));
                if (this.value == next) return;
                this.value = next;
                thumb.To(next,!dragging && IsHandleCreated ? 130 : 0);
                AccessibleDescription = value + "%";
                Invalidate();
                if (Changed != null) Changed(next);
            }
        }

        private void MoveThumb(int x)
        {
            double ratio = (x - Ui.Px(12)) / (double)Math.Max(1, Width - Ui.Px(24));
            Value = Minimum + (int)Math.Round(ratio * (Maximum - Minimum));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            dragging = Capture = true;
            emphasis.To(1);
            grip.To(1,110);
            MoveThumb(e.X);
            thumb.Animate(Value,Value,0);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging) MoveThumb(e.X);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!dragging || e.Button != MouseButtons.Left) return;
            MoveThumb(e.X);
            dragging = Capture = false;
            if (Committed != null) Committed(Value);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture) { dragging = false; grip.To(0,200); }
            base.OnMouseCaptureChanged(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e) { Ui.ScrollPage(this, e); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); emphasis.To(1); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (!Focused) emphasis.To(0); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); emphasis.To(1); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); emphasis.To(0); Invalidate(); }
        protected override bool IsInputKey(Keys key)
        {
            return key == Keys.Home || key == Keys.End || key >= Keys.Left && key <= Keys.Down || base.IsInputKey(key);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            switch (e.KeyCode)
            {
                case Keys.Left: case Keys.Down: Value--; break;
                case Keys.Right: case Keys.Up: Value++; break;
                case Keys.Home: Value = Minimum; break;
                case Keys.End: Value = Maximum; break;
                default: return;
            }
            e.Handled = true;
            if (Committed != null) Committed(Value);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var area = Ui.BeginDraw(g, ClientSize);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float y = area.Height / 2f;
            float w = Math.Max(1, area.Width - 24);
            float used = w * (thumb.Value - Minimum) / Math.Max(1, Maximum - Minimum);
            float half = 2.6f + .65f*emphasis.Value + grip.Value*.5f;
            Ui.Fill(g,new RectangleF(12,y-half,w,half*2),half,Ui.Border);
            if (used > .1f) Ui.FillAccent(g,new RectangleF(12,y-half,used,half*2),half,emphasis.Value);
            float x = 12 + used;
            float r = 7 + emphasis.Value * 1.4f + grip.Value*1.1f;
            float halo = 10 + 2*emphasis.Value;
            Ui.Fill(g,new RectangleF(x-halo,y-halo,2*halo,2*halo),halo,Ui.Blend(BackColor,Ui.Accent,.17*emphasis.Value+.13*grip.Value));
            Ui.Fill(g, new RectangleF(x - r, y - r, 2 * r, 2 * r), r, Ui.Accent);
            float center = 3 - grip.Value;
            Ui.Fill(g,new RectangleF(x-center,y-center,2*center,2*center),center,Ui.Surface);
            if (Focused && ShowFocusCues) Ui.Outline(g, new RectangleF(1, 1, area.Width - 2, area.Height - 2), 7, Ui.FocusBorder);
        }
    }
}
