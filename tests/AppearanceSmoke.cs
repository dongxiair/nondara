using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace nondara
{
    internal static partial class UiSmoke
    {
        internal static void CheckEmptyNotices(MainWindow window, Store store, Screen screen)
        {
            var original=window.Bounds;
            var work=screen.WorkingArea;
            window.Bounds=new Rectangle(work.Left+26,work.Top+26,Math.Min(work.Width-52,2160),Math.Min(work.Height-52,1380));
            foreach (int zoom in new[]{180,125,100})
            {
                store.Change(d=>{ d.InterfaceZoom=zoom; d.Theme=zoom==125 ? "dark" : "light"; });
                Call(window,"Navigate","notices");
                var label=Children(window).OfType<Label>().Single(c=>c.Text=="没有符合条件的通知");
                var panel=label.Parent;
                Capture(panel,"empty-notices-"+zoom);
                // A transparent WinForms label asks the parent to paint its
                // background again. No portion of the bell belongs in its row.
                using(var image=new Bitmap(panel.Width,panel.Height))
                {
                    panel.DrawToBitmap(image,panel.ClientRectangle);
                    int stray=0, bell=0;
                    for (int y=0;y<image.Height;y+=2)
                    for (int x=0;x<image.Width;x+=2)
                    {
                        var rgb=image.GetPixel(x,y).ToArgb();
                        if (rgb!=Ui.Highlight.ToArgb() && rgb!=Ui.Accent.ToArgb()) continue;
                        if (Math.Abs(x-image.Width/2)<=Ui.Px(35) && y<label.Top) bell++;
                        else stray++;
                    }
                    Console.WriteLine("Notification icon at {0}%: {1} centre samples, {2} outside",Ui.Zoom,bell,stray);
                    Check(bell>100 && stray==0,"duplicate or missing notification bell at "+Ui.Zoom+"%");
                }
            }
            window.Bounds=original;
            Call(window,"Navigate","home");
            Console.WriteLine("PASS single notification icon in both themes on "+screen.DeviceName);
        }

        private static void CheckPrompt(AppPrompt prompt, Screen screen, string file)
        {
            Check(screen.WorkingArea.Contains(prompt.Bounds), "prompt stays on secondary screen");
            Check(prompt.BackColor == Ui.Surface && prompt.FormBorderStyle == FormBorderStyle.None, "themed prompt");
            foreach (Control control in prompt.Controls)
                Check(prompt.ClientRectangle.Contains(control.Bounds), "no clipping: " + control.Text);
            using (var bitmap = new Bitmap(prompt.Width,prompt.Height))
            {
                prompt.DrawToBitmap(bitmap,prompt.ClientRectangle);
                bitmap.Save(Path.Combine(Environment.GetEnvironmentVariable("NONDARA_UI_PREVIEWS"),file+".png"), ImageFormat.Png);
            }
        }

        internal static void CheckAppearance(MainWindow window, Store store, Screen screen)
        {
            var original = store.Data.Tasks.First(t => t.Title == "准备布展材料");
            var other = store.Data.Tasks.First(t => t.Title == "校对导览手册");
            Action remove = () => Call(window,"UpdateTasks","delete",new[] { original.Id });
            Func<bool> deleted = () => store.Data.Tasks.Single(t=>t.Id==original.Id).DeletedUtc.HasValue;
            WithDialog<AppPrompt>(remove, dialog =>
            {
                Check(dialog.ActiveControl == dialog.CancelButton && dialog.AcceptButton == dialog.CancelButton,"safe initial focus");
                var body = dialog.Controls.OfType<TextBox>().Single();
                Check(body.Text.Contains(original.Title) && body.Text.Contains("30"), "name and retention period");
                CheckPrompt(dialog,screen,"trash-dark");
                dialog.AcceptButton.PerformClick();
            });
            Check(!deleted(),"default action leaves original intact");
            WithDialog<AppPrompt>(()=>Call(window,"UpdateTasks","delete",new[]{original.Id,other.Id}), dialog=>
            {
                Check(dialog.Controls.OfType<TextBox>().Single().Text.Contains("2 项任务"),"batch count");
                FindButton(dialog,"关闭").PerformClick();
            });
            Check(!deleted(),"closing cancels");
            DialogResult decision = DialogResult.None;
            WithDialog<AppPrompt>(()=>decision=AppPrompt.AskBackup(window), dialog=>
            {
                CheckPrompt(dialog,screen,"exit-dark");
                FindButton(dialog,"直接退出").PerformClick();
            });
            Check(decision == DialogResult.No,"explicit skip backup");
            store.Change(d=>d.InterfaceZoom=125);
            Call(window,"SetTheme","light");
            WithDialog<AppPrompt>(remove, dialog=>
            {
                CheckPrompt(dialog,screen,"trash-light");
                FindButton(dialog,"移至回收站").PerformClick();
            });
            Check(deleted(),"moved to trash");
            Call(window,"UpdateTasks","restore",new[] {original.Id});
            Check(!deleted(),"restored");
            WithDialog<AppPrompt>(()=>AppPrompt.Info(window,"操作未完成",new string('路',900),Glyph.Alert), dialog=>
            {
                var body = dialog.Controls.OfType<TextBox>().Single();
                Check(body.ScrollBars==ScrollBars.Vertical,"long text scrolls");
                CheckPrompt(dialog,screen,"long-error");
                dialog.CancelButton.PerformClick();
            });
            Console.WriteLine("PASS themed prompts: cancel, close, batch, move, restore, exit choices and long text on "+screen.DeviceName);
            CheckDialArt(store.Data);
            var now = DateTime.UtcNow;
            store.Change(d=>
            {
                d.Tasks.RemoveAll(t=>!t.CompletedUtc.HasValue);
                d.Tags.Add("校对");
                d.Tags.Add("评审");
                d.Tasks.Add(new TaskItem{Title="准备布展材料",Desktop=false,Category="设计",Priority=2,
                    StartUtc=now.AddHours(2.5),DueUtc=now.AddDays(4)});
                d.Tasks.Add(new TaskItem{Title="校对导览手册",Desktop=false,Category="设计",Priority=1,
                    StartUtc=now.AddHours(-2),DueUtc=now.AddHours(6)});
            });
            Call(window,"ShowUrgent");
            var first = store.Data.Tasks.Single(t=>t.Title=="准备布展材料");
            Func<TaskRow[]> rows = () => Children(window).OfType<TaskRow>().ToArray();
            Check(rows().Length==2 && rows()[0].TaskId==first.Id,"sort by displayed countdown");
            Call(window,"Navigate","home");
            Call(window,"ShowPreview",first);
            Capture(window,"waiting-home");
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(MainWindow).GetField("filter",flags).SetValue(window,"进行中");
            first.StartUtc=DateTime.UtcNow.AddSeconds(1.4);
            Call(window,"Navigate","tasks");
            Check(rows().Length==1,"waiting not in active filter");
            while (DateTime.UtcNow < first.StartUtc) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
            Call(window,"RefreshReadings");
            Check(rows().Length==2 && rows()[1].TaskId==first.Id,"live transition and resort in active filter");
            Console.WriteLine("PASS future start, automatic filter and countdown order at exact transition");
            CheckSecondaryForms(window,store,screen,first);
            CheckDialText(window,store,screen);
        }

        private static bool ContainsInk(Control view, string color)
        {
            using (var bmp = new Bitmap(view.Width,view.Height))
            {
                view.DrawToBitmap(bmp,view.ClientRectangle);
                int expected = Ui.Hex(color).ToArgb();
                for (int y=0;y<bmp.Height;y+=2)
                    for (int x=0;x<bmp.Width;x+=2)
                        if (bmp.GetPixel(x,y).ToArgb()==expected) return true;
            }
            return false;
        }

        private static void CheckDialText(MainWindow window, Store store, Screen screen)
        {
            Call(window,"Navigate","settings");
            Action edit = ()=>FindButton(window,"表盘字体与颜色").PerformClick();
            Capture(FindButton(window,"表盘字体与颜色").Parent,"appearance");
            WithDialog<SimpleDialog>(edit,dialog=>
            {
                Check(screen.WorkingArea.Contains(dialog.Bounds),"font editor on second screen");
                Capture(dialog,"font-default");
                var number = Children(dialog).OfType<ComboBox>().Single(c=>c.AccessibleName=="数字字体");
                var words = Children(dialog).OfType<ComboBox>().Single(c=>c.AccessibleName=="文字字体");
                number.SelectedItem = "Consolas";
                words.SelectedItem = "Microsoft YaHei UI";
                Call(number,"OnMouseWheel",new HandledMouseEventArgs(MouseButtons.None,0,0,0,120));
                Check(number.Text=="Consolas","font wheel guard");
                var hex=Children(dialog).OfType<TextBox>().Single(c=>c.AccessibleName=="数字颜色");
                var palette=FindButton(dialog,"数字取色");
                palette.PerformClick();
                Application.DoEvents();
                var popup=(ToolStripDropDown)typeof(DialPaletteButton).GetField("popup",
                    BindingFlags.Instance|BindingFlags.NonPublic).GetValue(palette);
                var plane=((ToolStripControlHost)popup.Items[0]).Control;
                Check(popup.Visible && screen.WorkingArea.Contains(popup.Bounds),"palette fits screen");
                Action<int,int> press=(x,y)=>Call(plane,"OnMouseDown",new MouseEventArgs(
                    MouseButtons.Left,1,Ui.Px(x),Ui.Px(y),0));
                Action release=()=>Call(plane,"OnMouseUp",new MouseEventArgs(MouseButtons.Left,1,0,0,0));
                press(36,157);
                release();
                press(153,20);
                var first=hex.Text;
                Call(plane,"OnMouseMove",new MouseEventArgs(MouseButtons.Left,1,Ui.Px(109),Ui.Px(15),0));
                release();
                Check(popup.Visible && first!=hex.Text && hex.Text.Length==7 &&
                    ContainsInk(Children(dialog).OfType<DialTextPreview>().Single(),hex.Text),"picker updates preview during drag");
                Capture(popup,"font-palette");
                popup.Close(ToolStripDropDownCloseReason.Keyboard);
                Check(hex.Text==DialPaletteButton.Hex(WidgetFace.DefaultInk(true)),"cancel palette restores automatic colour");
                hex.Text="#GG1122";
                dialog.AcceptButton.PerformClick();
                Check(dialog.DialogResult==DialogResult.None,"reject invalid colour");
                hex.Text="#FFCF62";
                FindButton(dialog,"文字颜色 · 白色").PerformClick();
                Children(dialog).OfType<PercentSlider>().Single().Value=115;
                Children(dialog).OfType<ViewSwitch>().Single(v=>v.AccessibleName=="预览背景").Choose(1);
                var preview = Children(dialog).OfType<DialTextPreview>().Single();
                Check(!preview.Light && ContainsInk(preview,"#FFCF62") && ContainsInk(preview,"#FFFFFF"),
                    "custom colours rendered immediately");
                Check(store.Data.DialText.NumberColor=="" && store.Data.DialText.Scale==100,"unapplied draft");
                Capture(dialog,"font-custom");
                FindButton(dialog,"应用").PerformClick();
            });
            var saved=new Store(store.DirectoryPath).Data;
            Check(saved.DialText.NumberColor=="#FFCF62" && saved.DialText.TextColor=="#FFFFFF" &&
                saved.DialText.NumberFont=="Consolas" && saved.DialText.TextFont=="Microsoft YaHei UI" &&
                saved.DialText.Scale==115 && saved.Theme=="light","font choices reopen and background has no side effects");
            WithDialog<SimpleDialog>(edit,dialog=>
            {
                Func<string,ViewSwitch> mode=name=>Children(dialog).OfType<ViewSwitch>().Single(v=>v.AccessibleName==name);
                var digits=mode("数字效果");
                var words=mode("文字效果");
                var hex=Children(dialog).OfType<TextBox>().Single(c=>c.AccessibleName=="数字颜色");
                CheckHit(digits);
                CheckHit(words);
                Call(digits,"OnMouseClick",new MouseEventArgs(MouseButtons.Left,1,digits.Width*3/4,digits.Height/2,0));
                var amber=FindButton(dialog,"数字效果 · 暖金");
                Check(digits.Selected==1 && !hex.Visible && amber.Visible && amber.AccessibleDescription=="已选中" &&
                    words.Selected==0 && !store.Data.DialText.HasGold,"number finish leaves text unchanged until applied");
                CheckHit(amber);
                mode("预览背景").Choose(1);
                Capture(dialog,"font-gold");
                digits.Choose(0);
                Check(hex.Visible && hex.Text=="#FFCF62" && !amber.Visible,"solid colour retained");
                digits.Choose(1);
                FindButton(dialog,"数字效果 · 玫瑰金").PerformClick();
                words.Choose(1);
                FindButton(dialog,"文字效果 · 香槟金").PerformClick();
                mode("预览背景").Choose(0);
                Capture(dialog,"font-rose");
                dialog.AcceptButton.PerformClick();
            });
            var metal=new Store(store.DirectoryPath).Data.DialText;
            Check(metal.NumberFinish=="rose" && metal.TextFinish=="champagne" && metal.NumberColor=="#FFCF62" &&
                metal.TextColor=="#FFFFFF","independent finishes and solids saved");
            Console.WriteLine("PASS choosing number and text gold finishes, restoring solids and applying both");
            Call(window,"SetTheme","dark");
            WithDialog<SimpleDialog>(edit,dialog=>
            {
                Check(Children(dialog).OfType<PercentSlider>().Single().Value==115,"reopen scale");
                Check(FindButton(dialog,"数字效果 · 玫瑰金").AccessibleDescription=="已选中" &&
                    FindButton(dialog,"文字效果 · 香槟金").Visible,"reopen saved finishes");
                Children(dialog).OfType<SwitchBox>().Single(c=>c.Text=="加粗").Checked=false;
                Children(dialog).OfType<SwitchBox>().Single(c=>c.Text=="对比描边").Checked=false;
                Capture(dialog,"font-dark");
                FindButton(dialog,"恢复默认").PerformClick();
                dialog.CancelButton.PerformClick();
            });
            Check(store.Data.DialText.Scale==115 && store.Data.DialText.Outline &&
                store.Data.DialText.NumberFinish=="rose","cancel reset");
            WithDialog<SimpleDialog>(edit,dialog=>
            {
                FindButton(dialog,"恢复默认").PerformClick();
                dialog.AcceptButton.PerformClick();
            });
            var normal = new Store(store.DirectoryPath).Data.DialText;
            Check(normal.TextFont=="" && normal.NumberFont=="" && normal.Scale==100 && normal.TextColor=="" &&
                normal.NumberColor=="" && !normal.HasGold && normal.Bold && normal.Outline,"reset saved");
            Console.WriteLine("PASS font editor, colour chips, hex entry, preview, apply, cancel and reset on "+screen.DeviceName);
        }

        private static void CheckSecondaryForms(MainWindow window, Store store, Screen screen, TaskItem first)
        {
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            first.StartUtc = DateTime.UtcNow.AddSeconds(1.5);
            Call(window,"Navigate","settings");
            var tasks = Children(window).OfType<ComboBox>().Single(c=>c.AccessibleName=="任务组件");
            Check(tasks.Text.Contains("开始"),"settings shows start");
            var at = tasks.SelectedIndex;
            while (DateTime.UtcNow < first.StartUtc) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
            Call(window,"RefreshReadings");
            Check(tasks.SelectedIndex==at && tasks.Text.Contains("截止"),"settings switches in place");
            WithDialog<SimpleDialog>(()=>FindButton(window,"位置与尺寸").PerformClick(),dialog=>
            {
                var fields = Children(dialog).OfType<SafeNumber>().ToList();
                Check(fields.Count==4 && fields.All(f=>f.Parent is SurfacePanel),"rounded position controls");
                var value = fields[0].Value;
                Call(fields[0],"OnMouseWheel",new HandledMouseEventArgs(MouseButtons.None,0,0,0,120));
                Check(value==fields[0].Value,"wheel guard");
                Capture(dialog,"widget-placement");
                dialog.CancelButton.PerformClick();
            });
            WithDialog<SimpleDialog>(()=>FindButton(window,"编辑 P2").PerformClick(),dialog=>
            {
                var policy = Children(dialog).OfType<ComboBox>().Single(c=>c.AccessibleName=="逾期后");
                var fields = Children(dialog).OfType<SafeNumber>().ToList();
                Check(fields.Count==3 && fields.All(f=>f.Parent is SurfacePanel),"rounded reminder controls");
                for (int i=0;i<3;i++)
                {
                    policy.SelectedIndex=i;
                    Check(fields.Single(f=>f.AccessibleName=="逾期间隔小时").Visible==(i==1) &&
                        fields.Single(f=>f.AccessibleName=="每天提醒小时").Visible==(i==2),"policy field visibility");
                }
                Capture(dialog,"reminder-fields");
                dialog.CancelButton.PerformClick();
            });
            WithEditor(()=>Call(window,"OpenTask",first.Id),editor=>
            {
                WithDialog<SimpleDialog>(()=>FindButton(editor,"选择标签").PerformClick(),dialog=>
                {
                    var list=Children(dialog).OfType<ChoiceList>().Single();
                    list.SetItemChecked(0,true);
                    list.SetItemChecked(1,true);
                    Check(list.Parent is SurfacePanel && list.CheckedItems.Count==2,"multi-select tags");
                    Capture(dialog,"tag-choice");
                    dialog.AcceptButton.PerformClick();
                });
                editor.CancelButton.PerformClick();
            });
            var path=Path.Combine(store.DirectoryPath,"课程表.xlsx");
            CourseSheet.SaveTemplate(path);
            WithDialog<SimpleDialog>(()=>Call(window,"ImportCourses",path),dialog=>
            {
                var list=Children(dialog).OfType<ListBox>().Single();
                Check(list.Visible && list.Parent is SurfacePanel && list.Items.Count==3,"course preview");
                Capture(dialog,"course-preview");
                dialog.CancelButton.PerformClick();
            });
            Console.WriteLine("PASS zoomed controls for placement, reminders, tags, course import and live task picker");

            string clicked=null;
            var widgetType=typeof(DesktopWidgets).GetNestedType("WidgetWindow",BindingFlags.NonPublic);
            using(var owner=new DesktopWidgets(id=>clicked=id,id=>clicked=id,null,null,id=>clicked=id,null))
            using(var widget=(Form)Activator.CreateInstance(widgetType,flags,null,new object[]{owner,first.Id},null))
            {
                widget.Bounds=new Rectangle(window.Left+90,window.Top+120,296,320);
                Call(widget,"Apply",first,null,store.Data,first.StartUtc.AddMinutes(-12),false);
                widget.Show(window);
                Call(widget,"UpdateTime",first.StartUtc.AddSeconds(-1),true,false);
                widget.Refresh();
                Func<DialReading> reading=()=>(DialReading)widgetType.GetField("cachedReading",flags).GetValue(widget);
                Check(reading().UntilStart && reading().TargetUtc==first.StartUtc,"waiting window lettering");
                Call(widget,"UpdateTime",first.StartUtc,false,false);
                widget.Refresh();
                Check(!reading().UntilStart && reading().TargetUtc==first.DueUtc,"widget cache at start");
                var custom = new AppData { Theme="light", DialText=new DialTypography {
                    NumberFont="Consolas",NumberColor="#FFDD62",TextFont="Microsoft YaHei UI",
                    TextColor="#FCFFFF",Scale=112 } };
                Call(widget,"Apply",first,null,custom,first.StartUtc,false);
                widget.Refresh();
                Check(ContainsInk(widget,"#FFDD62") && ContainsInk(widget,"#FCFFFF"),"new colours replace the cached lettering");
                var reflection=widgetType.GetField("sparkles",flags);
                var reveal=(Motion)widgetType.GetField("sweep",flags).GetValue(widget);
                custom.DialText.NumberFinish="amber";
                var style=first.DialStyle;
                foreach (string kind in new[]{"orbit","ticks","simple"})
                {
                    first.DialStyle=kind;
                    Call(widget,"Apply",first,null,custom,first.StartUtc,false);
                    widget.Refresh();
                    Check(!ContainsInk(widget,"#FFDD62") && ContainsInk(widget,"#FCFFFF"),
                        "numeric finish preserves the original text colour "+kind);
                    // Ticks and simple paint the moving arc directly until the
                    // start-time transition finishes. Pump it before testing reuse.
                    var wait=System.Diagnostics.Stopwatch.StartNew();
                    while (reveal.Value<1 && wait.ElapsedMilliseconds<1200)
                    {
                        Application.DoEvents();
                        System.Threading.Thread.Sleep(8);
                    }
                    widget.Refresh();
                    var cached=reflection.GetValue(widget);
                    Check(reveal.Value==1 && cached!=null,"resting mask "+kind);
                    Call(widget,"AnimateDial",13d-(first.Id.GetHashCode()&127)*.079);
                    widget.Refresh();
                    Check(cached==reflection.GetValue(widget),"reuse grains "+kind);
                    Call(widget,"UpdateTime",first.StartUtc.AddHours(1),true,false);
                    widget.Refresh();
                    Check(cached!=reflection.GetValue(widget),"refresh grains after time change "+kind);
                }
                first.DialStyle=style;
                custom.ReduceMotion=true;
                Call(widget,"Apply",first,null,custom,first.StartUtc,false);
                widget.Refresh();
                Check(reflection.GetValue(widget)==null && !ContainsInk(widget,"#FFDD62"),"reduced motion retains metal");
                custom.ReduceMotion=false;
                custom.DialMotion=0;
                Call(widget,"Apply",first,null,custom,first.StartUtc,false);
                widget.Refresh();
                Check(reflection.GetValue(widget)==null && !ContainsInk(widget,"#FFDD62"),"static finish with no motion cache");
                Call(widget,"Apply",first,null,store.Data,first.StartUtc,false);
                widget.Refresh();
                Check(!ContainsInk(widget,"#FFDD62"),"removing custom colours invalidates the cache");
                using(var menu=(QuickMenu)widgetType.GetMethod("BuildWidgetMenu",flags).Invoke(widget,new object[]{Point.Empty}))
                {
                    menu.Show(widget,widget.Width,8);
                    Application.DoEvents();
                    Check(screen.WorkingArea.Contains(menu.Bounds) && menu.Items.Count==3,"widget menu within screen");
                    Capture(menu,"widget-menu");
                    menu.Items[0].PerformClick();
                    Check(clicked==first.Id,"widget opens the correct task");
                }
            }
            Console.WriteLine("PASS real widget window refresh and widget context menu on "+screen.DeviceName);
            Console.WriteLine("PASS all three gold dial caches, changing readings, reduced motion and animation off");
        }

        private static void CheckDialArt(AppData data)
        {
            var start = new DateTime(2027,1,4,9,30,0,DateTimeKind.Local).ToUniversalTime();
            using (var image = new Bitmap(928,648))
            using (var g = Graphics.FromImage(image))
            {
                g.Clear(Color.FromArgb(233,237,252));
                for(int i=0;i<3;i++)
                {
                    var item = new TaskItem { Title="城市漫步地图", Priority=2, StartUtc=start,
                        DueUtc=start.AddHours(6), DialStyle=new[] {"orbit","ticks","simple"}[i] };
                    var wait = Dial.Read(item,start.AddMinutes(-135),data);
                    var active = Dial.Read(item,start.AddMinutes(225),data);
                    Check(wait.Display==active.Display && WidgetFace.ReadingKey(wait)!=WidgetFace.ReadingKey(active),
                        "same digits still redraw after start");
                    Check(WidgetFace.TargetText(wait,data,true)=="01.04  09:30","start stamp");
                    Check(WidgetFace.TargetText(active,data,true)=="截止  01.04  15:30","deadline stamp");
                    int w = i==2 ? 220 : 302;
                    for(int j=0;j<2;j++)
                        WidgetFace.Paint(g,new Rectangle(8+306*i+(302-w)/2,324*j+(302-w)/2,w,w+22),
                            item,j==0?wait:active,"light",false,data,80);
                }
                image.Save(Path.Combine(Environment.GetEnvironmentVariable("NONDARA_UI_PREVIEWS"),"dial-phases.png"),ImageFormat.Png);
            }
            Console.WriteLine("PASS three dial styles, compact caption and phase cache invalidation");
            Check(DialFonts.Resolve("nondara missing font",DialFonts.DefaultText)==DialFonts.DefaultText,"missing font fallback");
            var custom=new AppData { DialText=new DialTypography { Scale=120 } };
            var task=new TaskItem { Title="智慧物流 考试 / GIS", Category="个人/学习", StartUtc=start, DueUtc=start.AddDays(127) };
            var reading=Dial.Read(task,start.AddHours(1),custom);
            using (var image = new Bitmap(172,208))
            using (var g = Graphics.FromImage(image))
                foreach (string name in DialFonts.Names)
                {
                    custom.DialText.NumberFont=custom.DialText.TextFont=name;
                    g.Clear(Color.Transparent);
                    custom.DialText.NumberFinish=custom.DialText.TextFinish="";
                    WidgetFace.Paint(g,new Rectangle(Point.Empty,image.Size),task,reading,"dark",true,custom,0);
                    custom.DialText.NumberFinish="amber";
                    custom.DialText.TextFinish="champagne";
                    g.Clear(Color.Transparent);
                    WidgetFace.Paint(g,new Rectangle(Point.Empty,image.Size),task,reading,"dark",true,custom,0,seconds:.8);
                }
            Console.WriteLine("PASS solid and gold small dial at 120% with all "+DialFonts.Names.Length+" selectable font families");
        }
    }
}
