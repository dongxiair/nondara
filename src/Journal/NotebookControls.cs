using System;
using System.Drawing;

namespace nondara
{
    internal sealed class NotebookLink : MotionButton
    {
        private readonly Motion active;
        private readonly string caption;
        internal readonly string Key;

        internal NotebookLink(string key, string text, string caption, bool picked)
        {
            Key = key;
            Text = text;
            this.caption = caption;
            AccessibleName = caption + "  " + text;
            active = new Motion(this, picked ? 1 : 0);
            Pick(picked);
        }

        internal void Pick(bool pick)
        {
            active.To(pick ? 1 : 0, 170);
            AccessibleDescription = pick ? "已选中" : "未选中";
        }

        protected override void PaintFace(Graphics g, RectangleF bounds, Size area)
        {
            var bg = Ui.Blend(Ui.Blend(Ui.Back, Ui.Field, Hover.Value), Ui.Highlight, active.Value);
            Ui.Fill(g, bounds, 11, bg);
            var tone = Ui.Blend(Ui.Muted, Ui.Accent, active.Value);
            int left = 15 + (int)(Hover.Value*2);
            Ui.DrawText(g, caption, Ui.Pixels(14), tone, new Rectangle(left,10,area.Width-left-12,22));
            Ui.DrawText(g, Text, Ui.Pixels(17,FontStyle.Bold), Ui.Ink, new Rectangle(left,34,area.Width-left-12,28));
        }
    }
}
