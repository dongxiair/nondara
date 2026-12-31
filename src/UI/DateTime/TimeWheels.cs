using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace nondara
{
    // Each column wraps independently, so changing seconds cannot move the deadline.
    internal sealed class TimeWheels : Control
    {
        private static readonly string[] Units = { "时", "分", "秒" };
        private const int Header = 38, Row = 34, Center = Header + 2 * Row;
        private readonly int[] digits = new int[3];
        private readonly Motion[] offsets = new Motion[3];
        private readonly Motion warmth, reveal, current;
        private int column, hover = -1, hoverRow = -1, target = -1, wheelDelta;
        private int downY, dragged;
        private bool tracking, moved, wheelArmed;
        internal event Action<TimeSpan> Picked;
        internal event Action GridChanged;
        internal bool InGrid { get; private set; }

        private readonly int columns;

        internal TimeWheels(bool seconds = true)
        {
            columns = seconds ? 3 : 2;
            warmth = new Motion(this);
            reveal = new Motion(this,1);
            current = new Motion(this);
            BackColor = Ui.Surface;
            DoubleBuffered = ResizeRedraw = TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.SpinButton;
            AccessibleDescription = "点击中间数字可以点选。上下键调整数值，左右键切换。";
            for (int i = 0; i < offsets.Length; i++) offsets[i] = new Motion(this);
        }

        internal void SetTime(TimeSpan time, bool reset)
        {
            digits[0] = time.Hours;
            digits[1] = time.Minutes;
            digits[2] = columns == 3 ? time.Seconds : 0;
            if (reset)
            {
                column = 0;
                current.Animate(0,0,0);
                wheelDelta = 0;
                for (int i = 0; i < offsets.Length; i++) offsets[i].Animate(.36f, 0, 185, 28 * i);
                SetGrid(false);
            }
            AccessibleName = "时间 " + time.ToString(columns == 3 ? @"hh\:mm\:ss" : @"hh\:mm");
            Invalidate();
        }

        private static int Count(int index) { return index == 0 ? 24 : 60; }

        private void Step(int delta)
        {
            if (delta == 0) return;
            int count = Count(column);
            digits[column] = ((digits[column] + delta) % count + count) % count;
            float distance = Math.Max(-2, Math.Min(2, offsets[column].Value + delta));
            offsets[column].Animate(distance, 0, 145);
            Picked(new TimeSpan(digits[0], digits[1], digits[2]));
        }

        private void SetGrid(bool open)
        {
            if (InGrid == open) return;
            InGrid = open;
            target = hover = hoverRow = -1;
            reveal.Animate(0,1,185);
            if (GridChanged != null) GridChanged();
            Invalidate();
        }

        private int ColumnAt(int x)
        {
            return Math.Max(0, Math.Min(columns - 1, x * columns / Math.Max(1, Width)));
        }

        private int GridAt(Point point)
        {
            if (!ClientRectangle.Contains(point) || point.Y < Ui.Px(Header)) return -1;
            int row = (point.Y - Ui.Px(Header)) * (Count(column) / 6) / Math.Max(1, Height - Ui.Px(Header));
            return row * 6 + point.X * 6 / Math.Max(1, Width);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            var handled = e as HandledMouseEventArgs;
            if (handled != null) handled.Handled = true;
            if (!wheelArmed || !Focused || InGrid || ColumnAt(e.X) != column)
            {
                Ui.ScrollPage(this, e);
                return;
            }
            wheelDelta += e.Delta;
            int steps = wheelDelta / SystemInformation.MouseWheelScrollDelta;
            wheelDelta %= SystemInformation.MouseWheelScrollDelta;
            Step(-steps);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            if (InGrid)
            {
                int digit = GridAt(e.Location);
                if (digit >= 0) Step(digit - digits[column]);
                SetGrid(false);
                return;
            }
            column = ColumnAt(e.X);
            current.To(column,180);
            wheelArmed = true;
            wheelDelta = dragged = 0;
            downY = e.Y;
            tracking = true;
            moved = false;
            Capture = true;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (tracking)
            {
                if (Math.Abs(downY - e.Y) > Ui.Px(8)) moved = true;
                int next = (int)Math.Round((downY - e.Y) / (double)Ui.Px(Row));
                int change = next - dragged;
                dragged = next;
                Step(change);
                return;
            }
            int part = ColumnAt(e.X), row = (Ui.Units(e.Y) - Header + Row) / Row - 1;
            int cell = InGrid ? GridAt(e.Location) : -1;
            if (hover == part && hoverRow == row && target == cell) return;
            hover = part;
            hoverRow = row;
            target = cell;
            warmth.Animate(0,1,115);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!tracking || e.Button != MouseButtons.Left) return;
            tracking = false;
            Capture = false;
            if (moved || Math.Abs(downY - e.Y) > Ui.Px(8) || !ClientRectangle.Contains(e.Location)) return;
            int y = Ui.Units(e.Y);
            if (y < Header || (y >= Center && y < Center + Row)) SetGrid(true);
            else Step(Math.Min(4, (y - Header) / Row) - 2);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture) tracking = false;
            base.OnMouseCaptureChanged(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            wheelArmed = false;
            hover = hoverRow = target = -1;
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { wheelArmed = false; base.OnLostFocus(e); Invalidate(); }

        protected override bool IsInputKey(Keys key)
        {
            return (key >= Keys.Left && key <= Keys.Down) || key == Keys.Space || base.IsInputKey(key);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            switch (e.KeyCode)
            {
                case Keys.Up: Step(InGrid ? -6 : -1); break;
                case Keys.Down: Step(InGrid ? 6 : 1); break;
                case Keys.Left: case Keys.Right:
                    int direction = e.KeyCode == Keys.Left ? -1 : 1;
                    if (InGrid) Step(direction);
                    else
                    {
                        column = (column + direction + columns) % columns;
                        current.To(column,180);
                    }
                    Invalidate();
                    break;
                case Keys.Space: SetGrid(!InGrid); break;
                default: return;
            }
            e.Handled = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var size = Ui.BeginDraw(g, ClientSize);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (InGrid) { DrawGrid(g, size); return; }

            int w = size.Width;
            Ui.Fill(g, new Rectangle(0, Center - 3, w, Row + 6), 11, Ui.Blend(Ui.Field,Ui.Highlight,reveal.Value));
            var center = TextFormatFlags.HorizontalCenter;
            for (int i = 0; i < columns; i++)
            {
                int x = i * w / columns, width = w / columns;
                bool hot = hover == i;
                if (hot && hoverRow < 0) Ui.Fill(g, new Rectangle(x + 4, 1, width - 8, Header - 4), 8,
                    Ui.Blend(BackColor,Ui.Field,warmth.Value));
                Ui.DrawText(g, Units[i], Ui.Pixels(16, FontStyle.Bold), hot ? Ui.Accent : Ui.Muted,
                    new Rectangle(x, 0, width - 13, Header), center);
                Ui.Icon(g, Glyph.Down, x + width / 2 + 6, 12, 14, Ui.Accent);
                if (i > 0) Ui.DrawText(g, ":", Ui.Pixels(21, FontStyle.Bold, "Segoe UI"), Ui.Accent,
                    new Rectangle(x - 7, Center - 2, 14, Row), center);
                if (hot && hoverRow >= 0 && hoverRow < 5)
                    Ui.Fill(g, new Rectangle(x + 7, Header + hoverRow * Row + 1, width - 14, Row - 2), 8,
                        hoverRow == 2 ? Ui.Blend(Ui.Highlight, Ui.Accent, .14*warmth.Value) :
                        Ui.Blend(BackColor,Ui.Field,warmth.Value));
                for (int j = -4; j <= 4; j++)
                {
                    float offset = j + offsets[i].Value;
                    float distance = Math.Abs(offset);
                    if (distance > 2.55f) continue;
                    int number = (digits[i] + j + Count(i)) % Count(i);
                    bool selected = distance < .5f;
                    Color ink = selected ? Ui.Accent : distance > 1.5f ? Ui.Dim : Ui.Muted;
                    if (distance > 2) ink = Ui.Blend(ink, Ui.Surface, (distance - 2) / .55);
                    Ui.DrawText(g, number.ToString("00"),
                        Ui.Pixels(selected ? 24 : distance > 1.5f ? 16 : 18, selected ? FontStyle.Bold : FontStyle.Regular, "Segoe UI"),
                        ink, new Rectangle(x, Center + (int)Math.Round(offset * Row), width, Row), center);
                }
            }
            if (Focused)
            {
                float cellWidth = w/(float)columns;
                Ui.Outline(g,new RectangleF(7+cellWidth*current.Value,Center-1,cellWidth-14,Row+2),9,Ui.FocusBorder,1.4f);
            }
        }

        private void DrawGrid(Graphics g, Size size)
        {
            var center = TextFormatFlags.HorizontalCenter;
            Ui.DrawText(g, new[] { "选择小时", "选择分钟", "选择秒数" }[column],
                Ui.Pixels(16, FontStyle.Bold), Ui.Ink, new Rectangle(0, 0, size.Width, Header), center);
            Ui.Icon(g, Glyph.Close, size.Width - 24, 10, 18, Ui.Accent);
            int rows = Count(column) / 6;
            for (int i = 0; i < Count(column); i++)
            {
                int y = Header + i / 6 * (size.Height - Header) / rows;
                var rect = new Rectangle(i % 6 * size.Width / 6, y, size.Width / 6, (size.Height - Header) / rows);
                bool selected = i == digits[column];
                if (selected)
                {
                    var highlight = RectangleF.Inflate(rect,-2,-.5f);
                    float pad = 3*(1-reveal.Value);
                    highlight.Inflate(-pad,-pad);
                    Ui.FillAccent(g,highlight,7);
                }
                else if (i == target) Ui.Fill(g, Rectangle.Inflate(rect, -2, 0), 7,Ui.Blend(BackColor,Ui.Highlight,warmth.Value));
                rect.Y += (int)Math.Round((1-reveal.Value)*3);
                Ui.DrawText(g, i.ToString("00"), Ui.Pixels(column == 0 ? 18 : 15,
                    selected ? FontStyle.Bold : FontStyle.Regular, "Segoe UI"), selected ? Ui.OnAccent : Ui.Blend(Ui.Dim,Ui.Ink,reveal.Value), rect, center);
            }
        }
    }
}
