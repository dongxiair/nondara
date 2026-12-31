using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;

namespace nondara
{
    internal static class DialFonts
    {
        internal const string DefaultText = "Microsoft YaHei UI";
        internal const string DefaultNumber = "Segoe UI";
        internal static readonly string[] Names = Installed();

        private static string[] Installed()
        {
            var faces = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var collection = new InstalledFontCollection())
            {
                foreach (var family in collection.Families)
                using (family)
                {
                    var name = family.Name;
                    if (name.StartsWith("@",StringComparison.Ordinal) ||
                        !family.IsStyleAvailable(FontStyle.Regular) || !family.IsStyleAvailable(FontStyle.Bold)) continue;
                    // Symbol fonts map digits or letters to pictures.
                    string english = family.GetName(1033).ToLowerInvariant();
                    if (english.Contains("dings") || english.Contains("symbol") || english.Contains("emoji") ||
                        english.Contains("icon") || english.Contains("mdl2") || english == "marlett") continue;
                    faces.Add(name);
                }
            }
            var common = new[] { DefaultText, "微软雅黑", "HarmonyOS Sans SC", "Noto Sans SC", "等线", "楷体", "宋体",
                "黑体", "Noto Serif SC", DefaultNumber, "Segoe UI Semibold", "Bahnschrift", "Arial", "Consolas" };
            return common.Where(faces.Contains).Concat(faces.OrderBy(s=>s,StringComparer.CurrentCultureIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        internal static string Resolve(string name, string fallback)
        {
            return !String.IsNullOrEmpty(name) && Array.IndexOf(Names,name)>=0 ? name : fallback;
        }

        internal static FontFamily Open(string name, string fallback)
        {
            try { return new FontFamily(Resolve(name,fallback)); }
            catch (ArgumentException) { return FontFamily.GenericSansSerif; }
        }
    }

    internal static partial class WidgetFace
    {
        // The path is shared by the fill and the outline. At desktop size it is
        // important not to blend several offset copies of the tiny text together.
        private sealed class DialLettering : IDisposable
        {
            private readonly FontFamily text, digits;
            private readonly FontStyle weight;
            private readonly int strength;
            private readonly DialGold textGold, numberGold;
            private readonly GoldSparkles sparkles;
            internal readonly float Scale;
            internal readonly Color Ink, Number, Detail;

            internal DialLettering(AppData settings, Appearance colors, int contrast, GoldSparkles sparkles)
            {
                var options = settings == null || settings.DialText == null ? new DialTypography() : settings.DialText;
                text = DialFonts.Open(options.TextFont,DialFonts.DefaultText);
                digits = DialFonts.Open(options.NumberFont,DialFonts.DefaultNumber);
                weight = options.Bold ? FontStyle.Bold : FontStyle.Regular;
                Scale = options.Scale / 100f;
                Color chosen;
                bool customText = TryColor(options.TextColor,out chosen);
                Ink = customText ? chosen : colors.Text;
                Detail = customText ? Ink : Mix(colors.Accent,Ink,.26 + .28 * contrast / 100d);
                bool customNumber = TryColor(options.NumberColor,out chosen);
                Number = customNumber ? chosen : colors.Text;
                textGold=DialGold.Find(options.TextFinish);
                numberGold=DialGold.Find(options.NumberFinish);
                this.sparkles=sparkles;
                if (textGold!=null) Ink=Detail=textGold.Light;
                if (numberGold!=null) Number=numberGold.Light;
                strength = options.Outline ? Math.Max(contrast,customText || customNumber || options.HasGold ? 90 : 35) : 0;
            }

            private static double Linear(byte value)
            {
                double v = value/255d;
                return v <= .04045 ? v/12.92 : Math.Pow((v+.055)/1.055,2.4);
            }

            private static Color Edge(Color color)
            {
                double luminance = .2126*Linear(color.R) + .7152*Linear(color.G) + .0722*Linear(color.B);
                return luminance > .18 ? Color.FromArgb(9,15,32) : Color.White;
            }

            internal float Measure(Graphics g, string value, float size)
            {
                using (var font = new Font(text,size*Scale,weight,GraphicsUnit.Pixel))
                    return g.MeasureString(value,font).Width;
            }

            internal void Draw(Graphics g, string value, float size, Color ink, RectangleF band,
                bool numeric = false, bool trim = false, bool headline = false)
            {
                if (String.IsNullOrWhiteSpace(value) || band.Width < 1 || band.Height < 1) return;
                using (var glyphs = new GraphicsPath(FillMode.Winding))
                using (var format = (StringFormat)StringFormat.GenericTypographic.Clone())
                {
                    format.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
                    format.Trimming = trim ? StringTrimming.EllipsisCharacter : StringTrimming.None;
                    float em = size * Scale;
                    var layout = new RectangleF(0,0,trim ? band.Width : 0,0);
                    glyphs.AddString(value,numeric ? digits : text,(int)weight,em,layout,format);
                    if (glyphs.PointCount==0) return;
                    var box = glyphs.GetBounds();
                    if (box.Width<=0 || box.Height<=0) return;
                    // Keep the same fixed slots at every font size. Only titles
                    // may ellipsize. Every digit of a time must stay visible.
                    float fit = Math.Min(1,Math.Min(band.Width/box.Width,band.Height/box.Height));
                    float x = band.Left + (band.Width-box.Width*fit)/2 - box.Left*fit;
                    float y = band.Top + (band.Height-box.Height*fit)/2 - box.Top*fit;
                    using (var transform = new Matrix(fit,0,0,fit,x,y)) glyphs.Transform(transform);
                    var gold=numeric ? numberGold : textGold;
                    if (strength>0)
                    {
                        var edge = gold==null ? Edge(ink) : Color.FromArgb(30,33,55);
                        float width = Fit(em*fit*.118f,2.35f,4.6f);
                        if (gold!=null && headline) width*=.73f;
                        using (var pen = new Pen(Color.FromArgb(strength*45/100,edge),width*(gold==null ? 1.9f : 2.15f)) { LineJoin=LineJoin.Round })
                        {
                            g.DrawPath(pen,glyphs);
                            pen.Width = width;
                            pen.Color = Color.FromArgb(strength*(gold!=null && headline ? 193 : 238)/100,edge);
                            g.DrawPath(pen,glyphs);
                        }
                    }
                    if (gold==null)
                    {
                        using (var brush = new SolidBrush(ink)) g.FillPath(brush,glyphs);
                    }
                    else
                    {
                        box=glyphs.GetBounds();
                        gold.Paint(g,glyphs,box,headline && box.Height>=19);
                        if (headline && sparkles!=null) sparkles.Add(glyphs,box,numeric);
                    }
                }
            }

            public void Dispose() { text.Dispose(); digits.Dispose(); }
        }
    }
}
