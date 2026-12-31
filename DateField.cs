using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace nondara
{
    // Keep a stable reference date/time while a partial value is being typed.
    // In particular, 202612311856 must not be parsed relative to 20:26:00.
    internal sealed class DateField : Panel
    {
        internal readonly TextBox Input;
        internal readonly Button Toggle;
        internal event Action Changed;
        internal event Action InvalidEntry;
        internal event Action OpenRequested;
        private readonly Motion focus;
        private DateTime committed;
        private bool expanded, invalid, selectOnClick;

        internal DateField(string label, DateTime utc)
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Ui.Field;
            focus = new Motion(this);
            Input = new TextBox {
                BorderStyle = BorderStyle.None, BackColor = Ui.Field, ForeColor = Ui.Ink,
                Font = Ui.Pixels(17, FontStyle.Regular, "Segoe UI"), AccessibleName = label,
                AccessibleDescription = "整段输入日期和时间，或仅输入时间。按 F4 展开选择器。",
                TabIndex = 0
            };
            Toggle = new CalendarButton { AccessibleName = "选择" + label, TabIndex = 1 };
            Controls.Add(Input);
            Controls.Add(Toggle);
            Value = utc.ToLocalTime();
            Input.Enter += delegate
            {
                selectOnClick = MouseButtons == MouseButtons.Left;
                Input.SelectAll();
            };
            Input.MouseUp += delegate(object sender, MouseEventArgs e)
            {
                if (selectOnClick && e.Button == MouseButtons.Left && Input.SelectionLength == 0) Input.SelectAll();
                selectOnClick = false;
            };
            Input.TextChanged += delegate
            {
                SetError(false);
                if (Changed != null) Changed();
            };
            Input.Leave += delegate { Commit(); };
            Toggle.Click += delegate { if (OpenRequested != null) OpenRequested(); };
        }

        internal bool Typing { get { return Input.Focused && !invalid; } }

        internal bool Expanded
        {
            get { return expanded; }
            set
            {
                expanded = value;
                focus.To(value || ContainsFocus ? 1 : 0);
                ((CalendarButton)Toggle).Turn.To(value ? 1 : 0, 190);
            }
        }

        internal DateTime Value
        {
            get { return committed; }
            set
            {
                committed = DateEntry.WholeSecond(value);
                Input.Text = committed.ToString(DateEntry.Format, CultureInfo.InvariantCulture);
                SetError(false);
            }
        }

        internal bool TryGetValue(out DateTime value)
        {
            return DateEntry.TryParse(Input.Text, committed, out value);
        }

        internal bool Commit()
        {
            DateTime value;
            if (!TryGetValue(out value)) { SetError(true); return false; }
            Value = value;
            return true;
        }

        private void SetError(bool error)
        {
            if (invalid == error) return;
            invalid = error;
            Input.ForeColor = invalid ? Ui.Red : Ui.Ink;
            if (invalid && InvalidEntry != null) InvalidEntry();
            Invalidate();
        }

        protected override void OnEnter(EventArgs e) { base.OnEnter(e); focus.To(1); }
        protected override void OnLeave(EventArgs e) { base.OnLeave(e); if (!expanded) focus.To(0); }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (Input == null || Toggle == null) return;
            int height = Input.PreferredHeight;
            Toggle.SetBounds(Width - Ui.Px(49), Ui.Px(4), Ui.Px(44), Math.Max(1, Height - Ui.Px(8)));
            Input.SetBounds(Ui.Px(10), (Height - height) / 2, Math.Max(1, Width - Ui.Px(60)), height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var area = Ui.BeginDraw(g, ClientSize);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Ui.Back);
            var rect = new RectangleF(1, 1, area.Width - 2, area.Height - 2);
            Ui.Fill(g, rect, 8, Ui.Field);
            Ui.Outline(g, rect, 8, invalid ? Ui.Red : Ui.Blend(Ui.Border, Ui.Accent, focus.Value), 1 + focus.Value * .6f);
        }

        private sealed class CalendarButton : MotionButton
        {
            internal readonly Motion Turn;
            internal CalendarButton() { Turn = new Motion(this); }

            protected override void PaintFace(Graphics g, RectangleF bounds, Size area)
            {
                float intensity = Math.Max(Turn.Value, Hover.Value);
                Ui.Fill(g, bounds, 7, Ui.Blend(Ui.Field, Ui.Highlight, intensity));
                Color color = Ui.Blend(Ui.Muted, Ui.Accent, intensity);
                Ui.Icon(g, Glyph.Calendar, 5, (area.Height - 18) / 2, 18, color);
                var state = g.Save();
                g.TranslateTransform(32, area.Height / 2f);
                g.RotateTransform(180 * Turn.Value);
                Ui.Icon(g, Glyph.Down, -7, -7, 14, color);
                g.Restore(state);
            }
        }
    }
}
