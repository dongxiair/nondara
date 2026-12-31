using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace nondara
{
    // Render the app's controls in isolation, with no desktop recording or input injection.
    internal static class ControlPreview
    {
        private static void Send(Control c,string method,EventArgs args)
        {
            c.GetType().GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(c,new object[] {args});
        }

        private static void Hover(Control c,bool enter)
        {
            Send(c,enter ? "OnMouseEnter" : "OnMouseLeave",EventArgs.Empty);
        }

        private static void Touch(Control c,bool down)
        {
            Send(c,down ? "OnMouseDown" : "OnMouseUp",new MouseEventArgs(MouseButtons.Left,1,c.Width/2,c.Height/2,0));
        }

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Directory.CreateDirectory(args[0]);
            Ui.Zoom = 125;
            Ui.SetLight(false);
            using (var host = new Form { ShowInTaskbar=false, Opacity=0, BackColor=Ui.Back,
                StartPosition=FormStartPosition.Manual,Location=new Point(-20000,-20000),
                AutoScaleMode=AutoScaleMode.None, ClientSize=Ui.DeviceSize(584,270) })
            {
                var views = new ViewSwitch("课程视图",new[] {"周课表","课程清单"},0,delegate {});
                Ui.Place(host,views,20,16,202,42);
                var settings = new ActionButton("课表设置",ButtonStyle.Normal,Glyph.Settings);
                Ui.Place(host,settings,302,16,124,42);
                var add = new ActionButton("添加课程",ButtonStyle.Primary,Glyph.Add);
                Ui.Place(host,add,436,16,126,42);
                var notify = new SwitchBox("课前提醒",false);
                Ui.Place(host,notify,21,71,145,36);
                Ui.Place(host,Ui.Text("星期",9,Ui.Muted),302,71,70,36);
                var choice = (ChoiceBox)Ui.Select(new[] {"星期一","星期二","星期三","星期四","星期五"},0);
                Ui.Place(host,choice,382,71,180,38);
                Ui.Place(host,Ui.Text("教学周",10,Ui.Ink,true),21,118,130,36);
                var shortcuts = new ActionButton[4];
                string[] modes = {"全选","清空","单周","双周"};
                for (int i=0;i<4;i++)
                {
                    shortcuts[i] = new ActionButton(modes[i],ButtonStyle.Link);
                    Ui.Place(host,shortcuts[i],302+66*i,118,62,34);
                }
                var weeks = new WeekChoice[16];
                for (int i=0;i<16;i++)
                {
                    weeks[i] = new WeekChoice(i+1) { Chosen=true };
                    Ui.Place(host,weeks[i],20+(i%8)*68,163+i/8*44,65,38);
                }
                host.Show();
                Application.DoEvents();
                var frames = new Bitmap[141];
                try
                {
                    for (int n=0;n<frames.Length;n++)
                    {
                        switch (n)
                        {
                            case 1: Hover(add,true); break;
                            case 6: Touch(add,true); break;
                            case 8: Touch(add,false); break;
                            case 11: Hover(add,false); Hover(settings,true); break;
                            case 17: Hover(settings,false); views.Choose(1); break;
                            case 24: Hover(notify,true); break;
                            case 27: Touch(notify,true); break;
                            case 29: Touch(notify,false); notify.Checked = true; break;
                            case 34: Hover(notify,false); Hover(choice,true); break;
                            case 38: Send(choice,"OnDropDown",EventArgs.Empty); break;
                            case 52: choice.SelectedIndex=2; Send(choice,"OnDropDownClosed",EventArgs.Empty); break;
                            case 59: Hover(choice,false); Hover(shortcuts[2],true); break;
                            case 63: Touch(shortcuts[2],true); break;
                            case 65: Touch(shortcuts[2],false); WeekChoice.Batch(weeks,2); break;
                            case 72: Hover(shortcuts[2],false); Hover(shortcuts[3],true); break;
                            case 76: Touch(shortcuts[3],true); break;
                            case 78: Touch(shortcuts[3],false); WeekChoice.Batch(weeks,3); break;
                            case 85: Hover(shortcuts[3],false); Hover(weeks[4],true); break;
                            case 89: Touch(weeks[4],true); break;
                            case 91: Touch(weeks[4],false); weeks[4].Chosen = true; break;
                            case 97: Hover(weeks[4],false); Hover(shortcuts[0],true); break;
                            case 100: Touch(shortcuts[0],true); break;
                            case 102: Touch(shortcuts[0],false); WeekChoice.Batch(weeks,0); break;
                            case 108: Hover(shortcuts[0],false); break;
                            case 112: choice.SelectedIndex = 0; break;
                            case 119: notify.Checked = false; break;
                            case 125: views.Choose(0); break;
                        }
                        Application.DoEvents();
                        var frame = frames[n] = new Bitmap(host.ClientSize.Width,host.ClientSize.Height);
                        using (var g = Graphics.FromImage(frame)) g.Clear(Ui.Back);
                        foreach (Control c in host.Controls) c.DrawToBitmap(frame,c.Bounds);
                        if (n>=38 && n<52)
                        {
                            // Popup rows are separate native windows. Sample their actual owner draw method.
                            using (var g = Graphics.FromImage(frame))
                            {
                                for (int i=0;i<choice.Items.Count;i++)
                                {
                                    var row = new Rectangle(choice.Left,choice.Bottom+i*choice.ItemHeight,choice.Width,choice.ItemHeight);
                                    var state = i==Math.Min(2,(n-38)/4) ? DrawItemState.Selected : DrawItemState.None;
                                    Send(choice,"OnDrawItem",new DrawItemEventArgs(g,choice.Font,row,i,state));
                                }
                            }
                        }
                        if (n==48 || n==86) frame.Save(Path.Combine(args[0],"sample-"+n+".png"),ImageFormat.Png);
                        Thread.Sleep(45);
                    }
                    host.Hide();
                    BrandPreview.Sequence(Path.Combine(args[0],"control-motion.gif"),frames[0].Width,frames[0].Height,
                        frames.Length-1,7000,10,(g,n) => g.DrawImageUnscaled(frames[n],0,0));
                }
                finally { foreach (var frame in frames) if (frame!=null) frame.Dispose(); }
            }
        }
    }
}
