using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace nondara
{
    internal static partial class WidgetFace
    {
        // Geometry is determined only by the requested outer size. The caption
        // never takes space from the dial, even when its content changes.
        internal static RectangleF ChartBounds(Rectangle frame)
        {
            float diameter = Math.Max(8, Math.Min(frame.Width - 24, frame.Height - 43));
            float free = frame.Height - diameter;
            return new RectangleF(frame.Left + (frame.Width - diameter) / 2f,
                frame.Top + Math.Max(10, free / 2 - 11), diameter, diameter);
        }

        internal static RectangleF CaptionBounds(Rectangle frame)
        {
            var chart = ChartBounds(frame);
            float top = chart.Bottom + Math.Min(17, Math.Max(8, (frame.Bottom - chart.Bottom) / 4));
            return new RectangleF(frame.X + 6, top, frame.Width - 12, Math.Min(29, frame.Bottom - top - 1));
        }

        internal static Rectangle DoneBounds(Rectangle frame)
        {
            return new Rectangle(frame.Right - 32, frame.Top + 4, 28, 28);
        }

        private static string CycleLabel(TaskItem task, AppData settings)
        {
            if (task.Type != "repeat") return "";
            switch (task.Repeat)
            {
                case "daily": return Local(settings, "每天", "每天", "Daily");
                case "weekly": return Local(settings, "每周", "每週", "Weekly");
                case "monthly": return Local(settings, "每月", "每月", "Monthly");
                case "yearly": return Local(settings, "每年", "每年", "Yearly");
                default: return "";
            }
        }

        internal static void Paint(Graphics graphics, Rectangle bounds, TaskItem task, DialReading dial, string theme, bool compact,
            AppData settings = null, int backgroundOpacity = 100, float reveal = 1, bool preview = false, float hover = 0,
            double seconds = 0, bool letteringOnly = false, GoldSparkles cachedGold = null, double? highlightTime = null)
        {
            if (bounds.Width < 48 || bounds.Height < 64 || task == null) return;
            var colors = GetAppearance(theme, task, dial);
            var chart = ChartBounds(bounds);
            bool small = chart.Width < 218;
            var state = graphics.Save();
            graphics.SetClip(bounds, CombineMode.Intersect);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float weight = (5 - task.Priority) / 5f;
            bool simple = task.DialStyle == "simple";
            bool orbit = IsOrbit(task);
            if (orbit)
            {
                if (!letteringOnly)
                    PaintOrbit(graphics, chart, colors.Accent, dial, reveal, weight, seconds, chart.Width >= 195);
            }
            else PaintRing(graphics, chart, dial, colors, backgroundOpacity, reveal, simple, weight);

            int opacity = Math.Max(0,Math.Min(100,backgroundOpacity));
            int shade = orbit ? 80 + opacity / 5 : 100 - opacity;
            var sparkle = cachedGold;
            if (sparkle==null && settings!=null && settings.DialText!=null && settings.DialText.HasGold)
                sparkle = new GoldSparkles();
            using (var type = new DialLettering(settings,colors,shade,sparkle))
            {
                float d = chart.Width;
                float cx = chart.Left + d / 2;
                float titleSize = Fit(d * (.087f + .005f * weight), 15, 42);
                float unitSize = Fit(d * .069f, 12, 31);
                float metaSize = Fit(d * .059f, 12, 28);
                float numberSize = d * .225f;
                string category = String.IsNullOrWhiteSpace(task.Category) ? "" : "  ·  " + task.Category;
                var title = (task.Title ?? "").Replace('\n', ' ').Replace('\r', ' ');
                var cycle = CycleLabel(task, settings);
                var meta = "P" + task.Priority + (cycle.Length > 0 ? "  ·  " + cycle : "") + category;
                type.Draw(graphics,meta,metaSize,type.Detail,Band(chart,orbit ? .162f : .146f,.55f,d*.084f),trim:true);
                type.Draw(graphics,title,titleSize,type.Ink,Band(chart,orbit ? .27f : .26f,.73f,d*.107f),trim:true,headline:true);

                float cell = d * .374f;
                for (int i = 0; i < 2; i++)
                {
                    float left = cx + (i-1)*cell;
                    var band = Band(chart,.456f,1,d*.194f);
                    band.X = left + cell*.04f;
                    band.Width = cell*.92f;
                    type.Draw(graphics,i==0 ? dial.Value : dial.Minor,numberSize,type.Number,band,true,headline:true);
                    band = Band(chart,.617f,1,d*.083f);
                    band.X = left;
                    band.Width = cell;
                    type.Draw(graphics,i==0 ? dial.Unit : dial.MinorUnit,unitSize,type.Detail,band);
                }
                using (var divider = new Pen(Color.FromArgb(96,type.Number),Fit(d*.005f,.9f,2)))
                    graphics.DrawLine(divider,cx,chart.Top+d*.385f,cx,chart.Top+d*.527f);

                string stamp = TargetText(dial,settings,d < (orbit ? 342 : 266));
                if (dial.UntilStart) PaintStartLabel(graphics,chart,settings,small,type);
                if (!small)
                {
                    var band = dial.UntilStart ? Band(chart,.819f,.62f,d*.079f) :
                        Band(chart,orbit ? .733f : .744f,.735f,d*.087f);
                    type.Draw(graphics,stamp,Fit(d*.064f,15,30),type.Ink,band);
                }
                PaintProgress(graphics,chart,colors,dial,small,reveal,type,orbit);

                var caption = CaptionBounds(bounds);
                if ((small || !String.IsNullOrWhiteSpace(task.Notes)) && caption.Height > 13)
                {
                    string text = small ? stamp : task.Notes.Replace('\n',' ').Replace('\r',' ');
                    float face = Fit(d*.061f,15,19);
                    if (backgroundOpacity>0 && !preview && !orbit)
                    {
                        float cap = Math.Min(caption.Width, type.Measure(graphics,text,face)+18);
                        caption.X += (caption.Width-cap)/2;
                        caption.Width = cap;
                        Ui.Fill(graphics,caption,caption.Height/2,WithOpacity(colors.Surface,backgroundOpacity));
                        caption.Inflate(-5,0);
                    }
                    caption.Inflate(0,-2);
                    type.Draw(graphics,text,face,type.Ink,caption,trim:!small);
                }
                if (sparkle!=null && cachedGold==null)
                {
                    double t=highlightTime ?? seconds;
                    bool move=t>0 && settings.DialMotion>0 && !settings.ReduceMotion && Motion.Enabled;
                    sparkle.Paint(graphics,move ? t : 0);
                }
            }
            if (!letteringOnly) PaintActions(graphics,bounds,hover,preview,colors.Surface,colors.Text,colors.Accent);
            graphics.Restore(state);
        }

        internal static string TargetText(DialReading dial, AppData settings, bool compact)
        {
            string time = compact ? dial.TargetUtc.ToLocalTime().ToString("MM.dd  HH:mm") : DateText(dial.TargetUtc,settings);
            if (dial.UntilStart) return time;
            return (dial.Status=="overdue" ? Local(settings,"逾期","逾期","Overdue") : Local(settings,"截止","截止","Due")) + "  " + time;
        }

        internal static string StartLabel(AppData settings)
        {
            return Local(settings,"距开始","距開始","Starts in");
        }

        private static void PaintStartLabel(Graphics g, RectangleF chart, AppData settings, bool small,
            DialLettering type)
        {
            float d = chart.Width;
            float size = Fit(d*.064f,13,27);
            var line = Band(chart,small ? .768f : .717f,.55f,d*.079f);
            float cy = line.Top+line.Height/2, gap = Math.Min(line.Width*.39f,size*type.Scale*2.05f);
            float cx = line.Left+line.Width/2;
            // Two short dotted trails replace the progress meter while waiting.
            using (var pen = new Pen(Color.FromArgb(195,type.Detail),Fit(d*.007f,1.45f,3.4f)))
            {
                pen.DashStyle = DashStyle.Dot;
                pen.DashCap = DashCap.Round;
                g.DrawLine(pen,cx-gap,cy,line.Left,cy);
                g.DrawLine(pen,cx+gap,cy,line.Right,cy);
            }
            line.Width = gap*2;
            line.X = cx-gap;
            type.Draw(g,StartLabel(settings),size,type.Detail,line);
        }

        internal static void PaintActions(Graphics g, Rectangle bounds, float amount, bool preview, Color surface, Color ink, Color accent)
        {
            if (amount <= .002f) return;
            Rectangle done = DoneBounds(bounds);
            var saved = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (preview) Ui.Icon(g, Glyph.Edit, done.X + 1, done.Y + 9, 18, Color.FromArgb((int)(amount * 255), ink));
            else
            {
                using (var back = new SolidBrush(Color.FromArgb((int)(amount * 229), surface))) g.FillEllipse(back, done);
                using (var edge = new Pen(Color.FromArgb((int)(amount * 203), accent), 1.35f)) g.DrawEllipse(edge, done);
                Ui.Icon(g, Glyph.Check, done.X + 3, done.Y + 3, 22, Color.FromArgb((int)(amount * 255), ink));
            }
            g.Restore(saved);
        }

        private static float Fit(float amount, float minimum, float maximum)
        {
            return Math.Max(minimum, Math.Min(maximum, amount));
        }

        private static RectangleF Band(RectangleF chart, float centerY, float relativeWidth, float height)
        {
            return new RectangleF(chart.Left + chart.Width * (1 - relativeWidth) / 2f, chart.Top + chart.Height * centerY - height / 2,
                chart.Width * relativeWidth, height);
        }

        private static void PaintProgress(Graphics g, RectangleF chart, Appearance colors, DialReading dial,
            bool small, float reveal, DialLettering type, bool orbit)
        {
            if (!dial.HasProgress) return;
            float d = chart.Width;
            float size = Fit(d * .066f, 14, 28);
            float cy = chart.Top + d * (small ? .772f : orbit ? .832f : .843f);
            float thickness = Fit(d / 71, 3, 8);
            float textWidth = Math.Max(39, size * type.Scale * 2.85f);
            float length = d * (small ? .59f : .52f);
            float left = chart.Left + (d - length) / 2;
            float bar = length - textWidth - 3;
            if (bar < 2) return;
            float top = cy - thickness / 2;
            Ui.Fill(g, new RectangleF(left, top, bar, thickness), thickness / 2, Color.FromArgb(95, colors.Muted));
            float used = (float)dial.Progress * bar * reveal;
            if (used >= 1) Ui.Fill(g, new RectangleF(left, top, used, thickness), thickness / 2, colors.Accent);
            type.Draw(g,dial.Progress.ToString("0%",CultureInfo.InvariantCulture),size,type.Number,
                new RectangleF(left+bar+3,cy-size*.48f,textWidth,size*.96f),true);
        }

        private static void PaintRing(Graphics g, RectangleF chart, DialReading dial, Appearance colors, int opacity,
            float reveal, bool simple, float weight)
        {
            float d = chart.Width;
            float stroke = Fit(d * .022f, 3.4f, 11f) * (simple ? .64f : 1);
            float cx = chart.Left + d / 2, cy = chart.Top + d / 2;
            if (opacity > 0)
            {
                using (var wash = new LinearGradientBrush(chart, WithOpacity(Mix(colors.Surface, colors.Accent, .095), opacity),
                    WithOpacity(colors.Surface, opacity), 75))
                    g.FillEllipse(wash, chart);
                using (var hairline = new Pen(Color.FromArgb(Math.Min(90, opacity), colors.Text), 1))
                    g.DrawEllipse(hairline, chart);
            }
            using (var rail = new Pen(Color.FromArgb(100, colors.Muted), stroke))
            {
                if (dial.UntilStart) WaitingStroke(rail);
                g.DrawEllipse(rail, chart);
            }
            if (!simple && d >= 143)
            {
                float r = d / 2 - stroke - 3;
                using (var tick = new Pen(colors.Muted))
                for (int i = 0; i < 60; i++)
                {
                    double angle = i * Math.PI / 30;
                    float dx = (float)Math.Sin(angle), dy = (float)Math.Cos(angle);
                    float length = i % 5 == 0 ? Fit(d * .024f, 3, 9) : 2f;
                    tick.Width = i % 5 == 0 ? 1.55f : 1;
                    tick.Color = Color.FromArgb(i % 5 == 0 ? 160 : 79, colors.Muted);
                    g.DrawLine(tick, cx + dx * r, cy + dy * r, cx + dx * (r - length), cy + dy * (r - length));
                }
            }
            float arc = (float)dial.Ring * reveal * 360;
            if (arc < .012f) return;
            if (!dial.UntilStart)
            {
                using (var shadow = new Pen(Color.FromArgb((int)(26 + 38 * weight), colors.Accent), stroke + 6)
                    { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(shadow, chart, -90, arc);
            }
            var tail = Mix(colors.Accent, colors.Text, .33);
            using (var ink = new LinearGradientBrush(chart, tail, colors.Accent, 46))
            using (var ring = new Pen(ink, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                if (dial.UntilStart) WaitingStroke(ring);
                if (arc > 359.95f) g.DrawEllipse(ring, chart);
                else g.DrawArc(ring, chart, -90, arc);
            }
            if (simple) return;
            double tip = (arc - 90) * Math.PI / 180;
            float x = cx + d / 2 * (float)Math.Cos(tip);
            float y = cy + d / 2 * (float)Math.Sin(tip);
            float rad = Math.Min(9, stroke * 1.02f);
            using (var bead = new SolidBrush(colors.Accent)) g.FillEllipse(bead, x - rad, y - rad, rad * 2, rad * 2);
            g.FillEllipse(Brushes.White, x - rad * .45f, y - rad * .45f, rad * .9f, rad * .9f);
        }

        private static readonly float[] WaitingPattern = { 1.65f, 2.05f };

        private static void WaitingStroke(Pen pen)
        {
            pen.DashCap = DashCap.Round;
            pen.DashPattern = WaitingPattern;
        }
    }
}
