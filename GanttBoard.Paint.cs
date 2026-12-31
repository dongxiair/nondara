using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace nondara
{
    internal sealed partial class GanttBoard
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Range == null || Width < 1 || Height < 1) return;
            var g = e.Graphics;
            var size = Ui.BeginDraw(g, ClientSize);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var frame = new RectangleF(1, 1, size.Width-2, size.Height-2);
            Ui.Fill(g, frame, 14, Ui.Surface);
            var state = g.Save();
            using (var clip = Ui.Rounded(frame,14)) g.SetClip(clip,CombineMode.Intersect);
            var header = Ui.Blend(Ui.Surface,Ui.Field,.42);
            using (var brush = new SolidBrush(header)) g.FillRectangle(brush,0,0,size.Width,Header);
            DrawAxis(g,size.Height);
            var now = clock.ToLocalTime();
            bool current = now.Date >= Range.First && now.Date <= Range.Last;
            float marker = Math.Max(Divider+2,Math.Min(RightEdge-2,Axis(now)));
            if (current)
            using (var pen = new Pen(Color.FromArgb(164, Ui.Accent),1.35f))
            {
                pen.DashPattern = new[] { 4f, 3f };
                g.DrawLine(pen, marker, Header, marker, size.Height);
            }
            int bottom = Math.Min(items.Count,Offset+PageSize+1);
            using (var rule = new Pen(Ui.Blend(Ui.Surface, Ui.Border, .66)))
            {
                for (int i=Offset; i<bottom; i++)
                {
                    int y = Header+(i-Offset)*Row;
                    if (y >= size.Height) break;
                    DrawTask(g, i, y);
                    g.DrawLine(rule, 15, y+Row, RightEdge, y+Row);
                }
            }
            using (var rule = new Pen(Ui.Border))
            {
                g.DrawLine(rule, Divider, 0, Divider, size.Height);
                g.DrawLine(rule, 0, Header, size.Width, Header);
            }
            Ui.DrawText(g,"任务",Ui.Pixels(17,FontStyle.Bold),Ui.Ink,new Rectangle(16,0,47,Header));
            Ui.DrawText(g,items.Count.ToString(),Ui.Pixels(16,FontStyle.Regular,Ui.NumberFace),Ui.Muted,new Rectangle(62,0,52,Header));
            if (current)
            {
                using (var dot = new SolidBrush(Ui.Accent)) g.FillEllipse(dot,marker-3.5f,Header-3.5f,7,7);
                Ui.Icon(g,Glyph.Clock,Divider-91,Header/2-8,16,Ui.Accent);
                Ui.DrawText(g, now.ToString("HH:mm"), Ui.Pixels(16,FontStyle.Regular,Ui.NumberFace),
                    Ui.Accent,new Rectangle(Divider-69,0,60,Header));
            }
            if (items.Count == 0)
            {
                int y = Header + (size.Height-Header)/2 - 24;
                Ui.Fill(g,new RectangleF(Divider+Span/2-131,y-10,262,66),11,Ui.Surface);
                Ui.Icon(g,Glyph.Gantt,Divider+Span/2-13,y-6,26,Ui.Dim);
                Ui.DrawText(g,Range.Scale == GanttScale.Fit ? "暂无符合条件的任务" : "该时段没有符合条件的任务",
                    Ui.Pixels(16), Ui.Muted, new Rectangle(Divider,y+24,Span,28), TextFormatFlags.HorizontalCenter);
            }
            g.Restore(state);
            Ui.Outline(g,frame,14,Ui.Border);
        }

        private void DrawAxis(Graphics g, int height)
        {
            dateLabels.Clear();
            // Keep a bounded number of ticks even if the first and last tasks
            // are many years apart. Day and week cells use local midnight.
            bool hours = Range.Days == 1;
            bool overview = Range.Days > 62;
            int cells = hours ? 24 : overview ? Math.Max(2,Span/75) : Range.Days;
            float cell = Span/(float)cells;
            int step = Math.Max(1,(int)Math.Ceiling(47/cell));
            if (hours) step = cell >= 53 ? 1 : cell >= 27 ? 2 : cell >= 18 ? 3 : 4;
            var now = clock.ToLocalTime();
            int today = (now.Date-Range.First).Days;
            using (var dayShade = new SolidBrush(Ui.Blend(Ui.Surface,Ui.Accent,Ui.IsLight ? .055 : .075)))
            using (var weekend = new SolidBrush(Ui.Blend(Ui.Surface,Ui.Field,.4)))
            using (var rule = new Pen(Ui.Blend(Ui.Surface,Ui.Border,.54)))
            {
                for (int i=0; i<cells; i++)
                {
                    float left = Divider+cell*i;
                    var date = hours ? Range.First.AddHours(i) : Range.DayAt((i+.5)/cells);
                    bool current = !overview && (hours ? today==0 && now.Hour==i : i==today);
                    bool rest = hours ? i<7 || i>=21 : !overview &&
                        (date.DayOfWeek==DayOfWeek.Saturday || date.DayOfWeek==DayOfWeek.Sunday);
                    if (current || rest) g.FillRectangle(current ? dayShade : weekend, left,Header,cell,height-Header);
                    if (i!=0 && (!hours || i%step==0)) g.DrawLine(rule,left,Header,left,height);
                    if (hours)
                    {
                        if (i%step == 0)
                            Ui.DrawText(g,date.ToString("HH:mm"),Ui.Pixels(15,FontStyle.Regular,Ui.NumberFace),
                                Ui.Muted,new Rectangle((int)left+4,0,(int)(step*cell)-4,Header));
                        continue;
                    }
                    if (!overview && !current && (i%step!=0 || (today>=0 && today<cells && Math.Abs(i-today)<step))) continue;
                    int slot = (int)Math.Ceiling(cell*step);
                    int cx = (int)Math.Round(left+cell/2);
                    cx = Math.Max(Divider+23,Math.Min(RightEdge-23,cx));
                    dateLabels.Add(Ui.DeviceRect(new Rectangle(cx-21,2,42,Header-4)),date);
                    string top = overview ? date.ToString("yyyy 年") : date.ToString("ddd",Chinese);
                    string lower = Range.Scale == GanttScale.Month && Range.Days>1 ? date.Day.ToString() : date.ToString("MM.dd");
                    if (current) Ui.Fill(g,new RectangleF(cx-22,29,44,24),8,Ui.Accent);
                    Ui.DrawText(g, top, Ui.Pixels(14),current ? Ui.Accent : Ui.Muted,
                        new Rectangle(cx-slot/2,5,slot,24),TextFormatFlags.HorizontalCenter);
                    Ui.DrawText(g,lower, Ui.Pixels(15, FontStyle.Bold,Ui.NumberFace),current ? Ui.OnAccent : Ui.Ink,
                        new Rectangle(cx-slot/2,28,slot,26),TextFormatFlags.HorizontalCenter);
                }
            }
        }

        private static readonly System.Globalization.CultureInfo Chinese =
            System.Globalization.CultureInfo.GetCultureInfo("zh-CN");

        private void DrawTask(Graphics g, int index, int y)
        {
            TaskItem task = items[index];
            string state = task.State(clock);
            Color tone = state=="done" ? Ui.Dim : state=="overdue" ? Ui.Red : state=="pending" ? Ui.Sky : Ui.Accent;
            float emphasis = index==pressed ? 1 : index==hot ? hover.Value : 0;
            bool keyed = Focused && ShowFocusCues && cursor == index;
            if (emphasis>0 || keyed)
            {
                using (var shade = new SolidBrush(Color.FromArgb(keyed ? 23 : (int)(18*emphasis), Ui.Accent)))
                    g.FillRectangle(shade,1,y+1,RightEdge-1,Row-1);
                if (keyed) Ui.Fill(g,new RectangleF(2,y+12,3,Row-24),1.5f,Ui.Accent);
            }
            Color level = task.Priority == 0 ? Ui.Red : task.Priority == 1 ? Ui.Orange :
                task.Priority == 2 ? Ui.Accent : task.Priority == 3 ? Ui.Sky : Ui.Muted;
            Ui.Fill(g,new RectangleF(14,y+17,34,30),8,Ui.Blend(Ui.Surface,level,.12));
            Ui.DrawText(g,"P"+task.Priority,Ui.Pixels(14,FontStyle.Bold,Ui.NumberFace),level,
                new Rectangle(14,y+17,34,30),TextFormatFlags.HorizontalCenter);
            Ui.DrawText(g,task.Title,Ui.Pixels(17,FontStyle.Bold),Ui.Ink,new Rectangle(59,y+6,Divider-69,27));
            Ui.DrawText(g,Ui.State(task,clock),Ui.Pixels(14),tone,new Rectangle(59,y+33,48,23));
            var start = task.StartUtc.ToLocalTime();
            var due = task.DueUtc.ToLocalTime();
            string pattern = start.Date == due.Date && Range.Days==1 ? "HH:mm" : "MM.dd";
            string interval = start.Date == due.Date && Range.Days>1 ?
                start.ToString("MM.dd  HH:mm") : start.ToString(pattern)+" – "+due.ToString(pattern);
            Ui.DrawText(g,interval,Ui.Pixels(14,FontStyle.Regular,Ui.NumberFace),Ui.Muted,new Rectangle(111,y+33,Divider-118,23));

            if (Range.Includes(task)) DrawBar(g,index,task,tone,state,emphasis);
        }

        private static string LengthLabel(TimeSpan length)
        {
            if (length.Ticks <= 0) return "里程碑";
            if (length.Days>0) return length.Days+"天"+(length.Hours==0 ? "" : length.Hours+"小时");
            if (length.Hours>0) return length.Hours+"小时"+(length.Minutes==0 ? "" : length.Minutes+"分");
            return length.Minutes>0 ? length.Minutes+"分钟" : Math.Max(1,length.Seconds)+"秒";
        }

        private void DrawBar(Graphics g, int index, TaskItem task, Color tone, string state, float emphasis)
        {
            var bar = Bar(task,index);
            float k = .55f + .45f*reveal.Value;
            var ink = Ui.Blend(Ui.Surface,tone,k);
            var contrast = Ui.IsLight && state!="done" ? Color.White : Ui.IsLight ? Ui.Ink : Ui.Back;
            var fill = Ui.Blend(Ui.Surface,ink,(state=="pending" ? .15 : .21)+.06*emphasis);
            string label = LengthLabel(task.DueUtc-task.StartUtc);
            if (task.StartUtc == task.DueUtc)
            {
                float x = bar.Left+bar.Width/2, y = bar.Top+bar.Height/2;
                using (var brush = new SolidBrush(ink))
                    g.FillPolygon(brush,new[] {new PointF(x,y-8),new PointF(x+7,y),new PointF(x,y+8),new PointF(x-7,y)});
            }
            else
            {
                Ui.Fill(g,bar,7,fill);
                float split = state == "active" ? Math.Max(bar.Left,Math.Min(bar.Right,Axis(clock.ToLocalTime()))) :
                    state == "pending" ? bar.Left : bar.Right;
                if (state == "active")
                {
                    double elapsed = (clock-task.StartUtc).TotalSeconds/(task.DueUtc-task.StartUtc).TotalSeconds;
                    label = "已用 "+Math.Min(99,(int)(elapsed*100))+"%";
                }
                if (split>bar.Left)
                {
                    var saved = g.Save();
                    g.SetClip(new RectangleF(bar.Left,bar.Top,split-bar.Left,bar.Height),CombineMode.Intersect);
                    using (var shape = Ui.Rounded(bar,7))
                    using (var brush = new LinearGradientBrush(bar,ink,Ui.Blend(ink,Ui.Surface,.18),16))
                        g.FillPath(brush,shape);
                    g.Restore(saved);
                }
                Ui.Outline(g,bar,7,Ui.Blend(fill,ink,.56+.44*emphasis),1+emphasis*.5f);
                bool before = Range.Fraction(task.StartUtc.ToLocalTime())<0;
                bool after = Range.Fraction(task.DueUtc.ToLocalTime())>1;
                if (bar.Width>=24)
                {
                    if (before) Ui.Icon(g,Glyph.Back,bar.Left+1,bar.Top+5,14,split>bar.Left+9 ? contrast : ink);
                    if (after) Ui.Icon(g,Glyph.Next,bar.Right-15,bar.Top+5,14,split>bar.Right-8 ? contrast : ink);
                }
            }

            var font = Ui.Pixels(14);
            int w = Ui.Units(TextRenderer.MeasureText(g,label,font,Size.Empty,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width)+4;
            int rightLabel = (int)bar.Right+9, leftLabel = (int)bar.Left-w-9;
            var color = state=="done" ? Ui.Muted : tone;
            float marker = Axis(clock.ToLocalTime());
            if (marker>=rightLabel-4 && marker<=rightLabel+w+4) rightLabel=(int)marker+7;
            if (marker>=leftLabel-4 && marker<=leftLabel+w+4) leftLabel=(int)marker-w-7;
            // Pick the closer clear side. If avoiding the clock would detach
            // the label from a long bar, put it inside that bar instead.
            int rightGap = rightLabel+w<=RightEdge-5 ? rightLabel-(int)bar.Right : int.MaxValue;
            int leftGap = leftLabel>=Divider+5 ? (int)bar.Left-leftLabel-w : int.MaxValue;
            int left = rightGap <= leftGap ? rightLabel : leftLabel;
            if (Math.Min(leftGap,rightGap)>26 && bar.Width>=w+38)
            {
                left=(int)bar.Left+18;
                if (state!="pending" && (state!="active" || marker>=left+w))
                    color=contrast;
                else if (state=="active" && marker>left-4)
                    left = (int)bar.Right-w-18;
            }
            if (left<Divider+5 || left+w>RightEdge-5) return;
            Ui.DrawText(g,label,font,color,new Rectangle(left,(int)bar.Top,w,24));
        }
    }
}
