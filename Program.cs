using System;
using System.Drawing.Imaging;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace nondara
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string previewPath = Option(args, "--preview");
            bool demo = Array.IndexOf(args, "--demo") >= 0 || previewPath != null;
            string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            try
            {
                string path = ResolveStartupDirectory(root, Option(args, "--data"), demo);
                Start(args, root, path, demo, previewPath);
            }
            catch (Exception exception)
            {
                if (previewPath != null) File.WriteAllText(previewPath + ".error", exception.ToString());
                else AppPrompt.Info(null, "无法启动未央", exception.Message, Glyph.Alert);
            }
        }

        internal static string ResolveStartupDirectory(string root, string requested, bool demo)
        {
            if (!demo) requested = requested ?? Environment.GetEnvironmentVariable("NONDARA_DATA")
                ?? Environment.GetEnvironmentVariable("NOTYET_DATA");
            string directory = Store.ResolveDirectory(root, requested);
            if (demo && directory == Store.DefaultDirectory(root))
                return Path.Combine(Path.GetTempPath(), "nondara-preview-" + Guid.NewGuid().ToString("N"));
            return directory;
        }

        private static string InstanceName(string dataPath)
        {
            using (var sha = SHA256.Create())
            {
                // Keep the lock name stable so an older instance cannot write to the same store.
                return @"Local\NotYet-" + Convert.ToBase64String(sha.ComputeHash(
                    Encoding.UTF8.GetBytes(Path.GetFullPath(dataPath).TrimEnd(Path.DirectorySeparatorChar).ToUpperInvariant())))
                    .Replace("/", "_").Replace("+", "-");
            }
        }

        private static void Start(string[] args, string root, string dataPath, bool demo, string previewPath)
        {
            string instanceName = InstanceName(dataPath);
            bool primary;
            using (var mutex = new Mutex(true, instanceName, out primary))
            using (var activation = new EventWaitHandle(false, EventResetMode.AutoReset, instanceName + "-Open"))
            {
                if (!primary)
                {
                    activation.Set();
                    return;
                }
                try
                {
                    var store = demo ? new Store(dataPath) : OpenProfile(root, dataPath);
                    if (!demo && dataPath == Store.DefaultDirectory(root)) MainWindow.RepairAutostart(store, root);
                    if (demo && store.Data.Tasks.Count == 0 && store.Data.Courses.Count == 0)
                    {
                        DemoData.Seed(store, false);
                        DemoData.SeedCourses(store);
                    }
                    bool safe = demo || Array.IndexOf(args, "--safe-mode") >= 0;
                    using (var form = new MainWindow(store, activation, safe, demo))
                    {
                        form.AllowPetPreview = demo && previewPath == null && Array.IndexOf(args, "--safe-mode") < 0;
                        if (previewPath != null)
                        {
                            form.SkipStartup = true;
                            form.Shown += delegate
                            {
                                var timer = new System.Windows.Forms.Timer { Interval = 450 };
                                timer.Tick += delegate
                                {
                                    timer.Dispose();
                                    using (var bitmap = new System.Drawing.Bitmap(form.Width, form.Height))
                                    {
                                        form.DrawToBitmap(bitmap, new System.Drawing.Rectangle(System.Drawing.Point.Empty, bitmap.Size));
                                        bitmap.Save(previewPath, ImageFormat.Png);
                                    }
                                    form.ExitImmediately();
                                };
                                timer.Start();
                            };
                        }
                        else if (Array.IndexOf(args, "--background") >= 0)
                        {
                            form.StartInTray = true;
                        }
                        Application.Run(form);
                    }
                }
                finally { mutex.ReleaseMutex(); }
            }
        }

        internal static Store OpenProfile(string root, string path)
        {
            string old = Store.LegacyDirectory(root);
            if (path != Store.DefaultDirectory(root) || !Directory.Exists(old))
                return Store.OpenUserData(root, path);
            bool available;
            using (var guard = new Mutex(true, InstanceName(old), out available))
            {
                if (!available) throw new InvalidOperationException("旧版未央正在运行，请从托盘退出后重试。");
                try { return Store.OpenUserData(root, path); }
                finally { guard.ReleaseMutex(); }
            }
        }

        private static string Option(string[] args, string name)
        {
            int index = Array.IndexOf(args, name);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }
    }
}
