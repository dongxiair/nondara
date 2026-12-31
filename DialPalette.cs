using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace nondara
{
    // Picking changes only the editor's draft. The surrounding dialog owns Apply.
    internal sealed class DialPaletteButton : MotionButton
    {
        private readonly Func<string> read;
        private readonly Action<string> write;
        private readonly ToolStripDropDown popup;
        private readonly ColorPlane plane;
        private static readonly Color[] Hues = { Color.Red,Color.Yellow,Color.Lime,Color.Cyan,
            Color.Blue,Color.Magenta,Color.Red };

        internal DialPaletteButton(string name,Func<string> read,Action<string> write)
        {
            this.read=read;
            this.write=write;
            AccessibleName=name;
            popup=new ToolStripDropDown();
            QuickMenu.Style(popup);
            plane=new ColorPlane(write);
            popup.Items.Add(new ToolStripControlHost(plane) { Margin=Padding.Empty,Padding=Padding.Empty });
            popup.Opened+=delegate { plane.Focus(); };
            popup.Closed+=delegate(object sender,ToolStripDropDownClosedEventArgs e)
            {
                if (e.CloseReason==ToolStripDropDownCloseReason.Keyboard && !plane.Accepted) this.write(plane.Original);
            };
        }

        internal static string Hex(Color color)
        {
            return String.Format("#{0:X2}{1:X2}{2:X2}",color.R,color.G,color.B);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            plane.Start(read());
            popup.Show(this,new Point(Width,Height+Ui.Px(4)),ToolStripDropDownDirection.BelowLeft);
        }

        protected override void PaintFace(Graphics g,RectangleF bounds,Size area)
        {
            var r=RectangleF.Inflate(bounds,-3,-3);
            using (var wheel=new LinearGradientBrush(r,Color.White,Color.White,52f))
            {
                wheel.InterpolationColors=new ColorBlend {
                    Colors=new[]{Ui.Hex("#FFCC50"),Ui.Hex("#EA547F"),Ui.Hex("#8055DE"),Ui.Hex("#33CAF1")},
                    Positions=new[]{0,.34f,.66f,1}
                };
                g.FillEllipse(wheel,r);
            }
            using(var pen=new Pen(Color.FromArgb(65+(int)(125*Hover.Value),Ui.Muted),1))
                g.DrawEllipse(pen,r);
            Ui.Icon(g,Glyph.Add,(area.Width-15)/2f,(area.Height-15)/2f,15,Color.White);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && popup!=null) popup.Dispose();
            base.Dispose(disposing);
        }

        internal sealed class ColorPlane : Control
        {
            private static readonly RectangleF Square = new RectangleF(6,6,206,130);
            private static readonly RectangleF Bar = new RectangleF(6,150,206,14);
            private readonly Action<string> write;
            private float hue, saturation, value;
            private bool onBar;
            internal string Original;
            internal bool Accepted;

            internal ColorPlane(Action<string> change)
            {
                write=change;
                DoubleBuffered=TabStop=true;
                AccessibleName="色相与明暗";
                Cursor=Cursors.Cross;
                Size=Ui.DeviceSize(218,171);
            }

            internal void Start(string code)
            {
                Original=code;
                Accepted=false;
                Color c=code=="" ? WidgetFace.DefaultInk(Ui.IsLight) : Ui.Hex(code);
                hue=c.GetHue()/60;
                int max=Math.Max(c.R,Math.Max(c.G,c.B));
                value=max/255f;
                saturation=max==0 ? 0 : 1-Math.Min(c.R,Math.Min(c.G,c.B))/(float)max;
                Invalidate();
            }

            private Color HueColor()
            {
                int i=Math.Min(5,(int)hue);
                return Ui.Blend(Hues[i],Hues[i+1],hue-i);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g=e.Graphics;
                g.Clear(Ui.Surface);
                Ui.BeginDraw(g,ClientSize);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                using(var color=new LinearGradientBrush(Square,Color.White,HueColor(),0f))
                using(var shade=new LinearGradientBrush(Square,Color.FromArgb(0,Color.Black),Color.Black,90))
                using(var field=Ui.Rounded(Square,7))
                {
                    g.FillPath(color,field);
                    g.FillPath(shade,field);
                }
                using(var spectrum=new LinearGradientBrush(Bar,Color.Red,Color.Red,0f))
                using(var track=Ui.Rounded(Bar,7))
                {
                    spectrum.InterpolationColors=new ColorBlend {
                        Colors=Hues,Positions=new[]{0f,1/6f,2/6f,.5f,4/6f,5/6f,1f}
                    };
                    g.FillPath(spectrum,track);
                }
                Marker(g,Square.X+Square.Width*saturation,Square.Bottom-Square.Height*value);
                Marker(g,Bar.X+Bar.Width*hue/6,Bar.Top+Bar.Height/2);
            }

            private static void Marker(Graphics g,float x,float y)
            {
                using(var rim=new Pen(Color.FromArgb(160,Color.Black),3.7f))
                using(var white=new Pen(Color.White,2))
                {
                    g.DrawEllipse(rim,x-5,y-5,10,10);
                    g.DrawEllipse(white,x-5,y-5,10,10);
                }
            }

            private void Pick(Point point)
            {
                float x=Math.Min(1,Math.Max(0,(point.X/Ui.Scale-Square.Left)/Square.Width));
                if (onBar) hue=6*x;
                else
                {
                    saturation=x;
                    value=Math.Min(1,Math.Max(0,(Square.Bottom-point.Y/Ui.Scale)/Square.Height));
                }
                Publish();
            }

            private void Publish()
            {
                var color=Ui.Blend(Color.Black,Ui.Blend(Color.White,HueColor(),saturation),value);
                AccessibleDescription=Hex(color);
                write(AccessibleDescription);
                Invalidate();
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (e.Button!=MouseButtons.Left) return;
                Capture=true;
                onBar=e.Y/Ui.Scale>(Bar.Top+Square.Bottom)/2;
                Pick(e.Location);
            }
            protected override void OnMouseMove(MouseEventArgs e) { if (Capture) Pick(e.Location); }
            protected override void OnMouseUp(MouseEventArgs e) { Capture=false; }

            protected override bool ProcessCmdKey(ref Message msg,Keys key)
            {
                switch(key)
                {
                    case Keys.Left: saturation=Math.Max(0,saturation-.01f); break;
                    case Keys.Right: saturation=Math.Min(1,saturation+.01f); break;
                    case Keys.Up: value=Math.Min(1,value+.01f); break;
                    case Keys.Down: value=Math.Max(0,value-.01f); break;
                    case Keys.PageDown: hue=(hue+.05f)%6; break;
                    case Keys.PageUp: hue=(hue+5.95f)%6; break;
                    case Keys.Escape: case Keys.Enter:
                        Accepted=key==Keys.Enter;
                        ((ToolStripDropDown)Parent).Close(ToolStripDropDownCloseReason.Keyboard);
                        return true;
                    default: return base.ProcessCmdKey(ref msg,key);
                }
                Publish();
                return true;
            }
        }
    }
}
