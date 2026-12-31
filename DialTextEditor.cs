using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace nondara
{
    internal sealed partial class MainWindow
    {
        private void EditDialText()
        {
            var data = store.Data;
            var task = data.Tasks.FirstOrDefault(t=>IsOpen(t) && t.Id==selectedWidget) ??
                data.Tasks.FirstOrDefault(t=>IsOpen(t) && t.Desktop);
            using (var dialog = new SimpleDialog("表盘字体与颜色",746,478))
            {
                var draft = data.DialText.Copy();
                var preview = new DialTextPreview(data,draft,task);
                Ui.Place(dialog,preview,396,54,328,314);
                var sky = new ViewSwitch("预览背景",new[] { "浅色背景","深色背景" },
                    preview.Light ? 0 : 1,i=>preview.Light = i==0);
                Ui.Place(dialog,sky,396,378,328,37);

                var numbers = new DialFontRow(dialog,54,"数字",DialFonts.DefaultNumber,draft.NumberFont,draft.NumberColor,draft.NumberFinish);
                var words = new DialFontRow(dialog,183,"文字",DialFonts.DefaultText,draft.TextFont,draft.TextColor,draft.TextFinish);
                var slider = new PercentSlider("表盘字号",DialTypography.MinimumScale,DialTypography.MaximumScale,draft.Scale)
                    { BackColor = dialog.BackColor };
                Ui.Place(dialog,Ui.Text("字号",9,Ui.Ink),22,316,54,34);
                Ui.Place(dialog,slider,72,316,223,34);
                var scale = Ui.Text(draft.Scale+"%",10,Ui.Accent,true);
                scale.TextAlign = ContentAlignment.MiddleRight;
                Ui.Place(dialog,scale,294,316,70,34);
                var bold = new SwitchBox("加粗",draft.Bold);
                var outline = new SwitchBox("对比描边",draft.Outline);
                Ui.Place(dialog,bold,22,378,131,34);
                Ui.Place(dialog,outline,190,378,170,34);

                Action update = delegate
                {
                    draft.NumberFont = numbers.Face;
                    draft.TextFont = words.Face;
                    if (numbers.SolidValid) draft.NumberColor = numbers.Code;
                    if (words.SolidValid) draft.TextColor = words.Code;
                    bool changed = draft.NumberFinish!=numbers.Finish || draft.TextFinish!=words.Finish;
                    draft.NumberFinish = numbers.Finish;
                    draft.TextFinish = words.Finish;
                    draft.Bold = bold.Checked;
                    draft.Outline = outline.Checked;
                    draft.Scale = slider.Value;
                    scale.Text = draft.Scale+"%";
                    dialog.ClearValidation();
                    preview.RefreshFace();
                    if (changed) preview.Replay();
                };
                numbers.Changed += update;
                words.Changed += update;
                slider.Changed += delegate { update(); };
                bold.CheckedChanged += delegate { update(); };
                outline.CheckedChanged += delegate { update(); };
                var reset = Ui.Button("恢复默认",delegate
                {
                    var defaults = new DialTypography();
                    numbers.Reset();
                    words.Reset();
                    slider.Value = defaults.Scale;
                    bold.Checked = defaults.Bold;
                    outline.Checked = defaults.Outline;
                    update();
                });
                Ui.Place(dialog,reset,22,438,110,30);
                dialog.ValidateChoice = delegate
                {
                    if (!numbers.Valid || !words.Valid)
                        return (!numbers.Valid ? "数字" : "文字") + "颜色请输入 6 位色值，例如 #356AE6。";
                    update();
                    return null;
                };
                ((Button)dialog.AcceptButton).Text = "应用";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                if (RunAction(()=>store.Change(d=>d.DialText=draft.Copy()))) SyncDesktop();
            }
        }
    }

    internal sealed class DialFontRow
    {
        private readonly ComboBox fonts;
        private readonly TextBox color;
        private readonly ActionButton automatic;
        private readonly Swatch[] swatches;
        private readonly ViewSwitch material;
        private DialGold metal;
        internal event Action Changed;
        internal string Face { get { return fonts.SelectedIndex<1 ? "" : fonts.Text; } }
        internal string Finish { get { return material.Selected==0 ? "" : metal.Code; } }
        internal string Code { get { return follow ? "" : DialTypography.ColorCode(color.Text); } }
        internal bool SolidValid { get { return follow || String.IsNullOrWhiteSpace(color.Text) || Code.Length!=0; } }
        internal bool Valid { get { return material.Selected!=0 || SolidValid; } }

        internal DialFontRow(Control host, int y, string label, string fallback, string face, string initial, string finish)
        {
            var names = new[] { "默认  ·  " + fallback }.Concat(DialFonts.Names).ToArray();
            fonts = Ui.Select(names,Array.IndexOf(names,face));
            fonts.AccessibleName = label+"字体";
            fonts.MaxDropDownItems = 10;
            Ui.Place(host,Ui.Text(fonts.AccessibleName,9,Ui.Ink),22,y-3,172,24);
            metal=DialGold.Find(finish) ?? DialGold.Finishes[0];
            var finishes=new FinishButton[DialGold.Finishes.Length];
            Control[] solids=null;
            Action showFinish=delegate
            {
                bool gilded=material.Selected==1;
                foreach (var item in solids) item.Visible=!gilded;
                foreach (var item in finishes)
                {
                    item.Visible=gilded;
                    item.Pick(item.Gold==metal);
                }
                if (Changed!=null) Changed();
            };
            material=new ViewSwitch(label+"效果",new[]{"纯色","金沙"},String.IsNullOrEmpty(finish)?0:1,i=>showFinish());
            Ui.Place(host,material,218,y-7,146,32);
            Ui.RoundField(host,fonts,22,y+29,342,36);

            automatic = Ui.Button("自动",()=>{ color.Clear(); ShowAutomatic(); });
            automatic.AccessibleName = label+"颜色跟随主题";
            Ui.Place(host,automatic,22,y+75,59,33);
            color = Ui.Input(initial);
            color.AccessibleName = label+"颜色";
            color.AccessibleDescription = "六位十六进制颜色，留空跟随主题";
            var field = Ui.RoundField(host,color,263,y+75,101,33);
            color.Font = Ui.Pixels(16,FontStyle.Regular,"Consolas");
            color.Top = (field.Height - color.PreferredHeight)/2;
            color.TextAlign = HorizontalAlignment.Center;
            color.GotFocus += delegate { color.SelectAll(); };
            color.LostFocus += delegate
            {
                if (!SolidValid) return;
                if (Code=="") ShowAutomatic();
                else color.Text = Code;
            };
            var palette = new[] { "#FFFFFF","#17243D","#6553CD","#6BD5FF","#FFD781" };
            string[] titles = { "白色","墨蓝","鸢尾紫","天蓝","浅金" };
            swatches = new Swatch[palette.Length];
            for (int i=0; i<palette.Length; i++)
            {
                var choice = new Swatch(palette[i],label+"颜色 · "+titles[i]);
                choice.Click += delegate { color.Text = choice.Code; };
                Ui.Place(host,choice,85+i*29,y+77,29,29);
                swatches[i]=choice;
            }
            var picker = new DialPaletteButton(label+"取色",()=>Code,code=>
            {
                if (color.Text!=code) color.Text=code;
                if (code=="") ShowAutomatic();
            });
            Ui.Place(host,picker,230,y+77,29,29);
            solids=new Control[]{automatic,field,picker}.Concat(swatches).ToArray();
            for (int i=0;i<finishes.Length;i++)
            {
                var choice=new FinishButton(DialGold.Finishes[i],label);
                choice.Click+=delegate { metal=choice.Gold; showFinish(); };
                Ui.Place(host,choice,22+116*i,y+74,110,35);
                finishes[i]=choice;
            }
            Action change = delegate
            {
                string code = Code;
                automatic.SetPicked(SolidValid && code=="",host.Visible);
                foreach (var item in swatches) item.Pick(item.Code==code);
                color.ForeColor = !SolidValid ? Ui.Red : code=="" ? Ui.Dim : Ui.Ink;
                if (Changed!=null) Changed();
            };
            color.TextChanged += delegate
            {
                if (!updating)
                {
                    follow = String.IsNullOrWhiteSpace(color.Text);
                    change();
                }
            };
            fonts.SelectedIndexChanged += delegate { if (Changed!=null) Changed(); };
            if (initial=="") ShowAutomatic();
            change();
            showFinish();
        }

        private bool follow, updating;
        private void ShowAutomatic()
        {
            follow = updating = true;
            color.Text = DialPaletteButton.Hex(WidgetFace.DefaultInk(Ui.IsLight));
            updating = false;
        }

        internal void Reset()
        {
            metal=DialGold.Finishes[0];
            material.Choose(0);
            fonts.SelectedIndex=0;
            color.Clear();
            ShowAutomatic();
        }

        private sealed class FinishButton : MotionButton
        {
            internal readonly DialGold Gold;
            private bool selected;
            internal FinishButton(DialGold gold,string label)
            {
                Gold=gold;
                Text=gold.Name;
                AccessibleName=label+"效果 · "+Text;
            }

            internal void Pick(bool value)
            {
                selected=value;
                AccessibleDescription=value ? "已选中" : "未选中";
                Invalidate();
            }

            protected override void PaintFace(Graphics g,RectangleF bounds,Size area)
            {
                Ui.Fill(g,bounds,8,Ui.Blend(Ui.Field,Ui.Highlight,selected ? 1 : Hover.Value*.75f));
                Ui.Outline(g,bounds,8,selected ? Ui.Accent : Ui.Blend(Ui.Border,Ui.FocusBorder,Hover.Value),selected ? 1.4f : 1);
                float y=area.Height/2f;
                using (var sample=new System.Drawing.Drawing2D.GraphicsPath())
                {
                    var r=new RectangleF(10,y-10,20,20);
                    sample.AddEllipse(r);
                    Gold.Paint(g,sample,r,true);
                    using (var pen=new Pen(Color.FromArgb(68,Ui.Ink))) g.DrawPath(pen,sample);
                    VectorInk.Star(g,Color.White,26,y-6,3.6f+Hover.Value);
                }
                Ui.DrawText(g,Text,Ui.Pixels(15),selected ? Ui.Accent : Ui.Ink,new Rectangle(36,0,54,area.Height));
                if (selected) Ui.CheckStroke(g,95,y,11,Ui.Accent,1);
            }
        }

        private sealed class Swatch : MotionButton
        {
            internal readonly string Code;
            private readonly Color tone;
            private bool selected;
            internal Swatch(string code,string name)
            {
                Code=code;
                tone=Ui.Hex(code);
                AccessibleName=name;
            }
            internal void Pick(bool value)
            {
                selected=value;
                AccessibleDescription=Code+(value ? " 已选中" : "");
                Invalidate();
            }
            protected override void PaintFace(Graphics g,RectangleF bounds,Size area)
            {
                float radius = 10 + Hover.Value - Press.Value;
                float x = area.Width/2f, y = area.Height/2f;
                using (var fill = new SolidBrush(tone)) g.FillEllipse(fill,x-radius,y-radius,2*radius,2*radius);
                using (var stroke = new Pen(Color.FromArgb(66,Ui.Muted)))
                    g.DrawEllipse(stroke,x-radius,y-radius,2*radius,2*radius);
                if (selected)
                {
                    using (var pen = new Pen(Ui.Accent,1.5f)) g.DrawEllipse(pen,x-13,y-13,26,26);
                    Ui.CheckStroke(g,x,y,11,tone.GetBrightness()<.6f ? Color.White : Color.FromArgb(17,27,46),1);
                }
            }
        }
    }

    internal sealed class DialTextPreview : Control
    {
        private readonly AppData settings;
        private readonly TaskItem sample;
        private readonly DialReading reading;
        private readonly Motion glint;
        private Bitmap sky, face;
        private GoldSparkles sparkles;
        private bool changed=true;
        private bool light;
        internal bool Light
        {
            get { return light; }
            set
            {
                if (light==value) return;
                light=value;
                if (sky!=null) { sky.Dispose(); sky=null; }
                RefreshFace();
            }
        }

        internal DialTextPreview(AppData data, DialTypography draft, TaskItem task)
        {
            DoubleBuffered = ResizeRedraw = true;
            AccessibleName = "表盘预览";
            TabStop = false;
            light = WidgetFace.ThemeIsLight(data.Theme);
            settings = new AppData { Theme=data.Theme, DateFormat=data.DateFormat, Use24Hour=data.Use24Hour,
                Language=data.Language, WidgetOpacity=data.WidgetOpacity, Urgency=data.Urgency, DialText=draft,
                DialMotion=data.DialMotion, ReduceMotion=data.ReduceMotion };
            glint = new Motion(this,1);
            VisibleChanged+=delegate { if (Visible) Replay(); };
            MouseEnter+=delegate { if (glint.Value>=1) Replay(); };
            var now = DateTime.UtcNow;
            sample = task ?? new TaskItem { Title="阅读计划", Category="个人学习", Priority=2,
                StartUtc=now.AddDays(-2),DueUtc=now.AddDays(5).AddHours(17) };
            reading = Dial.Read(sample,now,settings);
        }

        internal void Replay()
        {
            bool active=settings.DialText.HasGold && settings.DialMotion>0 && !settings.ReduceMotion;
            glint.Animate(0,1,active ? GoldSparkles.PreviewDuration : 0,0,true);
        }

        internal void RefreshFace()
        {
            changed=true;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width<2 || Height<2) return;
            if (sky==null || sky.Size!=Size)
            {
                if (sky!=null) sky.Dispose();
                sky=PreviewSky.Create(Size,light);
                changed=true;
            }
            if (changed)
            {
                if (face==null || face.Size!=Size)
                {
                    if (face!=null) face.Dispose();
                    face=new Bitmap(Width,Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                }
                sparkles=settings.DialText.HasGold ? new GoldSparkles() : null;
                using (var g=Graphics.FromImage(face))
                {
                    g.Clear(Parent.BackColor);
                    g.DrawImageUnscaled(sky,0,0);
                    var size=Ui.BeginDraw(g,ClientSize);
                    WidgetFace.Paint(g,new Rectangle(Point.Empty,size),sample,reading,settings.Theme,false,
                        settings,settings.WidgetOpacity,preview:true,cachedGold:sparkles);
                }
                changed=false;
            }
            e.Graphics.DrawImageUnscaled(face,0,0);
            if (sparkles!=null)
            {
                Ui.BeginDraw(e.Graphics,ClientSize);
                sparkles.Paint(e.Graphics,glint.Value*GoldSparkles.PreviewDuration/1000d);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && sky!=null) sky.Dispose();
            if (disposing && face!=null) face.Dispose();
            base.Dispose(disposing);
        }
    }
}
