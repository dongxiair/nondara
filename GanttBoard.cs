using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace nondara
{
    // A single viewport keeps the labels and the bars on the same row. Only
    // visible rows get painted, even when showing the whole task history.
    internal sealed partial class GanttBoard : Control
    {
        private const int Header = 60;
        private readonly VScrollBar scroll = new VScrollBar { TabStop = false };
        private readonly ToolTip tip = new ToolTip { InitialDelay = 440, ReshowDelay = 100, AutoPopDelay = 9000 };
        private readonly Action<string> preview;
        private readonly Action<DateTime> zoom;
        private readonly Motion reveal, hover;
        private readonly Dictionary<Rectangle, DateTime> dateLabels = new Dictionary<Rectangle,DateTime>();
        private IList<TaskItem> items = new TaskItem[0];
        private DateTime clock;
        private int hot = -1, cursor = -1, wheel;
        private int pressed = -1;
        private Point origin;
        private bool moved;

        internal GanttRange Range { get; private set; }
        internal int Offset { get { return scroll.Value; } }
        internal bool Tracking { get { return pressed >= 0; } }
        private int ViewHeight { get { return Math.Max(60,Ui.Units(Height)-Header-2); } }
        private int Row { get { return Math.Min(64, ViewHeight/(ViewHeight/60)); } }
        private int PageSize { get { return ViewHeight/Row; } }
        private int RightEdge { get { return Ui.Units(Width - (items.Count > PageSize ? scroll.Width : 0)) - 2; } }
        private int Divider { get { return Math.Min(330, Math.Max(223, RightEdge * 30 / 100)); } }
        private int Span { get { return Math.Max(1, RightEdge - Divider); } }

        internal GanttBoard(Action<string> preview, Action<DateTime> zoom)
        {
            this.preview = preview;
            this.zoom = zoom;
            Name = "GanttBoard";
            AccessibleRole = AccessibleRole.Table;
            AccessibleName = "任务甘特图";
            DoubleBuffered = ResizeRedraw = TabStop = true;
            BackColor = Ui.Back;
            reveal = new Motion(this, 1);
            hover = new Motion(this);
            Ui.MatchScrollBar(scroll);
            scroll.Width = Math.Min(scroll.Width,Ui.Px(17));
            scroll.ValueChanged += delegate
            {
                CancelPress();
                ClearHover();
                if (cursor >= 0) cursor = Math.Max(Offset,Math.Min(cursor,Offset+PageSize-1));
            };
            Controls.Add(scroll);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) tip.Dispose();
            base.Dispose(disposing);
        }

        internal void Display(GanttRange range, IList<TaskItem> tasks, int offset, bool animate)
        {
            CancelPress();
            ClearHover();
            Range = range;
            dateLabels.Clear();
            AccessibleName = "任务甘特图";
            items = tasks;
            clock = DateTime.UtcNow;
            scroll.SetBounds(Width-scroll.Width, Ui.Px(Header), scroll.Width, Math.Max(1,Height-Ui.Px(Header+2)));
            scroll.Visible = items.Count > PageSize;
            scroll.Maximum = Math.Max(0,items.Count-1);
            scroll.LargeChange = PageSize;
            ScrollTo(offset);
            cursor = items.Count > 0 ? Offset : -1;
            AccessibleDescription = range.First.ToString("yyyy.MM.dd") + " 至 " + range.Last.ToString("yyyy.MM.dd") +
                "，" + items.Count + " 项任务";
            reveal.Animate(animate ? 0 : 1, 1, 215);
        }

        internal void UpdateTime(DateTime now)
        {
            if ((now - clock).Duration().TotalSeconds < 30 && now.Minute == clock.Minute) return;
            clock = now;
            Invalidate();
        }

        private void ScrollTo(int n)
        {
            scroll.Value = Math.Max(0, Math.Min(n, items.Count-PageSize));
        }

        private void SelectRow(int index)
        {
            cursor = Math.Max(0, Math.Min(index,items.Count-1));
            if (cursor < Offset) ScrollTo(cursor);
            if (cursor >= Offset+PageSize) ScrollTo(cursor-PageSize+1);
            if (cursor < items.Count) AccessibleName = "甘特图 · " + items[cursor].Title;
            Invalidate();
        }

        private int RowAt(Point p)
        {
            if (!ClientRectangle.Contains(p) || p.Y < Ui.Px(Header) || p.X >= Ui.Px(RightEdge)) return -1;
            int index = Offset + (Ui.Units(p.Y)-Header)/Row;
            return index < items.Count ? index : -1;
        }

        private float Axis(DateTime local)
        {
            return Divider + (float)(Span * Math.Max(0,Math.Min(1,Range.Fraction(local))));
        }

        private RectangleF Bar(TaskItem task, int index)
        {
            float left = Axis(task.StartUtc.ToLocalTime()), right = Axis(task.DueUtc.ToLocalTime());
            float w = Math.Max(task.StartUtc == task.DueUtc ? 14 : 7, right-left);
            float x = Math.Max(Divider, Math.Min(RightEdge-w, (left+right-w)*.5f));
            return new RectangleF(x, Header+(index-Offset)*Row+(Row-24)/2, w, 24);
        }

        private bool CanPreview(int index, Point p)
        {
            if (index < 0) return false;
            if (p.X < Ui.Px(Divider)) return true;
            var bar = RectangleF.Inflate(Bar(items[index], index), 3, 4);
            return bar.Contains(Ui.Units(p.X), Ui.Units(p.Y));
        }

        private bool DateHeader(Point p)
        {
            return Range.Days > 1 && p.Y >= 0 && p.Y < Ui.Px(Header) && p.X >= Ui.Px(Divider) && p.X < Ui.Px(RightEdge);
        }

        private void ClearHover()
        {
            hot = -1;
            tip.SetToolTip(this, null);
            Cursor = Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (Tracking)
            {
                if (MovedTooFar(e.Location)) moved = true;
                return;
            }
            int index = RowAt(e.Location);
            Cursor = CanPreview(index,e.Location) || DateHeader(e.Location) ? Cursors.Hand : Cursors.Default;
            if (hot == index) return;
            hot = index;
            if (hot < 0) { tip.SetToolTip(this,null); Invalidate(); return; }
            var task = items[hot];
            string info = task.Title + (String.IsNullOrEmpty(task.Category) ? "" : "  ·  " + task.Category)
                + "\n开始  " + task.StartUtc.ToLocalTime().ToString("yyyy.MM.dd HH:mm:ss")
                + "\n截止  " + task.DueUtc.ToLocalTime().ToString("yyyy.MM.dd HH:mm:ss")
                + (task.CompletedUtc.HasValue ? "\n完成  " + task.CompletedUtc.Value.ToLocalTime().ToString("yyyy.MM.dd HH:mm:ss")
                    : "");
            tip.SetToolTip(this,info);
            hover.Animate(0,1,145);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            var index = RowAt(e.Location);
            if (!CanPreview(index,e.Location)) return;
            cursor = pressed = index;
            origin = e.Location;
            tip.SetToolTip(this,null);
            Capture = true;
            Invalidate();
        }

        // An accidental drag should neither open a dialog nor change the task.
        private bool MovedTooFar(Point point)
        {
            return Math.Abs(point.X-origin.X) >= Ui.Px(5) || Math.Abs(point.Y-origin.Y) >= Ui.Px(5);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            string id = null;
            if (Tracking && e.Button == MouseButtons.Left)
            {
                if (!moved && !MovedTooFar(e.Location) && RowAt(e.Location) == pressed && CanPreview(pressed,e.Location))
                    id = items[pressed].Id;
                CancelPress();
                ClearHover();
            }
            base.OnMouseUp(e);
            if (id != null) preview(id);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left || Tracking || !DateHeader(e.Location)) return;
            foreach (var label in dateLabels)
                if (label.Key.Contains(e.Location)) { zoom(label.Value); return; }
            zoom(Range.DayAt((Ui.Units(e.X)-Divider)/(double)Span));
        }

        private void CancelPress()
        {
            if (!Tracking) return;
            pressed = -1;
            moved = false;
            Capture = false;
            Invalidate();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture) CancelPress();
            base.OnMouseCaptureChanged(e);
        }

        protected override void OnMouseLeave(EventArgs e) { if (!Tracking) ClearHover(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { CancelPress(); Invalidate(); base.OnLostFocus(e); }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (Tracking) return;
            var handled = e as HandledMouseEventArgs;
            if (handled != null) handled.Handled = true;
            wheel += e.Delta;
            int amount = SystemInformation.MouseWheelScrollLines;
            ScrollTo(Offset - wheel/120 * (amount < 0 ? PageSize : amount));
            wheel %= 120;
        }

        protected override bool IsInputKey(Keys key)
        {
            switch (key)
            {
                case Keys.Up: case Keys.Down: case Keys.PageUp: case Keys.PageDown:
                case Keys.Home: case Keys.End: case Keys.Enter: case Keys.Escape: return true;
                default: return base.IsInputKey(key);
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { CancelPress(); ClearHover(); e.Handled = true; return; }
            if (Tracking || items.Count == 0) return;
            int index = cursor;
            switch (e.KeyCode)
            {
                case Keys.Home: index = 0; break;
                case Keys.End: index = items.Count-1; break;
                case Keys.Up: index--; break;
                case Keys.Down: index++; break;
                case Keys.PageUp: index -= PageSize; break;
                case Keys.PageDown: index += PageSize; break;
                case Keys.Enter: e.SuppressKeyPress = true; preview(items[cursor].Id); return;
                default: return;
            }
            e.Handled = true;
            SelectRow(index);
        }
    }
}
