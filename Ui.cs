using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace nondara
{
    internal enum TextRole { Page, Section, Body, Navigation, Button, Input, Task, Countdown, Unit, Auxiliary }

    internal static partial class Ui
    {
        private sealed class Palette
        {
            internal Color Back, Side, Surface, Field, Border, Ink, Muted, Dim, Accent, OnAccent,
                AccentHover, AccentEnd, Highlight, FocusBorder, Yellow, Orange, Red, Sky;
        }

        private static readonly Palette Dark = new Palette {
            Back = Hex("#10121E"), Side = Hex("#171928"), Surface = Hex("#1D2033"), Field = Hex("#282C43"),
            Border = Hex("#333854"), Ink = Hex("#F6F6FF"), Muted = Hex("#C0C5DF"), Dim = Hex("#9DA6C8"),
            Accent = Hex("#B6AAFF"), OnAccent = Hex("#191541"), AccentHover = Hex("#D1C6FF"), AccentEnd = Hex("#92BFFF"),
            Highlight = Hex("#35305B"), FocusBorder = Hex("#746BCD"),
            Yellow = Hex("#FFD378"), Orange = Hex("#FFAE78"), Red = Hex("#FF849B"), Sky = Hex("#81C5FF")
        };
        private static readonly Palette Light = new Palette {
            Back = Hex("#F5F6FD"), Side = Hex("#FDFDFF"), Surface = Hex("#FFFFFF"), Field = Hex("#EBEEFA"),
            Border = Hex("#DCE0F1"), Ink = Hex("#1C203B"), Muted = Hex("#475174"), Dim = Hex("#626B8D"),
            Accent = Hex("#5A42DA"), OnAccent = Color.White, AccentHover = Hex("#4730BC"), AccentEnd = Hex("#3963E1"),
            Highlight = Hex("#EAE6FF"), FocusBorder = Hex("#9A90F5"),
            Yellow = Hex("#935F06"), Orange = Hex("#B44C16"), Red = Hex("#C33256"), Sky = Hex("#2162C3")
        };
        private static Palette palette = Dark;
        internal static Color Back { get { return palette.Back; } }
        internal static Color Side { get { return palette.Side; } }
        internal static Color Surface { get { return palette.Surface; } }
        internal static Color Field { get { return palette.Field; } }
        internal static Color Border { get { return palette.Border; } }
        internal static Color Ink { get { return palette.Ink; } }
        internal static Color Muted { get { return palette.Muted; } }
        internal static Color Dim { get { return palette.Dim; } }
        internal static Color Accent { get { return palette.Accent; } }
        internal static Color Highlight { get { return palette.Highlight; } }
        internal static Color FocusBorder { get { return palette.FocusBorder; } }
        internal static Color Yellow { get { return palette.Yellow; } }
        internal static Color Orange { get { return palette.Orange; } }
        internal static Color Red { get { return palette.Red; } }
        internal static Color Sky { get { return palette.Sky; } }
        internal static bool IsLight { get { return palette == Light; } }
        internal static Color OnAccent { get { return palette.OnAccent; } }
        internal static Color AccentHover { get { return palette.AccentHover; } }

        internal static bool SetLight(bool useLight)
        {
            Palette next = useLight ? Light : Dark;
            if (palette == next) return false;
            palette = next;
            return true;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        [DllImport("dwmapi.dll")]
        internal static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

        // Keep the native close fade from painting a second window behind the fold.
        internal static void HideBehindFold(Form form)
        {
            const int transitionsForcedDisabled = 3;
            int original, off = 1;
            var handle = form.Handle;
            if (DwmGetWindowAttribute(handle,transitionsForcedDisabled,out original,sizeof(int)) != 0 ||
                original!=0 || DwmSetWindowAttribute(handle,transitionsForcedDisabled,ref off,sizeof(int)) != 0)
            {
                form.Hide();
                return;
            }
            try { form.Hide(); }
            finally { DwmSetWindowAttribute(handle,transitionsForcedDisabled,ref original,sizeof(int)); }
        }

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr handle, string theme, string classes);

        internal static void MatchScrollBar(Control control)
        {
            if (IsLight || SystemInformation.HighContrast) return;
            control.HandleCreated += delegate { SetWindowTheme(control.Handle, "DarkMode_Explorer", null); };
        }

        internal static void StyleTitleBar(Form form)
        {
            if (!form.IsHandleCreated || SystemInformation.HighContrast) return;
            const int captionColor = 35, textColor = 36;
            int background = ColorTranslator.ToWin32(Side);
            int foreground = ColorTranslator.ToWin32(Ink);
            DwmSetWindowAttribute(form.Handle, captionColor, ref background, sizeof(int));
            DwmSetWindowAttribute(form.Handle, textColor, ref foreground, sizeof(int));
        }
        private static readonly Dictionary<Tuple<string, float, FontStyle>, Font> Fonts =
            new Dictionary<Tuple<string, float, FontStyle>, Font>();

        internal static Color Hex(string value) { return ColorTranslator.FromHtml(value); }

        private static readonly string BodyFace = AvailableFont("HarmonyOS Sans SC", "Noto Sans SC", "DengXian", "Microsoft YaHei UI");
        private static readonly string TitleFace = AvailableFont("Noto Serif SC", "HarmonyOS Sans SC", "DengXian", "Microsoft YaHei UI");
        internal static string ChineseFace { get { return BodyFace; } }
        internal const string NumberFace = "Bahnschrift";

        private static string AvailableFont(params string[] candidates)
        {
            using (var installed = new System.Drawing.Text.InstalledFontCollection())
            {
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var family in installed.Families)
                {
                    using (family)
                    {
                        names.Add(family.Name);
                        names.Add(family.GetName(1033));
                    }
                }
                foreach (string candidate in candidates) if (names.Contains(candidate)) return candidate;
            }
            return "Microsoft YaHei UI";
        }

        internal static Font Typeface(TextRole role)
        {
            switch (role)
            {
                case TextRole.Page: return Pixels(30, FontStyle.Bold, TitleFace);
                case TextRole.Section: return Pixels(20, FontStyle.Bold);
                case TextRole.Navigation: return Pixels(17);
                case TextRole.Input: return Pixels(17);
                case TextRole.Task: return Pixels(18, FontStyle.Bold);
                case TextRole.Countdown: return Pixels(23, FontStyle.Regular, NumberFace);
                case TextRole.Unit: return Pixels(15);
                case TextRole.Auxiliary: return Pixels(14);
                case TextRole.Button: return Pixels(16);
                default: return Pixels(16);
            }
        }

        internal static Font Font(float points, FontStyle style = FontStyle.Regular, string face = null)
        {
            float displayPoints = points + (points <= 12 ? 2.5f : points <= 20 ? 2 : 1);
            return Pixels(displayPoints * (96f / 72f), style, face);
        }

        internal static Font Pixels(float size, FontStyle style = FontStyle.Regular, string face = null)
        {
            face = face ?? BodyFace;
            size = (float)Math.Round(size * Scale * 2) / 2;
            var key = Tuple.Create(face, size, style);
            Font font;
            if (!Fonts.TryGetValue(key, out font))
            {
                font = new Font(face, size, style, GraphicsUnit.Pixel);
                Fonts.Add(key, font);
            }
            return font;
        }

        internal static Label Text(string value, float size, Color color, bool bold = false)
        {
            return new Label {
                Text = value, ForeColor = color, Font = Font(size, bold ? FontStyle.Bold : FontStyle.Regular),
                BackColor = Color.Transparent, AutoEllipsis = true, UseMnemonic = false,
                TextAlign = ContentAlignment.MiddleLeft
            };
        }

        internal static ActionButton Button(string value, Action onClick, bool primary = false)
        {
            var button = new ActionButton(value, primary ? ButtonStyle.Primary : ButtonStyle.Normal);
            if (onClick != null) button.Click += delegate { onClick(); };
            return button;
        }

        internal static TextBox Input(string value)
        {
            return new TextBox { Text = value ?? "", Font = Typeface(TextRole.Input), BackColor = Field, ForeColor = Ink, BorderStyle = BorderStyle.FixedSingle };
        }

        internal static ComboBox Catalog(List<string> names, string selected, string empty)
        {
            var items = new List<string> { empty };
            items.AddRange(names);
            if (!String.IsNullOrEmpty(selected) && !names.Contains(selected)) items.Add(selected);
            return Select(items.ToArray(), String.IsNullOrEmpty(selected) ? 0 : items.LastIndexOf(selected));
        }

        internal static string CatalogValue(ComboBox box) { return box.SelectedIndex < 1 ? "" : box.Text; }

        internal static ComboBox Select(string[] values, int selected)
        {
            var box = new ChoiceBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat,
                DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = Px(26),
                BackColor = Field, ForeColor = Ink, Font = Typeface(TextRole.Body) };
            box.Items.AddRange(values);
            box.SelectedIndex = Math.Max(0, Math.Min(values.Length - 1, selected));
            return box;
        }

        internal static Panel Panel(Color color)
        {
            return new BufferedPanel { BackColor = color };
        }

        internal static Color Blend(Color first, Color second, double amount)
        {
            return WidgetFace.Mix(first, second, Math.Min(1, Math.Max(0, amount)));
        }

        internal static void Outline(Graphics g, RectangleF rect, float radius, Color color, float width = 1)
        {
            using (var path = Rounded(rect, radius))
            using (var pen = new Pen(color, width)) g.DrawPath(pen, path);
        }

        internal static void Place(Control parent, Control element, int x, int y, int width, int height)
        {
            element.SetBounds(Px(x), Px(y), Px(Math.Max(1, width)), Px(height));
            parent.Controls.Add(element);
        }

        internal static GraphicsPath Rounded(RectangleF rect, float radius)
        {
            var shape = new GraphicsPath();
            float d = Math.Max(1, Math.Min(radius * 2, Math.Min(rect.Width, rect.Height)));
            shape.AddArc(rect.Left, rect.Top, d, d, 180, 90);
            shape.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
            shape.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            shape.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
            shape.CloseFigure();
            return shape;
        }

        internal static void Fill(Graphics g, RectangleF rect, float radius, Color color)
        {
            using (var shape = Rounded(rect, radius))
            using (var brush = new SolidBrush(color))
                g.FillPath(brush, shape);
        }

        internal static void FillAccent(Graphics g, RectangleF rect, float radius, float hover = 0)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;
            using (var shape = Rounded(rect, radius))
            using (var brush = new LinearGradientBrush(rect, Blend(Accent, AccentHover, hover),
                Blend(palette.AccentEnd, Accent, hover * .6), 22f + hover * 20))
                g.FillPath(brush, shape);
        }

        internal static void DrawText(Graphics g, string text, Font font, Color color, Rectangle rect,
            TextFormatFlags alignment = TextFormatFlags.Left)
        {
            // GDI TextRenderer takes device coordinates, independent of GDI+ transforms.
            DrawDeviceText(g, text, font, color, DeviceRect(rect), alignment);
        }

        private static void DrawDeviceText(Graphics g, string text, Font font, Color color, Rectangle rect,
            TextFormatFlags alignment)
        {
            if (rect.Width < 1 || rect.Height < 1) return;
            TextRenderer.DrawText(g, text ?? "", font, rect, color,
                alignment | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        internal static Color Urgency(TaskItem task, DateTime now)
        {
            if (task.CompletedUtc.HasValue || task.DeletedUtc.HasValue) return Dim;
            if (now < task.StartUtc) return Sky;
            double hours = (task.DueUtc - now).TotalHours;
            if (hours <= 1) return Red;
            if (hours <= 24) return Orange;
            return hours <= 72 ? Yellow : Accent;
        }

        internal static string State(TaskItem task, DateTime now)
        {
            switch (task.State(now))
            {
                case "done": return "已完成";
                case "trash": return "已删除";
                case "overdue": return "已逾期";
                case "pending": return "未开始";
                default: return "进行中";
            }
        }

        private sealed class BufferedPanel : Panel
        {
            internal BufferedPanel() { DoubleBuffered = true; ResizeRedraw = true; }
        }
    }
}
