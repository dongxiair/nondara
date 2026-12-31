using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace nondara
{
    internal sealed class MotionLabel : Label
    {
        private readonly Motion entrance;
        internal MotionLabel(string caption, Font face, Color color, bool animate)
        {
            AutoSize = false;
            Text = caption;
            Font = face;
            ForeColor = color;
            BackColor = Ui.Back;
            DoubleBuffered = true;
            UseMnemonic = false;
            entrance = new Motion(this, 1);
            if (animate) HandleCreated += delegate { entrance.Animate(0, 1, 220); };
        }

        internal void Reveal(string message)
        {
            Text = message;
            entrance.Animate(0, 1, 210);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            int x = 3 + (int)Math.Round(9 * (1 - entrance.Value));
            Ui.DrawText(e.Graphics, Text, Font, Ui.Blend(BackColor, ForeColor, entrance.Value),
                new Rectangle(x, 0, Ui.Units(Width) - x, Ui.Units(Height)));
        }
    }

    // Keep Button's keyboard, dialog and accessibility behavior when drawing a custom face.
    internal abstract class MotionButton : Button
    {
        protected readonly Motion Hover;
        protected readonly Motion Press;
        private readonly Motion wave;
        private PointF origin;

        protected MotionButton()
        {
            Hover = new Motion(this);
            Press = new Motion(this);
            wave = new Motion(this,1);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            UseMnemonic = false;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Hover.To(1); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Hover.To(0); Press.To(0); }
        private void Push(int x, int y)
        {
            if (!Enabled || IsDisposed) return;
            origin = new PointF(x/Ui.Scale,y/Ui.Scale);
            wave.Animate(0,1,335,0,true);
            Press.To(1,80);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) Push(e.X,e.Y);
        }
        protected override void OnMouseUp(MouseEventArgs e) { Press.To(0); base.OnMouseUp(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space && Press.Value==0) Push(Width/2,Height/2);
            base.OnKeyDown(e);
        }
        protected override void OnKeyUp(KeyEventArgs e) { Press.To(0); base.OnKeyUp(e); }
        protected override void OnLostFocus(EventArgs e) { Press.To(0); base.OnLostFocus(e); }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture) Press.To(0);
            base.OnMouseCaptureChanged(e);
        }
        protected override void OnEnabledChanged(EventArgs e)
        {
            if (!Enabled)
            {
                Hover.To(0,0);
                Press.To(0,0);
                wave.Animate(1,1,0);
            }
            base.OnEnabledChanged(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent == null ? Ui.Back : Parent.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Size area = Ui.BeginDraw(g, ClientSize);
            float inset = 1 + Press.Value * 1.5f;
            var bounds = new RectangleF(inset, inset, area.Width - inset * 2, area.Height - inset * 2);
            PaintFace(g, bounds, area);
            if (Enabled && wave.Value<1) Ui.Ripple(g,bounds,origin,wave.Value,RippleColor);
            if (Focused && ShowFocusCues)
                Ui.Outline(g, new RectangleF(.7f, .7f, area.Width - 1.4f, area.Height - 1.4f), 10, Ui.Accent, 1.4f);
        }

        protected virtual Color RippleColor { get { return Ui.Accent; } }
        protected abstract void PaintFace(Graphics g, RectangleF bounds, Size area);
    }

    internal enum ButtonStyle { Normal, Primary, Navigation, Link, Quiet, Danger }

    internal sealed class ActionButton : MotionButton
    {
        internal readonly ButtonStyle Kind;
        internal Glyph Symbol;
        private readonly Motion active;
        private int badge;

        internal ActionButton(string label, ButtonStyle kind, Glyph symbol = Glyph.None)
        {
            active = new Motion(this);
            Text = label;
            Kind = kind;
            Symbol = symbol;
            Font = kind == ButtonStyle.Navigation ? Ui.Typeface(TextRole.Navigation) : Ui.Typeface(TextRole.Button);
            ForeColor = kind == ButtonStyle.Primary || kind == ButtonStyle.Danger ? Ui.OnAccent : Ui.Ink;
        }

        protected override Color RippleColor { get { return Kind == ButtonStyle.Primary || Kind == ButtonStyle.Danger ? Ui.OnAccent : Ui.Accent; } }

        internal void SelectPage(bool current, bool animate)
        {
            active.To(current ? 1 : 0, animate ? 225 : 0);
        }

        // Date and time shortcuts retain their selected state when typing or using the grid.
        internal void SetPicked(bool chosen, bool animate)
        {
            AccessibleDescription = chosen ? "已选中" : "未选中";
            active.To(chosen ? 1 : 0,animate && IsHandleCreated ? 195 : 0);
        }

        internal void SetBadge(int count)
        {
            if (badge == count) return;
            badge = count;
            Invalidate();
        }

        protected override void PaintFace(Graphics g, RectangleF bounds, Size area)
        {
            float hover = Enabled ? Hover.Value : 0;
            Color back = Parent == null ? Ui.Back : Parent.BackColor;
            int cy = area.Height / 2;
            if (Kind == ButtonStyle.Navigation)
            {
                float amount = active.Value;
                Color fill = Ui.Blend(Ui.Blend(back, Ui.Field, hover * .7), Ui.Highlight, amount);
                Ui.Fill(g, bounds, 11, fill);
                var ink = Ui.Blend(Ui.Blend(Ui.Muted, Ui.Ink, hover), Ui.Accent, amount);
                if (amount > 0)
                    Ui.Fill(g, new RectangleF(1, cy - amount * 10, 3.5f, amount * 20), 2, ink);
                int x = 17 + (int)Math.Round(hover * 2);
                Ui.MovingIcon(g, Symbol, x, cy - 10, 20, ink, hover);
                Ui.DrawText(g, Text, amount > .5f ? Ui.Pixels(17, FontStyle.Bold) : Font,
                    ink, new Rectangle(x + 34, 0, area.Width - x - 42, area.Height));
                if (badge > 0)
                {
                    Ui.Fill(g, new RectangleF(area.Width - 41, cy - 10, 30, 20), 10, Ui.Blend(fill, Ui.Red, .16));
                    Ui.DrawText(g, badge > 99 ? "99+" : badge.ToString(), Ui.Pixels(12, FontStyle.Bold, "Segoe UI"),
                        Ui.Red, new Rectangle(area.Width - 41, cy - 10, 30, 20), TextFormatFlags.HorizontalCenter);
                }
                return;
            }

            bool primary = Kind == ButtonStyle.Primary;
            bool danger = Kind == ButtonStyle.Danger;
            bool link = Kind == ButtonStyle.Link;
            bool quiet = Kind == ButtonStyle.Quiet || link;
            Color surface = primary ? Ui.Accent : quiet ? back : Ui.Field;
            surface = Ui.Blend(surface, primary ? Ui.AccentHover : Ui.Highlight, hover);
            if (danger) surface = Ui.Blend(Ui.Red,Ui.Ink,hover*.12);
            float chosen = Enabled ? active.Value : 0;
            surface = Ui.Blend(surface,Ui.Accent,chosen*(Ui.IsLight ? .13 : .19));
            surface = Enabled ? Ui.Blend(surface,back,Press.Value*.15) : Ui.Blend(back,Ui.Field,.68);
            if (primary && Enabled)
            {
                Ui.FillAccent(g, bounds, area.Height < 34 ? 8 : 10, hover);
                if (hover>0)
                    Ui.Outline(g, RectangleF.Inflate(bounds,-1,-1),area.Height<34 ? 7 : 9,
                        Color.FromArgb((int)(hover*96),Color.White));
            }
            else Ui.Fill(g, bounds, area.Height < 34 ? 8 : 10, surface);
            if (!primary && !danger && !quiet && Enabled)
                Ui.Outline(g,bounds,8,Ui.Blend(Ui.Blend(Ui.Border,Ui.FocusBorder,hover),Ui.Accent,chosen),1+.35f*chosen);
            Color text = Enabled ? primary || danger ? ForeColor : link ? Ui.Accent : Ui.Blend(ForeColor, Ui.Accent, Math.Max(hover,chosen)) : Ui.Dim;
            string label = Text;
            if (Symbol == Glyph.Add) label = label.TrimStart('＋', ' ');
            int icon = Symbol == Glyph.None ? 0 : (label.Length == 0 ? 18 : 17);
            int gap = label.Length == 0 || icon == 0 ? 0 : 7;
            int measured = TextRenderer.MeasureText(g, label, Font, Size.Empty,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
            int w = Math.Min(area.Width - 12 - icon - gap, (int)Math.Ceiling(measured / Ui.Scale));
            int left = TextAlign == ContentAlignment.MiddleLeft ? 10 : (area.Width - w - icon - gap) / 2;
            int down = (int)Math.Round(Press.Value);
            bool trailing = Symbol == Glyph.Arrow || Symbol == Glyph.Down || (Symbol == Glyph.Next && label.Length > 0);
            if (icon > 0)
                Ui.MovingIcon(g, Symbol, left + (trailing ? w + gap : 0) + (Symbol == Glyph.Arrow ? hover * 3 : 0),
                    cy - icon / 2 + down, icon, text, hover);
            Ui.DrawText(g, label, Font, text, new Rectangle(left + (trailing ? 0 : icon + gap), down, w, area.Height));
        }
    }

    internal sealed class ThemeButton : MotionButton
    {
        private readonly Motion slider, day, night;
        private bool? pointerChoice;
        internal bool RequestLight { get { return pointerChoice ?? !Ui.IsLight; } }
        internal ThemeButton(bool changing)
        {
            Text = AccessibleName = Ui.IsLight ? "切换到深色" : "切换到浅色";
            day = new Motion(this);
            night = new Motion(this);
            slider = new Motion(this, Ui.IsLight ? 0 : 1);
            if (changing) slider.Animate(1 - slider.Value, slider.Value, 230);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            day.To(e.X < Width/2 ? 1 : 0,210);
            night.To(e.X < Width/2 ? 0 : 1,210);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            day.To(0); night.To(0);
            base.OnMouseLeave(e);
        }

        protected override void PaintFace(Graphics g, RectangleF bounds, Size area)
        {
            Ui.Fill(g, bounds, 12, Ui.IsLight ? Ui.Field : Ui.Back);
            int half = (area.Width - 10) / 2;
            float stretch = 4 * slider.Value * (1-slider.Value) * 6;
            var thumb = new RectangleF(5 + slider.Value * half - stretch, 5, half + 2*stretch, area.Height - 10);
            Ui.Fill(g, thumb, 9, Ui.IsLight ? Ui.Surface : Ui.Field);
            Ui.Outline(g, thumb, 9, Ui.Blend(Ui.Border, Ui.FocusBorder, Hover.Value));
            for (int i = 0; i < 2; i++)
            {
                var color = Ui.Blend(Ui.Dim, Ui.Accent, i == 0 ? 1 - slider.Value : slider.Value);
                int x = 5 + i * half + (half - 53) / 2;
                float amount = i==0 ? day.Value : night.Value;
                color = Ui.Blend(color,Ui.Accent,amount*.8);
                Ui.MovingIcon(g, i == 0 ? Glyph.Sun : Glyph.Moon, x, area.Height / 2 - 8, 16, color,amount);
                Ui.DrawText(g, i == 0 ? "浅色" : "深色", Ui.Pixels(15), color, new Rectangle(x + 24, 0, 36, area.Height));
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            pointerChoice = e.X < Width / 2;
            base.OnMouseUp(e);
            pointerChoice = null;
        }
    }

    internal sealed class SwitchBox : CheckBox
    {
        private readonly Motion slide, hover, push;

        internal SwitchBox(string label, bool value)
        {
            Text = AccessibleName = label;
            ForeColor = Ui.Ink;
            Font = Ui.Pixels(16);
            Cursor = Cursors.Hand;
            UseMnemonic = false;
            Checked = value;
            slide = new Motion(this, value ? 1 : 0);
            hover = new Motion(this);
            push = new Motion(this);
            CheckedChanged += delegate { slide.To(Checked ? 1 : 0, IsHandleCreated ? 225 : 0); };
            MouseEnter += delegate { hover.To(1); };
            MouseLeave += delegate { hover.To(0); push.To(0); };
            MouseDown += (s,e) => { if (e.Button==MouseButtons.Left) push.To(1,75); };
            MouseUp += delegate { push.To(0); };
            MouseCaptureChanged += delegate { if (!Capture) push.To(0); };
            KeyDown += (s,e) => { if (e.KeyCode==Keys.Space) push.To(1,80); };
            KeyUp += delegate { push.To(0); };
            LostFocus += delegate { push.To(0); };
            EnabledChanged += delegate { if (!Enabled) { hover.To(0,0); push.To(0,0); } };
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint, true);
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            return new Size(Ui.Px(49) + TextRenderer.MeasureText(Text, Font).Width, Ui.Px(26));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent.BackColor);
            var area = Ui.BeginDraw(g, ClientSize);
            int cy = area.Height / 2;
            float t = slide.Value;
            float hot = hover.Value;
            var off = Ui.Blend(Ui.Field,Ui.Dim,.54);
            var track = Ui.Blend(Ui.Blend(off,Ui.FocusBorder,hot*.45),Ui.Blend(Ui.Accent,Ui.AccentHover,hot),t);
            if (!Enabled) track = Ui.Blend(Parent.BackColor,track,.48);
            if (hot>0) Ui.Fill(g,new RectangleF(0,cy-11,38,22),11,Ui.Blend(Parent.BackColor,Ui.Accent,.16*hot));
            Ui.Fill(g,new RectangleF(2,cy-9,34,18),9,track);
            float stretch = 15*t*(1-t)+push.Value*2;
            float left = 5 + t*(16-stretch);
            Color thumb = Ui.Blend(Color.White,Ui.OnAccent,t);
            Ui.Fill(g,new RectangleF(left,cy-6,12+stretch,12),6,thumb);
            Ui.CheckStroke(g,left+6+stretch/2,cy,7,track,(t-.51f)/.49f);
            Ui.DrawText(g,Text,Font,Enabled ? Ui.Blend(ForeColor,Ui.Accent,hot*.65) : Ui.Dim,
                new Rectangle(46,0,area.Width-47,area.Height));
            if (Focused && ShowFocusCues)
                Ui.Outline(g, new RectangleF(.5f, cy - 11, 37, 22), 11, Ui.Accent);
        }
    }

    internal sealed class ChoiceBox : ComboBox
    {
        private readonly Motion hover, focus, open, confirm;
        private int before = -1, previous = -1, direction;
        private bool expanded;

        internal ChoiceBox()
        {
            hover = new Motion(this);
            focus = new Motion(this);
            open = new Motion(this);
            confirm = new Motion(this,1);
            Cursor = Cursors.Hand;
            MouseEnter += delegate { hover.To(1,140); };
            MouseLeave += delegate { hover.To(0,185); };
            GotFocus += delegate { focus.To(1,155); };
            LostFocus += delegate { focus.To(0,190); };
            EnabledChanged += delegate
            {
                if (!Enabled) { hover.To(0,0); focus.To(0,0); confirm.Animate(1,1,0); }
            };
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (DroppedDown) base.OnMouseWheel(e);
            else Ui.ScrollPage(this, e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x020A && !DroppedDown)
            {
                int delta = (short)((long)m.WParam >> 16);
                Ui.ScrollPage(this, new MouseEventArgs(MouseButtons.None, 0, 0, 0, delta));
                return;
            }
            base.WndProc(ref m);
        }

        private void Confirm(int oldIndex)
        {
            if (oldIndex == SelectedIndex || oldIndex<0 || SelectedIndex<0 ||
                !IsHandleCreated || !Visible || !Enabled) return;
            direction = SelectedIndex > oldIndex ? 1 : -1;
            confirm.Animate(0,1,395,0,true);
        }

        protected override void OnSelectedIndexChanged(EventArgs e)
        {
            if (!expanded) Confirm(previous);
            previous = SelectedIndex;
            Invalidate();
            base.OnSelectedIndexChanged(e);
        }

        protected override void OnDropDown(EventArgs e)
        {
            expanded = true;
            before = SelectedIndex;
            confirm.Animate(1,1,0);
            open.To(1,210);
            // Leave room for the current item's tick, including in narrow filters.
            int width = Width;
            int max = Math.Min(Ui.Px(470),Screen.FromControl(this).WorkingArea.Width);
            for (int i=0;i<Items.Count && i<128 && width<max;i++)
            {
                int text = TextRenderer.MeasureText(GetItemText(Items[i]),Font).Width;
                width = Math.Max(width,text+Ui.Px(43)+SystemInformation.VerticalScrollBarWidth);
            }
            if (DropDownWidth<width) DropDownWidth = Math.Min(width,max);
            base.OnDropDown(e);
        }

        protected override void OnDropDownClosed(EventArgs e)
        {
            expanded = false;
            open.To(0,180);
            Confirm(before);
            hover.To(ClientRectangle.Contains(PointToClient(MousePosition)) ? 1 : 0);
            base.OnDropDownClosed(e);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index<0 || e.Index>=Items.Count) return;
            var g = e.Graphics;
            bool hot = (e.State & DrawItemState.Selected)!=0;
            bool chosen = e.Index == (expanded ? before : SelectedIndex);
            bool field = (e.State & DrawItemState.ComboBoxEdit)!=0;
            var state = g.Save();
            using (var brush = new SolidBrush(BackColor)) g.FillRectangle(brush,e.Bounds);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform(Ui.Scale,Ui.Scale);
            var r = new Rectangle(Ui.Units(e.Bounds.Left),Ui.Units(e.Bounds.Top),
                Ui.Units(e.Bounds.Width),Ui.Units(e.Bounds.Height));
            if (hot && !field) Ui.Fill(g,Rectangle.Inflate(r,-3,-1),6,Ui.Highlight);
            if (chosen && !field)
                Ui.CheckStroke(g,r.Left+15,r.Top+r.Height/2f,11,Ui.Accent,1);
            int gap = field ? 10 : 29;
            Color ink = !Enabled ? Ui.Dim : hot || chosen ? Ui.Accent : ForeColor;
            Ui.DrawText(g,GetItemText(Items[e.Index]),Font,ink,new Rectangle(r.Left+gap,r.Top,r.Width-gap-6,r.Height));
            g.Restore(state);
            base.OnDrawItem(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color parent = Parent == null ? Ui.Back : Parent.BackColor;
            g.Clear(parent);
            var area = Ui.BeginDraw(g, ClientSize);
            var bounds = new RectangleF(1,1,area.Width-2,area.Height-2);
            float active = Enabled ? Math.Max(focus.Value,open.Value) : 0;
            float hot = Enabled ? Math.Max(hover.Value,open.Value) : 0;
            float progress = confirm.Value;
            float tick = Math.Min(1,Math.Min(progress*3.6f,(1-progress)*4));
            Color fill = Enabled ? Ui.Blend(BackColor,Ui.Highlight,.42*hot+.22*tick)
                : Ui.Blend(parent,BackColor,.45);
            Ui.Fill(g,bounds,8,fill);
            Ui.Outline(g,bounds,8,Ui.Blend(Ui.Blend(Ui.Border,Ui.FocusBorder,hot),Ui.Accent,active),1+.5f*active);
            int offset = (int)Math.Round(4 * direction * Math.Max(0,1-progress*3));
            Ui.DrawText(g,Text,Font,Enabled ? Ui.Blend(ForeColor,Ui.Accent,tick*.85) : Ui.Dim,
                new Rectangle(10,offset,area.Width-35,area.Height));
            float cx = area.Width-16, cy = area.Height/2f;
            Color arrow = Ui.Blend(Ui.Muted,Ui.Accent,Math.Max(active,hot));
            if (tick < 1) Ui.Chevron(g,cx,cy,16,open.Value,Ui.Blend(arrow,fill,tick));
            if (tick>0) Ui.CheckStroke(g,cx,cy,11,Ui.Blend(fill,Ui.Accent,tick),tick);
        }
    }

    internal sealed class SurfacePanel : Panel
    {
        private readonly int radius;
        private readonly Motion focus;
        internal Glyph Symbol;

        internal SurfacePanel(Color color, int radius = 14)
        {
            this.radius = radius;
            BackColor = color;
            DoubleBuffered = true;
            ResizeRedraw = true;
            focus = new Motion(this);
        }

        internal void TrackFocus(Control input)
        {
            input.GotFocus += delegate { focus.To(1); };
            input.LostFocus += delegate { focus.To(0); };
            Click += delegate { input.Focus(); };
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            // A transparent child replays both parent paint passes on the
            // same Graphics. Leave its original offset and scale intact.
            var state = g.Save();
            g.Clear(Parent == null ? Ui.Back : Parent.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var size = Ui.BeginDraw(g, ClientSize);
            var area = new RectangleF(1, 1, size.Width - 2, size.Height - 2);
            Ui.Fill(g, area, radius, BackColor);
            Ui.Outline(g, area, radius, Ui.Blend(Ui.Border, Ui.Accent, focus.Value), 1 + .4f * focus.Value);
            Ui.Icon(g, Symbol, 13, size.Height / 2 - 9, 18, Ui.Blend(Ui.Dim, Ui.Accent, focus.Value));
            g.Restore(state);
        }
    }
}
