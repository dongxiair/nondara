using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace nondara
{
    internal static partial class UiSmoke
    {
        private static TextBox Field(Control host,string label)
        {
            return Children(host).OfType<TextBox>().Single(t=>t.AccessibleName==label);
        }

        // WM_PAINT can be sent synchronously by a WinForms control, even under
        // SuspendLayout. A screenshot taken after the click cannot detect it.
        private sealed class PaintProbe : NativeWindow
        {
            internal int Paints;
            protected override void WndProc(ref Message message)
            {
                if (message.Msg == 0x000F) Paints++;
                base.WndProc(ref message);
            }
        }

        private static void OpenArchive(MainWindow window, Control main)
        {
            var probe=new PaintProbe();
            ControlEventHandler attach = (sender,e) =>
            {
                if (e.Control.Name == "RemoveArchived") probe.AssignHandle(e.Control.Handle);
            };
            main.ControlAdded+=attach;
            try
            {
                FindButton(window,"归档").PerformClick();
                var button=FindButton(window,"删除选中归档");
                Check(probe.Handle==button.Handle,"archive bulk action paint probe attached");
                int early=probe.Paints;
                main.Refresh();
                Console.WriteLine("Archive button paints before page ready: "+early+", total: "+probe.Paints);
                Check(probe.Paints>early,"archive bulk action visible with completed page");
                Check(early==0,"archive bulk action painted before page was ready");
                Check(!button.Enabled,"bulk action disabled until selection");
            }
            finally
            {
                main.ControlAdded-=attach;
                if (probe.Handle!=IntPtr.Zero) probe.ReleaseHandle();
            }
        }

        private static void CheckNotebooks(Store store)
        {
            var day=DateTime.Today;
            store.Change(d=>
            {
                d.InterfaceZoom=100;
                d.Theme="light";
                d.Journal.Add(new JournalEntry {Date=day.AddDays(-3),Title="图书馆的下午",Body="写完了读书笔记。"});
                d.Journal.Add(new JournalEntry {Date=day.AddDays(-1),Title="冬日散步",Body="沿河边走了很久。"});
                for (int i=0;i<4;i++)
                    d.Tasks.Add(new TaskItem { Title=new[]{"整理讲义","交读书报告","校对刷样","换灯泡"}[i],
                        Category=i<2?"学习":i==2?"工作":"", StartUtc=DateTime.UtcNow.AddDays(-3), DueUtc=DateTime.UtcNow,
                        CompletedUtc=DateTime.UtcNow.AddHours(-i), Priority=i, Notes="保留归档内容" });
                d.Tasks.Add(new TaskItem{Title="借书",Category="学习",StartUtc=DateTime.UtcNow,DueUtc=DateTime.UtcNow.AddDays(2)});
            });
            var snapshot=store.Data.Tasks.Select(t=>t.Clone()).ToArray();
            using(var activation=new EventWaitHandle(false,EventResetMode.AutoReset))
            using(var window=new MainWindow(store,activation,true,true))
            {
                window.SkipStartup=true;
                window.ShowInTaskbar=false;
                window.Opacity=0;
                window.ClientSize=new Size(1160,750);
                window.Show();
                Application.DoEvents();
                Check(!Children(window).OfType<Button>().Any(b=>b.Text=="甘特图"),"no separate Gantt navigation");
                FindButton(window,"日记").PerformClick();
                WithDialog<SimpleDialog>(()=>FindButton(window,"写日记").PerformClick(),d=>
                {
                    d.AcceptButton.PerformClick();
                    Check(d.DialogResult==DialogResult.None,"reject empty entry");
                    Field(d,"标题（选填）").Text="山间的第一场雪";
                    Field(d,"日记正文").Text="清晨推开窗，远处的山已经白了。\r\n\r\n回来的路上，绕到旧书店挑了两本书，打算在下次旅行前读完。";
                    Capture(d,"journal-editor");
                    d.AcceptButton.PerformClick();
                });
                Check(store.Data.Journal.Count==3,"new journal saved");
                var id=store.Data.Journal.Last().Id;
                WithDialog<SimpleDialog>(()=>FindButton(window,"编辑日记").PerformClick(),d=>
                {
                    var body=Field(d,"日记正文");
                    body.AppendText("\r\n\r\n今晚想早点休息。");
                    Call(d,"OnKeyDown",new KeyEventArgs(Keys.Control|Keys.S));
                });
                Check(new Store(store.DirectoryPath).Data.Journal.Last().Body.EndsWith("早点休息。"),"Ctrl+S persists edit");
                Capture(window,"journal");
                Check(Field(window,"日记正文").ScrollBars==ScrollBars.None,"short entry has no idle scrollbar");
                WithDialog<SimpleDialog>(()=>FindButton(window,"编辑日记").PerformClick(),d=>
                {
                    var edit=Field(d,"日记正文");
                    string savedBody=edit.Text;
                    try
                    {
                        edit.AppendText("暂不保存");
                        var e=new FormClosingEventArgs(CloseReason.UserClosing,false);
                        WithDialog<AppPrompt>(()=>Call(d,"OnFormClosing",e),prompt=>prompt.CancelButton.PerformClick());
                        Check(e.Cancel && edit.Text.EndsWith("暂不保存"),"declining discard keeps the draft");
                        e=new FormClosingEventArgs(CloseReason.UserClosing,false);
                        WithDialog<AppPrompt>(()=>Call(d,"OnFormClosing",e),prompt=>FindButton(prompt,"放弃修改").PerformClick());
                        Check(!e.Cancel,"explicitly discarding edits closes the editor");
                    }
                    finally { edit.Text=savedBody; d.CancelButton.PerformClick(); }
                });
                Check(!store.Data.Journal.Last().Body.Contains("暂不保存"),"confirmed discard leaves original unchanged");
                var search=Field(window,"搜索日记");
                search.Focus();
                search.Text="河边";
                Check(Children(window).OfType<NotebookLink>().Count()==1 && Field(window,"日记正文").Text.Contains("河边"),"journal full text search");
                search.Clear();
                WithDialog<SimpleDialog>(()=>FindButton(window,"按日期查找日记").PerformClick(),d=>d.AcceptButton.PerformClick());
                Check(Children(window).OfType<NotebookLink>().Single().Key==id,"day filter");
                WithDialog<AppPrompt>(()=>FindButton(window,"删除日记").PerformClick(),d=>FindButton(d,"删除").PerformClick());
                Check(store.Data.Journal.Count==2,"delete selected entry");
                FindButton(window,"清除日期筛选").PerformClick();
                Console.WriteLine("PASS journal create, multiline editing, search, date, delete and restart");

                Check(!Children(window).OfType<Button>().Any(b=>b.Text=="任务清单"),"retired checklist navigation removed");
                window.Size=window.MinimumSize;
                Call(window,"SetTheme","dark");

                FindButton(window,"全部任务").PerformClick();
                Func<ViewSwitch> tasks=()=>Children(window).OfType<ViewSwitch>().Single(s=>s.AccessibleName=="任务视图");
                var input=Field(window,"搜索任务");
                input.Focus();
                input.Text="借书";
                var viewSwitch=tasks();
                viewSwitch.Choose(2);
                Check(tasks()==viewSwitch && tasks().Selected==2,"task tabs keep their selected position");
                Check(Children(window).OfType<GanttBoard>().Count()==1 && !Children(window).OfType<TaskRow>().Any(),"Gantt replaces editable rows");
                Check(!Children(window).Any(c=>c.Text=="新建任务" || c.Text=="批量编辑"),"Gantt has no edit commands");
                Capture(window,"gantt-compact");
                tasks().Choose(1);
                Check(Children(window).OfType<TaskRow>().Count()==1 && Field(window,"搜索任务").Text=="借书","search survives view switch");
                tasks().Choose(0);
                OpenArchive(window,tasks().Parent);
                Check(Children(window).OfType<Label>().Count(c=>(c.AccessibleName??"").StartsWith("归档分组 "))==3,"archive groups include uncategorized");
                var filter=Children(window).OfType<ComboBox>().Single(c=>c.AccessibleName=="归档分类");
                filter.SelectedItem="学习";
                Check(Children(window).OfType<TaskRow>().Count()==2,"archive category filter");
                WithDialog<AppPrompt>(()=>FindButton(window,"删除归档 整理讲义").PerformClick(),d=>d.CancelButton.PerformClick());
                Check(!store.Data.Tasks[0].DeletedUtc.HasValue,"archive cancel");
                WithDialog<AppPrompt>(()=>FindButton(window,"删除归档 整理讲义").PerformClick(),d=>FindButton(d,"移至回收站").PerformClick());
                Check(store.Data.Tasks[0].DeletedUtc.HasValue,"archive single trash");
                FindButton(window,"回收站").PerformClick();
                FindButton(window,"恢复归档 整理讲义").PerformClick();
                OpenArchive(window,FindButton(window,"批量恢复").Parent);
                foreach(var row in Children(window).OfType<TaskRow>()) ClickAt(row,Ui.Px(22),row.Height/2);
                Check(FindButton(window,"删除选中归档").Enabled,"bulk delete enabled after selection");
                WithDialog<AppPrompt>(()=>FindButton(window,"删除选中归档").PerformClick(),d=>FindButton(d,"移至回收站").PerformClick());
                Check(store.Data.Tasks.Count(t=>t.DeletedUtc.HasValue)==2,"archive bulk trash");
                FindButton(window,"回收站").PerformClick();
                foreach(var row in Children(window).OfType<TaskRow>()) ClickAt(row,Ui.Px(22),row.Height/2);
                FindButton(window,"批量恢复").PerformClick();
                FindButton(window,"归档").PerformClick();
                window.ClientSize=new Size(1160,750);
                Call(window,"SetTheme","light");
                Capture(window,"archive-groups");
                var saved=new Store(store.DirectoryPath).Data;
                Check(saved.Tasks.Count==snapshot.Length && snapshot.All(t=>saved.Tasks.Single(x=>x.Id==t.Id).Matches(t)),"archive restore exact, no unrelated task changes");
                Console.WriteLine("PASS task views, archive groups, single and bulk soft delete, cancel and exact restore");
                CheckLongNotebooks(window,store);
                window.ExitImmediately();
            }
        }

        private static void CheckLongNotebooks(MainWindow window,Store store)
        {
            store.Change(data=>
            {
                data.InterfaceZoom=175;
                data.Journal.Add(new JournalEntry {Date=DateTime.Today,Title="长篇日记",
                    Body=String.Concat(Enumerable.Repeat("整理这周的阅读记录。\r\n",185))});
                for(int i=0;i<82;i++)
                {
                    data.Tasks.Add(new TaskItem {Title="完成记录 "+i,Category="项目",CompletedUtc=DateTime.UtcNow.AddMinutes(-i)});
                }
            });
            window.Bounds=Rectangle.Inflate(Screen.PrimaryScreen.WorkingArea,-45,-45);
            FindButton(window,"日记").PerformClick();
            Children(window).OfType<NotebookLink>().Single(l=>l.Text=="长篇日记").PerformClick();
            var body=Field(window,"日记正文");
            Check(body.ScrollBars==ScrollBars.Vertical,"long entry can scroll");
            CheckFullyVisible(body,window);
            CheckFullyVisible(FindButton(window,"写日记"),window);
            OpenArchive(window,FindButton(window,"写日记").Parent);
            FindButton(window,"载入更多任务").PerformClick();
            var rows=Children(window).OfType<TaskRow>().ToArray();
            Check(rows.Length==86,"all archive rows loaded");
            var flow=(FlowLayoutPanel)rows[0].Parent;
            Check(flow.VerticalScroll.Visible && !flow.HorizontalScroll.Visible,"group headers and rows fit viewport");
            Check(Children(flow).OfType<Label>().Count(c=>(c.AccessibleName??"").StartsWith("归档分组 "))==4,"no duplicate header across pages");
            CheckFullyVisible(FindButton(window,"删除选中归档"),window);
            Capture(window,"archive-large");
            Console.WriteLine("PASS long journal and paged archive at "+Ui.Zoom+"%");
        }
    }
}
