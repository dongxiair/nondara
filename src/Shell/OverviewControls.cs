using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace nondara
{
    internal sealed class MetricButton : MotionButton
    {
        private readonly Color tone;
        private readonly Glyph symbol;
        private readonly Motion reveal;
        private readonly Motion number;
        private int total = -1;

        internal MetricButton(string caption, Glyph icon, Color accent, int delay)
        {
            Text = caption;
            Font = Ui.Pixels(16);
            tone = accent;
            symbol = icon;
            number = new Motion(this);
            reveal = new Motion(this, 1);
            if (delay >= 0) HandleCreated += delegate { reveal.Animate(0, 1, 265, delay); };
        }

        internal void SetCount(int count)
        {
            if (total == count) return;
            number.Animate(total == -1 ? 1 : 0, 1, 235);
            total = count;
            AccessibleName = Text + "，" + total + " 项";
        }

        protected override void PaintFace(Graphics g, RectangleF bounds, Size area)
        {
            float show = reveal.Value;
            float hover = Hover.Value;
            int y = area.Height / 2 + (int)Math.Round((1 - show) * 6 - hover + Press.Value * 2);
            bool narrow = area.Width < 190;
            int x = (narrow ? 30 : 41) + (symbol == Glyph.Tasks ? -6 : 0);
            float radius = (narrow ? 18 : 21) + hover;
            int left = x + (narrow ? 31 : 37);
            int available = area.Width - left - 4;
            Color surface = Ui.Blend(Ui.Back, tone, .075 * hover + .04 * Press.Value);
            if (symbol != Glyph.Tasks)
                using (var rule = new Pen(Ui.Blend(Ui.Back, Ui.Border, show * .76)))
                    g.DrawLine(rule, 0, y - 23, 0, y + 23);
            if (hover > 0 || Press.Value > 0) Ui.Fill(g, bounds, 13, surface);

            // An open clock arc sweeps along with the pointer, leaving the numbers still.
            Color ink = Ui.Blend(surface, tone, show);
            using (var tint = new SolidBrush(Ui.Blend(surface, tone, .105 * show)))
                g.FillEllipse(tint, x - radius, y - radius, radius * 2, radius * 2);
            float orbit = radius + 3;
            float angle = -30 + 44 * hover - (1 - show) * 48;
            double radians = angle * Math.PI / 180;
            using (var pen = new Pen(Ui.Blend(surface, tone, .44 * show), 1.4f))
            using (var dot = new SolidBrush(ink))
            {
                pen.StartCap = LineCap.Round;
                g.DrawArc(pen, x - orbit, y - orbit, 2 * orbit, 2 * orbit, angle - 74 - hover * 50, 74 + hover * 50);
                g.FillEllipse(dot, x + (float)Math.Cos(radians) * orbit - 2.4f,
                    y + (float)Math.Sin(radians) * orbit - 2.4f, 4.8f, 4.8f);
            }
            float size = narrow ? 21 : 23;
            Ui.Icon(g, symbol, x - size / 2, y - size / 2, size, ink);
            Ui.DrawText(g, Text, Font, Ui.Blend(surface, Ui.Muted, show), new Rectangle(left, y - 30, available, 23));
            string value = Math.Max(0, total).ToString();
            int px = Math.Min(34, available * 16 / value.Length / 10);
            Ui.DrawText(g, value, Ui.Pixels(Math.Max(14, px), FontStyle.Regular, Ui.NumberFace),
                Ui.Blend(surface, Ui.Ink, show * (.45 + .55 * number.Value)),
                new Rectangle(left - 1, y - 9 + (int)((1 - number.Value) * 5), available, 41));
        }
    }

    // The empty workspace uses the same clock, checklist and orbit as the populated view.
    internal sealed class EmptyIllustration : Control
    {
        private readonly Motion entry;
        private readonly Motion tilt;

        internal EmptyIllustration(bool animate)
        {
            DoubleBuffered = true;
            entry = new Motion(this, 1);
            tilt = new Motion(this);
            if (animate) HandleCreated += delegate { entry.Animate(0, 1, 360); };
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); tilt.To(1, 300); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); tilt.To(0, 330); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(Width / 2, Height / 2 + Ui.Px(3));
            float scale = Height / 132f * (.86f + .14f * entry.Value);
            g.ScaleTransform(scale, scale);
            var state = g.Save();
            g.RotateTransform(-13 + 8 * tilt.Value);
            using (var line = new Pen(Ui.Blend(BackColor, Ui.Sky, .46), 1.3f) { DashPattern = new[] { 3f, 4f } })
                g.DrawEllipse(line, -100, -34, 200, 68);
            Ui.Fill(g, new RectangleF(-43, -48, 73, 82), 12, Ui.Blend(BackColor, Ui.Sky, .4));
            g.Restore(state);
            state = g.Save();
            g.TranslateTransform(-10, -3 + (1 - entry.Value) * 12 - tilt.Value * 4);
            g.RotateTransform(7 - 6 * tilt.Value);
            var paper = new RectangleF(-34, -46, 72, 87);
            Ui.Fill(g, paper, 11, Ui.Blend(Ui.Surface, Ui.Sky, .16));
            Ui.Outline(g, paper, 11, Ui.Blend(Ui.Surface, Ui.Sky, .8), 1.4f);
            Ui.Fill(g, new RectangleF(-15, -50, 34, 10), 5, Ui.Sky);
            for (int i = 0; i < 3; i++)
            {
                float y = i * 18 - 25;
                Ui.Icon(g, Glyph.Check, -27, y - 3, 15, Ui.Accent);
                Ui.Fill(g, new RectangleF(-6, y + 2, 31 - i * 4, 4), 2, Ui.Blend(Ui.Surface, Ui.Sky, .65));
            }
            g.Restore(state);
            state = g.Save();
            g.TranslateTransform(31 + tilt.Value * 4, 17);
            using (var b = new SolidBrush(Ui.Accent)) g.FillEllipse(b, -29, -29, 58, 58);
            g.RotateTransform(-115 * (1 - entry.Value) + 25 * tilt.Value);
            Ui.Icon(g, Glyph.Clock, -25, -25, 50, Ui.OnAccent);
            g.Restore(state);
            Ui.Icon(g, Glyph.Add, 55, -51, 17, Ui.Orange);
            Ui.Icon(g, Glyph.Add, -86, 28, 14, Ui.Accent);
            Ui.Fill(g, new RectangleF(-74, -31, 7, 7), 4, Ui.Sky);
            Ui.Fill(g, new RectangleF(82, 15, 7, 7), 4, Ui.Orange);
        }
    }
}
