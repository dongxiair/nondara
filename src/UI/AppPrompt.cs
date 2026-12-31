using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace nondara
{
    // One modal surface for decisions, errors and results, including tray actions
    // where the manager may be hidden or on a different monitor.
    internal sealed class AppPrompt : Form
    {
        private readonly Glyph symbol;
        private readonly Color tone;

        internal static bool Confirm(Form owner, string title, string message, string action, Glyph icon, bool danger = false)
        {
            using (var prompt = new AppPrompt(owner,title,message,icon,action,danger))
                return prompt.ShowDialog(owner) == DialogResult.OK;
        }

        internal static void Info(Form owner, string title, string message, Glyph icon)
        {
            using (var prompt = new AppPrompt(owner,title,message,icon,null,false))
                prompt.ShowDialog(owner);
        }

        internal static DialogResult AskBackup(Form owner)
        {
            using (var prompt = new AppPrompt(owner,"退出未央","退出前要备份当前数据吗？",Glyph.Archive,"备份并退出",false,true))
                return prompt.ShowDialog(owner);
        }

        private AppPrompt(Form owner, string title, string message, Glyph icon, string action, bool danger, bool backup = false)
        {
            bool anchored = owner != null && owner.Visible && owner.WindowState != FormWindowState.Minimized;
            Rectangle area = (anchored ? Screen.FromControl(owner) : Screen.FromPoint(Cursor.Position)).WorkingArea;
            Rectangle anchor = anchored ? owner.Bounds : area;
            int w = Math.Min(backup ? 434 : 408, Ui.Units(area.Width) - 12);
            Text = AccessibleName = title;
            AccessibleRole = AccessibleRole.Dialog;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            Font = Ui.Typeface(TextRole.Body);
            BackColor = Ui.Surface;
            ForeColor = Ui.Ink;
            symbol = icon;
            tone = danger || icon == Glyph.Alert ? Ui.Red : Ui.Accent;

            var heading = Ui.Text(title, 12, Ui.Ink, true);
            heading.Font = Ui.Typeface(TextRole.Section);
            Ui.Place(this,heading,76,24,w-126,34);
            var close = new ActionButton("",ButtonStyle.Quiet,Glyph.Close) {
                AccessibleName = "关闭", ForeColor = Ui.Muted, TabStop = false,
                DialogResult = DialogResult.Cancel
            };
            Ui.Place(this,close,w-43,11,32,32);

            // Use the edit control's actual line breaks. Long file paths and
            // exception details remain selectable and scroll inside the dialog.
            var body = new TextBox {
                Multiline = true, ReadOnly = true, WordWrap = true, BorderStyle = BorderStyle.None,
                Font = Font, ForeColor = Ui.Muted, BackColor = BackColor, TabStop = false,
                AccessibleName = title, Text = (message ?? "").Trim().Replace("\r\n","\n").Replace("\n","\r\n")
            };
            Ui.Place(this,body,26,77,w-52,30);
            int maxHeight = Math.Max(28, Math.Min(248,Ui.Units(area.Height)-176));
            int lines = body.GetLineFromCharIndex(body.TextLength) + 1;
            int height = Math.Max(25, (int)Math.Ceiling((lines * body.Font.Height + 4)/Ui.Scale));
            if (height > maxHeight)
            {
                height = maxHeight;
                body.ScrollBars = ScrollBars.Vertical;
                Ui.MatchScrollBar(body);
            }
            body.Height = Ui.Px(height);
            int y = 77 + height + 23;
            int right = w - 24;
            var primary = AddAction(action ?? "知道了",danger ? ButtonStyle.Danger : ButtonStyle.Primary,
                backup ? DialogResult.Yes : DialogResult.OK,ref right,y);
            if (backup) AddAction("直接退出",ButtonStyle.Normal,DialogResult.No,ref right,y);
            var cancel = action == null ? primary : AddAction("取消",ButtonStyle.Normal,DialogResult.Cancel,ref right,y);
            CancelButton = cancel;
            AcceptButton = danger || backup ? cancel : primary;
            ActiveControl = (Control)AcceptButton;
            ClientSize = Ui.DeviceSize(w,y+62);
            using (var path = Ui.Rounded(ClientRectangle,Ui.Px(17)))
                Region = new Region(path);
            Location = new Point(
                Math.Max(area.Left,Math.Min(area.Right-Width,anchor.Left+(anchor.Width-Width)/2)),
                Math.Max(area.Top,Math.Min(area.Bottom-Height,anchor.Top+(anchor.Height-Height)/2)));
        }

        private ActionButton AddAction(string caption, ButtonStyle style, DialogResult result, ref int right, int y)
        {
            var button = new ActionButton(caption,style) { DialogResult = result };
            int width = Math.Max(85, Ui.Units(TextRenderer.MeasureText(caption,button.Font).Width)+28);
            Ui.Place(this,button,right-width,y,width,38);
            right -= width+10;
            return button;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ClassStyle |= 0x20000; // CS_DROPSHADOW
                return p;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            var size = Ui.BeginDraw(g,ClientSize);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Ui.Outline(g,new RectangleF(.5f,.5f,size.Width-1,size.Height-1),17,Ui.Border);
            Ui.Fill(g,new RectangleF(24,21,40,40),13,Ui.Blend(Ui.Surface,tone,Ui.IsLight ? .10 : .15));
            Ui.Icon(g,symbol,33,30,22,tone);
        }
    }
}
