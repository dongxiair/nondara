using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace nondara
{
    // Keep native item checks, keyboard handling and scrolling for tag and task lists.
    internal sealed class ChoiceList : CheckedListBox
    {
        private readonly Motion check, hover;
        private int changing = -1, hot = -1;

        internal ChoiceList()
        {
            check = new Motion(this);
            hover = new Motion(this);
            Cursor = Cursors.Hand;
        }

        protected override void OnItemCheck(ItemCheckEventArgs e)
        {
            base.OnItemCheck(e);
            if (!IsHandleCreated || !Visible || e.CurrentValue == e.NewValue) return;
            bool on = e.NewValue != CheckState.Unchecked;
            float from = changing==e.Index ? check.Value : on ? 0 : 1;
            changing = e.Index;
            check.Animate(from,on ? 1 : 0,175,0,true);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            hot = -1;
            base.OnMouseEnter(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int index = IndexFromPoint(e.Location);
            if (hot==index) return;
            hot=index;
            hover.Animate(0,1,130);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hover.To(0,140);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index<0 || e.Index>=Items.Count || SystemInformation.HighContrast)
            {
                base.OnDrawItem(e);
                return;
            }
            bool selected = (e.State & DrawItemState.Selected)!=0;
            float on = changing==e.Index ? check.Value : GetItemChecked(e.Index) ? 1 : 0;
            float over = e.Index==hot ? hover.Value : 0;
            var g = e.Graphics;
            var state = g.Save();
            var surface = Ui.Blend(BackColor,Ui.Accent,Math.Max(on*.10,over*.13));
            using (var brush = new SolidBrush(surface)) g.FillRectangle(brush,e.Bounds);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform(Ui.Scale,Ui.Scale);
            int y = Ui.Units(e.Bounds.Y), h = Ui.Units(e.Bounds.Height), w = Ui.Units(e.Bounds.Width);
            int side = Math.Min(16,h-3);
            Ui.TickBox(g,new RectangleF(8,y+(h-side)/2f,side,side),surface,Ui.Blend(Ui.Dim,Ui.Accent,over),on);
            var color = Enabled ? Ui.Blend(ForeColor,Ui.Accent,.70*on) : Ui.Dim;
            Ui.DrawText(g,GetItemText(Items[e.Index]),Font,color,new Rectangle(32,y,w-39,h));
            if (selected && Focused && ShowFocusCues)
                Ui.Outline(g,new RectangleF(1,y+1,w-3,h-2),5,Ui.FocusBorder);
            g.Restore(state);
        }
    }
}
