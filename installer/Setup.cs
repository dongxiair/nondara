using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace nondara
{
    internal static class Setup
    {
        internal const string Registration = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\nondara";
        internal const string LegacyRegistration = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\NotYet";

        internal static string UpgradeFolder(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) return path;
            var directory = new DirectoryInfo(path);
            if (directory.Parent != null && (directory.Name.Equals("NotYet", StringComparison.OrdinalIgnoreCase) ||
                directory.Name == Brand.Name)) return Path.Combine(directory.Parent.FullName, Brand.EnglishName);
            return path;
        }

        [STAThread]
        private static int Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool first;
            using (var mutex = new Mutex(true, @"Local\nondara-Setup", out first))
            {
                if (!first)
                {
                    MessageBox.Show("未央安装程序已打开。", "未央", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 1;
                }
                try
                {
                    using (var form = new SetupForm())
                    {
                        Application.Run(form);
                        return form.Installed ? 0 : 1602;
                    }
                }
                catch (Exception e)
                {
                    MessageBox.Show(e.Message, "未央安装程序", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
            }
        }

        internal static Stream Resource(string name)
        {
            return typeof(Setup).Assembly.GetManifestResourceStream(name);
        }

        internal static void Extract(string folder)
        {
            using (var stream = Resource("Payload.zip"))
            using (var sha = SHA256.Create())
            {
                string digest = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
                if (digest != SetupBuild.Digest) throw new InvalidDataException("安装包校验失败，请重新获取安装包。");
                stream.Position = 0;
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
                foreach (string file in new[] { "nondara.exe", "Install.ps1", "Uninstall.ps1" })
                {
                    var entry = archive.GetEntry(file);
                    if (entry == null) throw new InvalidDataException("安装包缺少文件 " + file);
                    using (var output = new FileStream(Path.Combine(folder, file), FileMode.CreateNew, FileAccess.Write))
                    using (var input = entry.Open()) input.CopyTo(output);
                }
            }
        }

        // Both distributions use the same per-user installation, shortcut and
        // upgrade rules. The native window owns confirmation and the first launch.
        internal static void RunInstaller(string folder, string destination, bool desktop)
        {
            string script = Path.Combine(folder, "Install.ps1");
            var ps = new ProcessStartInfo {
                FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                Arguments = "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File \"" + script +
                    "\" -NoLaunch -InstallPath \"" + destination + "\"" + (desktop ? " -DesktopShortcut" : ""),
                WorkingDirectory = folder,
                UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardError = true, RedirectStandardOutput = true
            };
            using (var worker = Process.Start(ps))
            {
                var errors = worker.StandardError.ReadToEndAsync();
                var log = worker.StandardOutput.ReadToEndAsync();
                worker.WaitForExit();
                Task.WaitAll(errors, log);
                if (worker.ExitCode != 0)
                    throw new InvalidOperationException("安装未完成，请检查安装目录是否可写，并确认旧版已退出。\r\n\r\n" +
                        errors.Result.Trim().Split('\n')[0]);
            }
        }

        internal static void Install(string directory, bool desktop)
        {
            int session;
            using (var current = Process.GetCurrentProcess()) session = current.SessionId;
            foreach (var name in new[] { Brand.EnglishName, "NotYet" })
            foreach (var app in Process.GetProcessesByName(name))
            using (app)
                if (!app.HasExited && app.SessionId == session)
                    throw new InvalidOperationException("未央正在运行。请在托盘菜单中选择「退出未央」后重试。");
            var target = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar);
            if (target.Length < 3 || target.IndexOf('"') >= 0)
                throw new InvalidOperationException("请选择单独的安装文件夹。");
            string folder = Path.Combine(Path.GetTempPath(), Brand.EnglishName + "-Setup-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                Extract(folder);
                RunInstaller(folder, target, desktop);
            }
            finally
            {
                try
                {
                    foreach (string file in new[] { "nondara.exe", "Install.ps1", "Uninstall.ps1" })
                        File.Delete(Path.Combine(folder, file));
                    Directory.Delete(folder, false);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    internal sealed class SetupForm : Form
    {
        private readonly float scale;
        private readonly Bitmap banner;
        private readonly Label title, folder;
        private readonly CheckBox desktop;
        private readonly SetupButton browse, accept, cancel;
        private readonly ProgressBar progress;
        private readonly bool upgrade;
        private bool busy;
        internal bool Installed { get; private set; }

        internal SetupForm()
        {
            using (var screen = Graphics.FromHwnd(IntPtr.Zero))
                scale = Math.Min(screen.DpiX/96f, Math.Min((Screen.PrimaryScreen.WorkingArea.Height-80)/372f,
                    (Screen.PrimaryScreen.WorkingArea.Width-40)/560f));
            AutoScaleMode = AutoScaleMode.None;
            Text = Brand.Name + " 安装程序";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            BackColor = Color.White;
            ForeColor = Color.FromArgb(27,35,64);
            Font = Face(15);
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            DoubleBuffered = true;
            ClientSize = new Size(Px(560),Px(372));
            using (var stream = Setup.Resource("Banner.png"))
            using (var image = Image.FromStream(stream)) banner = new Bitmap(image);
            Add(new Label { Text = Brand.EnglishName + "  " + Brand.Version + "     ·     作者  " + Brand.Author, TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent, ForeColor = Color.FromArgb(79,80,110), Font = Face(15) },34,103,310,30);
            string path;
            using (var key = Registry.CurrentUser.OpenSubKey(Setup.Registration) ?? Registry.CurrentUser.OpenSubKey(Setup.LegacyRegistration))
                path = key == null ? null : Setup.UpgradeFolder(key.GetValue("InstallLocation") as string);
            upgrade = !String.IsNullOrWhiteSpace(path);
            title = Add(new Label { Text = upgrade ? "更新未央" : "安装位置", TextAlign = ContentAlignment.MiddleLeft,
                Font = Face(17,true) },32,172,475,30);
            folder = Add(new Label { Text = path, AutoEllipsis = true, UseMnemonic = false,
                TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.FromArgb(76,85,117) },32,206,upgrade ? 496 : 412,32);
            if (!upgrade) SelectFolder(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"));
            browse = Add(new SetupButton("更改",false,scale),452,205,76,35);
            browse.Visible = !upgrade;
            browse.Click += Browse;
            desktop = Add(new CheckBox { Text = "创建桌面快捷方式", FlatStyle = FlatStyle.Standard },36,251,450,32);
            if (upgrade)
            {
                var desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                desktop.Visible = !File.Exists(Path.Combine(desktopDir,"未央.lnk")) &&
                    !File.Exists(Path.Combine(desktopDir,"nondara.lnk")) && !File.Exists(Path.Combine(desktopDir,"NotYet.lnk"));
                if (!desktop.Visible)
                    Add(new Label { Text = "保留现有快捷方式和个人数据", ForeColor = folder.ForeColor },32,255,470,28);
            }
            progress = Add(new ProgressBar { Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 24 },35,330,234,6);
            progress.Visible = false;
            cancel = Add(new SetupButton("取消",false,scale),290,311,94,41);
            cancel.Click += delegate { Close(); };
            accept = Add(new SetupButton(upgrade ? "立即更新" : "立即安装",true,scale),396,311,132,41);
            accept.Click += Apply;
            AcceptButton = accept;
            CancelButton = cancel;
        }

        private Font Face(float size,bool bold=false)
        {
            return new Font("Microsoft YaHei UI",size*scale,bold ? FontStyle.Bold : FontStyle.Regular,GraphicsUnit.Pixel);
        }

        private int Px(int n) { return (int)Math.Round(scale*n); }

        private T Add<T>(T control,int x,int y,int w,int h) where T : Control
        {
            control.SetBounds(Px(x),Px(y),Px(w),Px(h));
            Controls.Add(control);
            return control;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            e.Graphics.DrawImage(banner,new Rectangle(0,0,ClientSize.Width,Px(152)));
            using (var pen = new Pen(Color.FromArgb(232,234,246)))
                e.Graphics.DrawLine(pen,Px(34),Px(293),Px(526),Px(293));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && banner != null) banner.Dispose();
            base.Dispose(disposing);
        }

        private void SelectFolder(string selectedPath)
        {
            string full = Path.GetFullPath(selectedPath);
            string trimmed = full.TrimEnd(Path.DirectorySeparatorChar);
            folder.Text = String.Equals(Path.GetFileName(trimmed), Brand.EnglishName, StringComparison.OrdinalIgnoreCase)
                ? trimmed : Path.Combine(full, Brand.EnglishName);
        }

        private void Browse(object sender,EventArgs e)
        {
            using (var dialog = new FolderBrowserDialog { Description = "选择安装目录", SelectedPath = folder.Text })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                SelectFolder(dialog.SelectedPath);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            base.OnFormClosing(e);
        }

        private async void Apply(object sender,EventArgs e)
        {
            if (busy) return;
            if (Installed)
            {
                try
                {
                    // Launch our own executable with the registered data directory,
                    // even if a shortcut with the same name belongs to another app.
                    string data;
                    using (var key = Registry.CurrentUser.OpenSubKey(Setup.Registration))
                        data = key == null ? null : key.GetValue("DataPath") as string;
                    var start = new ProcessStartInfo(Path.Combine(folder.Text,"nondara.exe")) { WorkingDirectory = folder.Text };
                    if (!String.IsNullOrWhiteSpace(data)) start.Arguments = "--data \"" + data.TrimEnd('\\') + "\"";
                    Process.Start(start);
                    Close();
                }
                catch (Exception error) { MessageBox.Show(this,error.Message,"无法打开未央",MessageBoxButtons.OK,MessageBoxIcon.Error); }
                return;
            }
            string path = folder.Text;
            bool shortcut = desktop.Checked;
            busy = progress.Visible = true;
            accept.Enabled = cancel.Enabled = desktop.Enabled = browse.Enabled = false;
            string command = accept.Text;
            accept.Text = upgrade ? "正在更新…" : "正在安装…";
            try
            {
                await Task.Run(() => Setup.Install(path,shortcut));
                Installed = true;
                title.Text = upgrade ? "更新完成" : "安装完成";
                cancel.Text = "关闭";
                accept.Text = "打开未央";
                desktop.Visible = browse.Visible = false;
            }
            catch (Exception error)
            {
                accept.Text = command;
                MessageBox.Show(this,error.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
            finally
            {
                busy = progress.Visible = false;
                accept.Enabled = cancel.Enabled = desktop.Enabled = browse.Enabled = true;
            }
        }
    }

    internal sealed class SetupButton : Button
    {
        private readonly bool primary;
        private readonly float scale;
        private bool hover, pressed;

        internal SetupButton(string text,bool primary,float scale)
        {
            this.primary=primary;
            this.scale=scale;
            Text=text;
            Cursor=Cursors.Hand;
            FlatStyle=FlatStyle.Flat;
            FlatAppearance.BorderSize=0;
            DoubleBuffered=true;
        }

        protected override void OnMouseEnter(EventArgs e) { hover=true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hover=pressed=false; base.OnMouseLeave(e); Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { pressed=true; base.OnMouseDown(e); Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed=false; base.OnMouseUp(e); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            float d=18*scale;
            using (var path=new GraphicsPath())
            {
                path.AddArc(1,1,d,d,180,90);
                path.AddArc(Width-d-1,1,d,d,270,90);
                path.AddArc(Width-d-1,Height-d-1,d,d,0,90);
                path.AddArc(1,Height-d-1,d,d,90,90);
                path.CloseFigure();
                var left = primary ? Color.FromArgb(91,63,223) : Color.FromArgb(241,243,253);
                var right = primary ? Color.FromArgb(59,94,228) : left;
                using (var fill=new LinearGradientBrush(ClientRectangle,left,right,0f)) g.FillPath(fill,path);
                if (hover || !Enabled)
                using (var shade=new SolidBrush(!Enabled ? Color.FromArgb(93,Color.White) :
                    Color.FromArgb(pressed ? 34 : 15,27,25,96))) g.FillPath(shade,path);
                if (Focused && ShowFocusCues) g.DrawPath(Pens.MidnightBlue,path);
            }
            TextRenderer.DrawText(g,Text,Font,ClientRectangle,primary ? Color.White : Color.FromArgb(54,65,116),
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
        }
    }
}
