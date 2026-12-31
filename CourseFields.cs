using System;
using System.Drawing;
using System.Windows.Forms;

namespace nondara
{
    internal sealed class WeekChoice : MotionButton
    {
        private readonly Motion selection;
        private bool chosen;
        internal readonly int Week;
        internal bool Chosen
        {
            get { return chosen; }
            set { SetChosen(value,0); }
        }

        internal void SetChosen(bool value, int delay)
        {
            chosen = value;
            AccessibleDescription = value ? "已选中" : "未选中";
            selection.To(value ? 1 : 0,IsHandleCreated ? 215 : 0,delay);
        }

        internal static void Batch(System.Collections.Generic.IEnumerable<WeekChoice> options, int mode)
        {
            // Commit the whole selection synchronously. Only paint is staggered.
            foreach (var b in options)
            {
                bool include = mode == 0 || (mode == 2 && b.Week % 2 != 0) || (mode == 3 && b.Week % 2 == 0);
                int n = b.Week-1;
                b.SetChosen(include,Math.Min(125,12*(n%8)+20*(n/8)));
            }
        }

        internal WeekChoice(int week)
        {
            Week = week;
            selection = new Motion(this);
            Text = week == 0 ? "本周" : week.ToString("00");
            AccessibleName = week == 0 ? Text : "第 " + week + " 周";
            AccessibleRole = AccessibleRole.CheckButton;
            Font = week == 0 ? Ui.Typeface(TextRole.Button) : Ui.Pixels(17, FontStyle.Bold, Ui.NumberFace);
        }

        protected override void PaintFace(Graphics g, RectangleF r, Size area)
        {
            float a = Enabled ? selection.Value : 0;
            Color back = Ui.Blend(Ui.Field,Ui.Accent,(Ui.IsLight ? .14 : .21)*a + Hover.Value*.09);
            float pulse = a*(1-a)*4;
            r.Inflate(-pulse,-pulse);
            Ui.Fill(g, r, 8, Enabled ? back : Ui.Back);
            Ui.Outline(g,r,8,Ui.Blend(Ui.Border,Ui.Accent,.75*a + .24*Hover.Value),1+.3f*pulse);
            if (Week != 0 && a>0) Ui.CheckStroke(g,r.Right-9,r.Top+8,7,Ui.Accent,(a-.22f)/.78f);
            Ui.DrawText(g, Text, Font, Enabled ? Ui.Blend(Ui.Muted, Ui.Accent, a) : Ui.Dim,
                new Rectangle(0, 0, area.Width, area.Height), TextFormatFlags.HorizontalCenter);
        }
    }

    internal sealed partial class MainWindow
    {
        private static void ClassField(Control parent, Control input, string label, int x, int y, int width)
        {
            input.AccessibleName = label;
            Ui.Place(parent, Ui.Text(label, 9, Ui.Muted), x, y, width, 23);
            Ui.RoundField(parent, input, x, y + 26, width);
        }

        private static SafeNumber ClassNumber(string label, int min, int max, int value)
        {
            return new SafeNumber { Minimum = min, Maximum = max, Value = value, AccessibleName = label };
        }
    }

    internal static partial class Ui
    {
        internal static Control RoundField(Control parent, Control input, int x, int y, int width, int height = 37)
        {
            var list = input as ListBox;
            if (list != null)
            {
                var wrapper = new SurfacePanel(list.BackColor,8) { Padding = Ui.Spacing(7,5,7,5) };
                list.IntegralHeight = false;
                list.Dock = DockStyle.Fill;
                Ui.MatchScrollBar(list);
                wrapper.Controls.Add(list);
                wrapper.TrackFocus(list);
                Ui.Place(parent,wrapper,x,y,width,height);
                return wrapper;
            }
            var choice = input as ComboBox;
            input.Font = Ui.Typeface(TextRole.Input);
            if (choice != null)
            {
                choice.ItemHeight = Math.Max(1, Ui.Px(height) - 6);
                Ui.Place(parent, choice, x, y, width, height);
                return choice;
            }
            var number = input as SafeNumber;
            if (number != null) number.BorderStyle = BorderStyle.None;
            var text = input as TextBox;
            if (text != null) text.BorderStyle = BorderStyle.None;
            var frame = new SurfacePanel(Ui.Field, 8);
            Ui.Place(parent, frame, x, y, width, height);
            input.Width = frame.Width - Ui.Px(number == null ? 22 : 32);
            input.Location = new Point(Ui.Px(11), Math.Max(1, (frame.Height - input.PreferredSize.Height) / 2));
            frame.Controls.Add(input);
            frame.TrackFocus(input);
            if (number != null)
            {
                foreach (Control child in number.Controls)
                    if (!(child is TextBox)) child.Visible = false;
                var steps = new StepButtons(number);
                Ui.Place(frame,steps,width-34,3,30,height-6);
                steps.BringToFront();
            }
            return frame;
        }

        // Retain NumericUpDown's text editing, validation and wheel guard. Draw
        // the stepper using the same palette and scaling as other form controls.
        private sealed class StepButtons : Control
        {
            private readonly SafeNumber field;
            private readonly Motion up,down,tap;
            private int pressed;
            internal StepButtons(SafeNumber value)
            {
                field = value;
                up = new Motion(this);
                down = new Motion(this);
                tap = new Motion(this);
                TabStop = false;
                DoubleBuffered = true;
                BackColor = Ui.Field;
                Cursor = Cursors.Hand;
                field.EnabledChanged += delegate { Enabled = field.Enabled; };
            }

            protected override void OnMouseWheel(MouseEventArgs e) { Ui.ScrollPage(this,e); }
            protected override void OnMouseMove(MouseEventArgs e)
            {
                up.To(e.Y<Height/2 ? 1 : 0,130);
                down.To(e.Y<Height/2 ? 0 : 1,130);
                base.OnMouseMove(e);
            }
            protected override void OnMouseLeave(EventArgs e) { up.To(0); down.To(0); base.OnMouseLeave(e); }
            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                field.Focus();
                pressed = e.Y < Height/2 ? 1 : -1;
                tap.Animate(1,0,220);
                if (pressed==1) field.UpButton(); else field.DownButton();
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Ui.Field);
                float half = Ui.BeginDraw(g,ClientSize).Height / 2f;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                for (int side=-1; side<=1; side+=2)
                {
                    float hot = side == 1 ? up.Value : down.Value;
                    float kick = side == pressed ? tap.Value : 0;
                    float y = half - side * (half*.43f + hot + kick);
                    if (hot>0 && Enabled)
                        Ui.Fill(g,new RectangleF(3,side==1 ? 1 : half,24,half-1),5,Ui.Blend(Ui.Field,Ui.Accent,.14*hot+.08*kick));
                    using (var pen = VectorInk.Pen(!Enabled ? Ui.Dim : Ui.Blend(Ui.Muted,Ui.Accent,hot),1.65f))
                        g.DrawLines(pen,new[] { new PointF(11,y+2*side),new PointF(15,y-2*side),new PointF(19,y+2*side) });
                }
            }
        }

    }
}
