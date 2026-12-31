using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace nondara
{
    internal enum PetAction { None, Complete, Snooze, Details, Dismiss }

    internal static class NoticeBubble
    {
        internal const int Width = 330, Height = 143;

        private static Rectangle Button(PetAction action, bool course)
        {
            switch (action)
            {
                case PetAction.Dismiss: return new Rectangle(286, 6, 36, 32);
                case PetAction.Complete: return course ? Rectangle.Empty : new Rectangle(15, 94, 78, 35);
                case PetAction.Snooze: return new Rectangle(course ? 15 : 102, 94, course ? 144 : 118, 35);
                case PetAction.Details: return new Rectangle(course ? 169 : 228, 94, course ? 146 : 87, 35);
                default: return Rectangle.Empty;
            }
        }

        internal static PetAction Hit(PointF logicalPoint, PetMessage message)
        {
            for (PetAction a = PetAction.Complete; a <= PetAction.Dismiss; a++)
                if ((a != PetAction.Snooze || message.DelayMinutes > 0) && Button(a, message.Lesson).Contains((int)logicalPoint.X,(int)logicalPoint.Y)) return a;
            return PetAction.None;
        }

        internal static void Paint(Graphics g, RectangleF rect, bool above, float tail, PetMessage msg, int queued,
            bool light, PetAction hot, PetAction pressed)
        {
            var state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.TranslateTransform(rect.Left, rect.Top);
            g.ScaleTransform(rect.Width / Width, rect.Height / Height);
            var back = light ? Color.FromArgb(255,251,244) : Color.FromArgb(35,35,55);
            var ink = light ? Color.FromArgb(44,39,58) : Color.FromArgb(254,246,234);
            var muted = light ? Color.FromArgb(91,79,97) : Color.FromArgb(211,208,232);
            var accent = light ? Color.FromArgb(87,65,184) : Color.FromArgb(190,182,255);
            var orange = light ? Color.FromArgb(167,74,27) : Color.FromArgb(255,181,107);
            var frame = new RectangleF(1,1,Width-2,Height-2);
            Ui.Fill(g, frame, 19, back);
            Ui.Outline(g, frame, 19, WidgetFace.Mix(back,accent,.37),1.2f);
            float h = above ? Height-3 : 3;
            float dy = above ? 1 : -1;
            tail = Math.Max(34,Math.Min(Width-34,tail));
            VectorInk.Fill(g,back,tail-13,h,tail-9,h+dy*4,tail,h+dy*11,tail+4,h+dy*14,
                tail+8,h+dy*14,tail+3,h+dy*7,tail+12,h);
            string kind = msg.Lesson ? "课程提醒" : msg.Urgent ? "紧急任务" : "任务提醒";
            if (queued > 1) kind += "     ·     还有 " + (queued-1) + " 条";
            var tag = msg.Urgent ? orange : accent;
            VectorInk.Star(g,tag,23,22,7.5f);
            WidgetFace.Text(g,kind,14,tag,new RectangleF(37,7,246,29),FontStyle.Bold);
            WidgetFace.Text(g,msg.Title,21,ink,new RectangleF(13,34,Width-26,31),FontStyle.Bold);
            WidgetFace.Text(g,msg.Detail,15,muted,new RectangleF(14,63,Width-28,24));
            for (PetAction a = PetAction.Complete; a <= PetAction.Dismiss; a++)
            {
                var r = Button(a,msg.Lesson);
                if (r.IsEmpty || (a == PetAction.Snooze && msg.DelayMinutes == 0)) continue;
                bool primary = a == PetAction.Complete || (msg.Lesson && a == PetAction.Details);
                var surface = primary ? accent : WidgetFace.Mix(back,accent,.12);
                if (hot == a) surface = WidgetFace.Mix(surface,ink,pressed == a ? .19 : .08);
                if (a == PetAction.Dismiss)
                {
                    if (hot == a) Ui.Fill(g,r,10,surface);
                    Ui.Icon(g,Glyph.Close,r.X+9,r.Y+7,18,muted);
                    continue;
                }
                string caption = a == PetAction.Complete ? "完成" : a == PetAction.Snooze ? msg.DelayMinutes + " 分钟后" :
                    msg.Lesson ? "查看课程" : "详情";
                Ui.Fill(g,r,10,surface);
                WidgetFace.Text(g,caption,15,primary ? back : ink,r,FontStyle.Bold,StringAlignment.Center);
            }
            g.Restore(state);
        }
    }
}
