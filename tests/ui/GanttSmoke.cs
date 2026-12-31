using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace nondara
{
    internal static class GanttSmoke
    {
        [STAThread]
        public static int Main(string[] args)
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (LedgerPaint.Main() != 0) return 1;
            var screen = Screen.AllScreens.FirstOrDefault(s => !s.Primary && s.DeviceName.EndsWith("DISPLAY2"))
                ?? Screen.AllScreens.FirstOrDefault(s => !s.Primary) ?? Screen.PrimaryScreen;
            Console.WriteLine("Preview display: "+screen.DeviceName);
            Environment.SetEnvironmentVariable("NONDARA_UI_PREVIEWS", args[0]);
            var root = Path.Combine(Path.GetTempPath(),"nondara-gantt-"+Guid.NewGuid().ToString("N"));
            try
            {
                var store = new Store(root);
                var day = DateTime.Today;
                store.Change(data =>
                {
                    data.Theme = "light";
                    data.InterfaceZoom = 100;
                    data.AutoBackup = false;
                    Action<string,string,int,double,double> add = (title,category,level,start,end) =>
                        data.Tasks.Add(new TaskItem { Title=title, Category=category, Priority=level, Desktop=false,
                            StartUtc=day.AddHours(start).ToUniversalTime(), DueUtc=day.AddHours(end).ToUniversalTime() });
                    add("整理用户访谈","工作",2,-115,-27);
                    data.Tasks.Last().CompletedUtc = day.AddHours(-30).ToUniversalTime();
                    add("确认画册印刷样稿","设计",0,-85,-15);
                    add("绘制城市漫步地图","设计",1,-59,107);
                    add("制作展览邀请函","设计",2,-30,39);
                    add("与场地方对接","工作",3,9,10);
                    add("准备布展材料","工作",1,30,111);
                    add("校对导览手册","工作",3,53,126);
                    add("开幕日","工作",0,154,154);
                    add("整理活动照片","个人",4,157,203);
                    add("已移入回收站","工作",4,300,350);
                    data.Tasks.Last().DeletedUtc=DateTime.UtcNow;
                });
                using (var activation = new EventWaitHandle(false, EventResetMode.AutoReset))
                using (var window = new MainWindow(store,activation,true,true))
                {
                    var work = screen.WorkingArea;
                    window.SkipStartup = true;
                    window.StartPosition = FormStartPosition.Manual;
                    window.Bounds = new Rectangle(work.Left+36, work.Top+40, Math.Min(1360,work.Width-60), Math.Min(900,work.Height-60));
                    Exception failure = null;
                    window.Shown += delegate
                    {
                        window.BeginInvoke(new Action(delegate
                        {
                            try
                            {
                                UiSmoke.CheckEmptyNotices(window,store,screen);
                                UiSmoke.CheckGantt(window,store,screen);
                                UiSmoke.CheckAppearance(window,store,screen);
                                UiSmoke.CheckLedger(window,store,screen);
                            }
                            catch(Exception ex) { failure = ex; }
                            finally { window.ExitImmediately(); }
                        }));
                    };
                    Application.Run(window);
                    if (failure!=null) throw failure;
                }
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
            finally { if (Directory.Exists(root)) Directory.Delete(root,true); }
        }
    }

    internal static partial class UiSmoke
    {
        [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SendMessageW")]
        private static extern IntPtr SendGanttMouse(IntPtr handle, int message, IntPtr buttons, IntPtr position);

        private static IList<TaskItem> GanttRows(GanttBoard board)
        {
            return (IList<TaskItem>)typeof(GanttBoard).GetField("items", BindingFlags.Instance|BindingFlags.NonPublic).GetValue(board);
        }

        internal static void CheckGantt(MainWindow window, Store store, Screen screen)
        {
            Check(screen.WorkingArea.Contains(window.Bounds),"test window must stay on the selected display");
            FindButton(window,"全部任务").PerformClick();
            Func<ViewSwitch> views = () => Children(window).OfType<ViewSwitch>().Single(c=>c.AccessibleName=="任务视图");
            views().Choose(2);
            Func<GanttBoard> board = () => Children(window).OfType<GanttBoard>().Single();
            Func<ViewSwitch> zoom = () => Children(window).OfType<ViewSwitch>().Single(c=>c.AccessibleName=="甘特图时间范围");
            Func<ComboBox> state = () => Children(window).OfType<ComboBox>().Single(c => c.AccessibleName=="甘特图状态");
            Func<ComboBox> group = () => Children(window).OfType<ComboBox>().Single(c => c.AccessibleName=="甘特图分类");
            Func<TextBox> search = () => Children(window).OfType<TextBox>().Single(c => c.AccessibleName=="搜索任务");
            Check(GanttRows(board()).Count==8 && board().Range.Days==13,"default fit excludes trash and archive");
            Capture(window,"gantt");
            state().SelectedIndex=1;
            Check(GanttRows(board()).Count==9,"all includes archive only");
            WithDialog<TaskViewer>(()=>ClickAt(board(),Ui.Px(91),Ui.Px(92)),viewer=>
                Check(viewer.Text=="归档详情" && !Children(viewer).Any(c=>c.Text=="保存修改"),"archive read only"));
            group().SelectedItem="设计";
            Check(GanttRows(board()).Count==3,"category filter");
            Call(window,"ShowSearch");
            search().Text="邀请函";
            Check(GanttRows(board()).Single().Title=="制作展览邀请函","search in timeline");
            search().Text="无结果";
            Check(GanttRows(board()).Count==0,"no matching results");
            Capture(window,"gantt-empty");
            search().Clear();
            group().SelectedIndex=0;
            state().SelectedIndex=0;
            zoom().Choose(1);
            var first=board().Range.First;
            FindButton(window,"下一时段").PerformClick();
            Check(board().Range.First==first.AddDays(7),"move one week");
            FindButton(window,"今天").PerformClick();
            Check(board().Range.First==Course.Monday(DateTime.Today),"today");
            Capture(window,"gantt-week");
            zoom().Choose(2);
            window.Size=window.MinimumSize;
            Capture(window,"gantt-month");
            Check(board().Range.Days==DateTime.DaysInMonth(DateTime.Today.Year,DateTime.Today.Month),"month range");
            Call(board(),"OnMouseClick",new MouseEventArgs(MouseButtons.Left,1,board().Width/2,Ui.Px(26),0));
            Check(board().Range.Days==1,"drill down on date header");
            FindButton(window,"今天").PerformClick();
            Capture(window,"gantt-day");
            Console.WriteLine("PASS fit, scopes, paging, archive, filters, Ctrl+F and day drilldown");
            zoom().Choose(3);
            Call(window,"SetTheme","dark");
            window.Size=new Size(Math.Min(1450,screen.WorkingArea.Width-55),Math.Min(960,screen.WorkingArea.Height-60));
            Capture(window,"gantt-dark");
            var original=store.Data.Tasks.Single(t=>t.Title=="绘制城市漫步地图");
            var chart=board();
            var bar = (RectangleF)typeof(GanttBoard).GetMethod("Bar",BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(chart,new object[]{original,GanttRows(chart).IndexOf(original)});
            int x = Ui.Px((int)(bar.Left+bar.Width/2)), y = Ui.Px((int)(bar.Top+bar.Height/2));
            int delta = Ui.Px(58);
            Action<int> drag = start=>
            {
                var from = new IntPtr((y<<16)|start);
                var to = new IntPtr((y<<16)|(start+delta));
                SendGanttMouse(chart.Handle,0x201,new IntPtr(1),from);
                SendGanttMouse(chart.Handle,0x200,new IntPtr(1),to);
                SendGanttMouse(chart.Handle,0x202,IntPtr.Zero,to);
            };
            var before=store.Data.Tasks.Select(t=>t.Clone()).ToArray();
            Check(!Children(window).Any(c=>c.Text=="新建任务"),"no create button on timeline");
            using (var guard = new System.Windows.Forms.Timer { Interval=60 })
            {
                bool unexpected=false;
                guard.Tick+=delegate {
                    foreach (var form in Application.OpenForms.Cast<Form>().Where(f=>f!=window && f.Modal).ToArray())
                    {
                        unexpected=true;
                        form.Close();
                    }
                };
                guard.Start();
                foreach (var start in new[] {x,Ui.Px((int)bar.Left+3),Ui.Px((int)bar.Right-3)})
                {
                    Call(chart,"OnMouseMove",new MouseEventArgs(MouseButtons.None,0,start,y,0));
                    Check(chart.Cursor==Cursors.Hand,"no resize or move cursors");
                    drag(start);
                    Check(!chart.Tracking,"drag releases mouse capture");
                }
                Call(chart,"OnMouseDown",new MouseEventArgs(MouseButtons.Left,1,x,y,0));
                Call(chart,"OnMouseMove",new MouseEventArgs(MouseButtons.Left,0,x+delta,y,0));
                Call(chart,"OnKeyDown",new KeyEventArgs(Keys.Escape));
                Call(chart,"OnMouseUp",new MouseEventArgs(MouseButtons.Left,1,x,y,0));
                var key=new KeyEventArgs(Keys.Control|Keys.N);
                Call(window,"OnKeyDown",key);
                guard.Stop();
                Check(!unexpected && key.SuppressKeyPress,"drag, escape and Ctrl+N do not open an editor or a viewer");
            }
            Action<Form> inspect=dialog=>
            {
                var opened=dialog as TaskViewer;
                Check(opened!=null && opened.Text=="任务预览","opens the read-only viewer");
                Check(Children(opened).Any(c=>c.Text==original.Title),"viewer shows the selected task");
                Check(!Children(opened).Any(c=>c is TextBoxBase || c is ComboBox || c is DateField ||
                    (c is Button && c.Text!="关闭")),"viewer has no task controls");
            };
            WithDialog<Form>(()=>
            {
                var at=new IntPtr((y<<16)|x);
                SendGanttMouse(chart.Handle,0x201,new IntPtr(1),at);
                SendGanttMouse(chart.Handle,0x202,IntPtr.Zero,at);
            },inspect,window);
            WithDialog<Form>(()=>ClickAt(chart,Ui.Px(90),y),inspect,window);
            WithDialog<Form>(()=>Call(chart,"OnKeyDown",new KeyEventArgs(Keys.Enter)),dialog=>
            {
                inspect(dialog);
                Capture(dialog,"gantt-preview");
            },window);
            Check(before.Length==store.Data.Tasks.Count && before.All(t=>store.Data.Tasks.Single(k=>k.Id==t.Id).Matches(t)),
                "previewing leaves all tasks unchanged");
            Console.WriteLine("PASS timeline is read-only for clicks, Enter, Ctrl+N and all drag positions");
            store.Change(data=>
            {
                data.InterfaceZoom=175;
                for(int i=0;i<46;i++) data.Tasks.Add(new TaskItem{Title="长任务名称与滚动检查 "+i,
                    StartUtc=DateTime.UtcNow.AddDays(i),DueUtc=DateTime.UtcNow.AddDays(i+5)});
            });
            window.Bounds=Rectangle.Inflate(screen.WorkingArea,-42,-42);
            Call(window,"Render");
            Call(board(),"OnMouseWheel",new MouseEventArgs(MouseButtons.None,0,0,0,-120));
            Check(board().Offset>0,"wheel scroll");
            var offset=board().Offset;
            Call(window,"Render");
            Check(board().Offset==offset,"scroll survives refresh");
            Capture(window,"gantt-large");
            Call(board(),"OnKeyDown",new KeyEventArgs(Keys.End));
            Check(board().Offset>offset,"keyboard scroll to end");
            Console.WriteLine("PASS enlarged view and scrolling at "+Ui.Zoom+"% on "+screen.DeviceName);
            views().Choose(0);
            WithEditor(()=>Call(window,"OpenTask",original.Id),editor=>
            {
                Check(NameInput(editor).Text==original.Title,"task list still opens the editor");
                editor.CancelButton.PerformClick();
            });
            Console.WriteLine("PASS task editor remains available outside the timeline");
        }
    }
}
