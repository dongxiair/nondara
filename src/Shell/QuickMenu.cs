using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace nondara
{
    // Native drop-downs handle focus, keyboard navigation and dismissal.
    // Only the drawing and spacing of the desktop shortcuts are custom.
    internal sealed class QuickMenu : ContextMenuStrip
    {
        private readonly int rowWidth;

        protected override Padding DefaultPadding { get { return Ui.Spacing(0,6,0,6); } }

        internal QuickMenu(int width = 166)
        {
            rowWidth = width+12;
            ShowImageMargin = ShowCheckMargin = false;
            ShowItemToolTips = true;
            ResetItems();
        }

        // WinForms can choose the screen containing most of the proposed
        // rectangle. Anchor the root at the invocation point
        // before that happens, including on displays above the primary one.
        protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified)
        {
            if (OwnerItem == null && (specified & BoundsSpecified.Location) != 0 && width > 0 && height > 0)
            {
                var area = Screen.FromPoint(new Point(x,y)).WorkingArea;
                x = Math.Max(area.Left, Math.Min(area.Right - width, x));
                y = Math.Max(area.Top, Math.Min(area.Bottom - height, y));
            }
            base.SetBoundsCore(x, y, width, height, specified);
        }

        internal void OpenChildrenTo(bool left)
        {
            foreach (ToolStripItem item in Items)
            {
                var command = item as ToolStripMenuItem;
                if (command != null && command.HasDropDownItems)
                    command.DropDownDirection = left ? ToolStripDropDownDirection.Left : ToolStripDropDownDirection.Right;
            }
        }

        internal void ResetItems()
        {
            while (Items.Count>0) Items[Items.Count-1].Dispose();
            Style(this);
            // ToolStripDropDownMenu otherwise sizes itself from just the caption,
            // without the custom icon, due date, or submenu arrow.
            MinimumSize = MaximumSize = new Size(Ui.Px(rowWidth),0);
            Padding = DefaultPadding;
        }

        internal static void Style(ToolStripDropDown menu)
        {
            menu.Font = Ui.Pixels(15);
            if (SystemInformation.HighContrast) return;
            menu.Padding = Ui.Spacing(6,6,6,6);
            menu.ForeColor = Ui.Ink;
            menu.BackColor = Ui.Surface;
            menu.Renderer = new MenuRenderer();
            menu.SizeChanged -= RoundCorners;
            menu.SizeChanged += RoundCorners;
        }

        private static void RoundCorners(object sender, EventArgs args)
        {
            var menu = (ToolStripDropDown)sender;
            if (menu.Width<=0 || menu.Height<=0) return;
            using (var path = Ui.Rounded(menu.ClientRectangle,Ui.Px(13)))
                menu.Region = new Region(path);
        }

        private sealed class MenuRenderer : ToolStripProfessionalRenderer
        {
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                e.Graphics.Clear(Ui.Surface);
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float pen = Math.Max(1,Ui.Scale*.8f);
                var box = new RectangleF(pen/2,pen/2,e.ToolStrip.Width-pen,e.ToolStrip.Height-pen);
                Ui.Outline(g,box,Ui.Px(13),Ui.Border,pen);
            }

            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                int inset = Ui.Px(16);
                using (var pen = new Pen(Ui.Blend(Ui.Surface,Ui.Border,.85), Math.Max(1,Ui.Scale*.7f)))
                    e.Graphics.DrawLine(pen,inset,e.Item.Height/2,e.Item.Width-inset,e.Item.Height/2);
            }
        }

        internal void Command(string text, Glyph icon, Action run, string detail = null)
        {
            var item = new Entry(this,text,icon,rowWidth,detail);
            item.Click += delegate { run(); };
            Items.Add(item);
        }

        internal void Group(string text, Glyph icon, ToolStripDropDown children)
        {
            var item = new Entry(this,text,icon,rowWidth,null);
            item.DropDown = children;
            item.Disposed += delegate { children.Dispose(); };
            Items.Add(item);
        }

        internal void Divide()
        {
            Items.Add(new ToolStripSeparator { AutoSize=false, Size=Ui.DeviceSize(rowWidth,9) });
        }

        internal static ToolStripDropDown Activities(CatPose[] poses, Action<CatPose> play)
        {
            var menu = new ToolStripDropDown { LayoutStyle=ToolStripLayoutStyle.Table };
            Style(menu);
            var grid = (TableLayoutSettings)menu.LayoutSettings;
            grid.ColumnCount=3;
            grid.RowCount=(poses.Length+2)/3;
            foreach (var pose in poses)
            {
                var item = new Entry(menu,CatActivities.Name(pose),Glyph.None,82,null) { Tag = pose };
                item.Click += delegate { play(pose); };
                menu.Items.Add(item);
            }
            return menu;
        }

        private sealed class Entry : ToolStripMenuItem
        {
            private readonly Glyph symbol;
            private readonly string detail;
            private readonly Motion hover;

            internal Entry(ToolStripDropDown owner, string text, Glyph icon, int width, string detail) : base(text)
            {
                symbol = icon;
                this.detail = detail;
                hover = new Motion(owner,0,delegate { if (!IsDisposed) Invalidate(); });
                if (detail != null)
                {
                    ToolTipText = text + "  ·  " + detail;
                    AccessibleDescription = detail;
                }
                AutoSize = false;
                Margin = Padding.Empty;
                Size = Ui.DeviceSize(width,icon==Glyph.None ? 74 : 38);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                if (SystemInformation.HighContrast) { base.OnPaint(e); return; }
                var g = e.Graphics;
                var state = g.Save();
                var size = Ui.BeginDraw(g,Size);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                int pad = symbol==Glyph.None ? 0 : 6;
                bool active = Enabled && (Selected || Pressed || (HasDropDownItems && DropDown.Visible));
                hover.To(active ? 1 : 0,115);
                float amount = hover.Value;
                Color accent = symbol==Glyph.Power ? Ui.Red : Ui.Accent;
                Color ink = Enabled ? Ui.Blend(Ui.Ink,accent,amount) : Ui.Dim;
                if (amount>0)
                {
                    var tone = symbol==Glyph.Power ? Ui.Blend(Ui.Surface,Ui.Red,.12) : Ui.Highlight;
                    Ui.Fill(g,new RectangleF(pad,1,size.Width-2*pad,size.Height-2),8,Ui.Blend(Ui.Surface,tone,amount));
                }
                if (symbol==Glyph.None)
                {
                    if (Image!=null)
                        g.DrawImage(Image,new Rectangle((size.Width-44)/2,4-(int)(2*amount),44,44));
                    Ui.DrawText(g,Text,Ui.Pixels(14),ink,new Rectangle(1,47,size.Width-2,22),TextFormatFlags.HorizontalCenter);
                }
                else
                {
                    Color icon = symbol==Glyph.Paw ? Ui.Orange : symbol==Glyph.Add ? Ui.Accent : Ui.Muted;
                    Ui.Icon(g,symbol,pad+11,(size.Height-18)/2,18,Ui.Blend(icon,accent,amount));
                    int end = size.Width-pad-12;
                    if (HasDropDownItems)
                    {
                        bool left = DropDownDirection==ToolStripDropDownDirection.Left;
                        Ui.Icon(g,left ? Glyph.Back : Glyph.Next,end-14+amount*(left ? -2 : 2),
                            (size.Height-14)/2,14,Ui.Blend(Ui.Dim,accent,amount));
                        end -= 19;
                    }
                    if (detail!=null)
                    {
                        Ui.DrawText(g,detail,Ui.Typeface(TextRole.Auxiliary),Ui.Muted,
                            new Rectangle(end-83,0,83,size.Height),TextFormatFlags.Right);
                        end -= 91;
                    }
                    Ui.DrawText(g,Text,Font,ink,new Rectangle(pad+40,0,end-pad-40,size.Height));
                }
                g.Restore(state);
            }
        }
    }
}
