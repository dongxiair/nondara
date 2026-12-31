using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace nondara
{
    internal enum Glyph
    {
        None, Home, Tasks, Desktop, Bell, Archive, Trash, Settings, Sun, Moon, Calendar, Book,
        Clock, Alert, Check, Add, Back, Next, Search, Close, Down, Edit, Arrow, Folder, Gantt,
        Paw, More, Power, EyeOff, Wallet, Journal
    }

    internal static partial class Ui
    {
        // A single 24-unit grid keeps the icon stroke consistent across Windows fonts and locales.
        internal static void Icon(Graphics g, Glyph glyph, float x, float y, float size, Color color)
        {
            if (glyph == Glyph.None) return;
            var state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(x, y);
            g.ScaleTransform(size / 24f, size / 24f);
            using (var pen = new Pen(color, 1.85f) {
                StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var dot = new SolidBrush(color))
            {
                switch (glyph)
                {
                    case Glyph.Paw:
                        g.FillEllipse(dot, 2, 8, 4, 5);
                        g.FillEllipse(dot, 7, 3, 4, 6);
                        g.FillEllipse(dot, 13, 3, 4, 6);
                        g.FillEllipse(dot, 18, 8, 4, 5);
                        using (var pad = new GraphicsPath())
                        {
                            pad.AddBezier(5,17, 5,15, 9,10, 12,10);
                            pad.AddBezier(12,10, 15,10, 19,15, 19,17);
                            pad.AddBezier(19,17, 19,23, 14,19, 12,19);
                            pad.AddBezier(12,19, 10,19, 5,23, 5,17);
                            g.FillPath(dot,pad);
                        }
                        break;
                    case Glyph.More:
                        for (int i=5;i<=19;i+=7) g.FillEllipse(dot,i-1.6f,10.4f,3.2f,3.2f);
                        break;
                    case Glyph.Power:
                        g.DrawArc(pen,3,3,18,18,-52,284);
                        g.DrawLine(pen,12,2,12,11);
                        break;
                    case Glyph.EyeOff:
                        g.DrawLine(pen,3,3,21,21);
                        g.DrawBezier(pen,10,5,15,4,20,7,22,12);
                        g.DrawLine(pen,22,12,20,15);
                        g.DrawBezier(pen,6,7,4,8,3,10,2,12);
                        g.DrawBezier(pen,2,12,5,19,12,21,17,17);
                        g.DrawArc(pen,9,9,6,6,45,180);
                        break;
                    case Glyph.Home:
                        for (int i = 0; i < 4; i++)
                            Outline(g, new RectangleF(2.5f + (i % 2) * 11, 2.5f + (i / 2) * 11, 8, 8), 2, color, pen.Width);
                        break;
                    case Glyph.Tasks:
                        for (int i = 5; i <= 19; i += 7)
                        {
                            g.DrawLine(pen, 10, i, 21, i);
                            g.DrawLines(pen, new[] { new Point(2, i), new Point(4, i + 2), new Point(7, i - 2) });
                        }
                        break;
                    case Glyph.Journal:
                        Outline(g, new RectangleF(4, 2.5f, 16, 19), 3, color, pen.Width);
                        g.DrawLine(pen, 8, 3, 8, 21);
                        g.DrawLine(pen, 11.5f, 8, 16.5f, 8);
                        g.DrawLine(pen, 11.5f, 12, 14.5f, 12);
                        break;
                    case Glyph.Gantt:
                        g.DrawLine(pen, 3, 3, 3, 21);
                        Fill(g, new RectangleF(6, 4, 10, 3.5f), 1.5f, color);
                        Fill(g, new RectangleF(12, 10, 10, 3.5f), 1.5f, color);
                        Fill(g, new RectangleF(8, 16, 10, 3.5f), 1.5f, color);
                        break;
                    case Glyph.Wallet:
                        g.DrawLines(pen, new[] { new Point(3, 8), new Point(3, 6), new Point(16, 2), new Point(17, 6) });
                        Outline(g, new RectangleF(3, 6, 18, 15), 3, color, pen.Width);
                        g.DrawArc(pen, 13, 11, 5, 5, 90, 180);
                        g.DrawLine(pen, 15.5f, 11, 21, 11);
                        g.DrawLine(pen, 15.5f, 16, 21, 16);
                        g.FillEllipse(dot, 15.5f, 12.5f, 2, 2);
                        break;
                    case Glyph.Book:
                        g.DrawBezier(pen, 2, 5, 5, 3.4f, 9, 3.5f, 12, 5.5f);
                        g.DrawBezier(pen, 12, 5.5f, 15, 3.5f, 19, 3.4f, 22, 5);
                        g.DrawLine(pen, 2, 5, 2, 19);
                        g.DrawLine(pen, 22, 5, 22, 19);
                        g.DrawLine(pen, 12, 5.5f, 12, 20);
                        g.DrawBezier(pen, 2, 19, 6, 17.6f, 9, 18, 12, 20);
                        g.DrawBezier(pen, 12, 20, 15, 18, 18, 17.6f, 22, 19);
                        break;
                    case Glyph.Desktop:
                        Outline(g, new RectangleF(2, 3.5f, 20, 13.5f), 2.5f, color, pen.Width);
                        g.DrawLine(pen, 12, 17, 12, 21);
                        g.DrawLine(pen, 8, 21, 16, 21);
                        break;
                    case Glyph.Bell:
                        g.DrawArc(pen, 5, 3, 14, 14, 180, 180);
                        g.DrawBezier(pen, 5, 10, 5, 16, 1, 17.5f, 4, 17.5f);
                        g.DrawBezier(pen, 19, 10, 19, 16, 23, 17.5f, 20, 17.5f);
                        g.DrawLine(pen, 4, 17.5f, 20, 17.5f);
                        g.DrawArc(pen, 9.5f, 17, 5, 5, 30, 120);
                        break;
                    case Glyph.Archive:
                        g.DrawEllipse(pen, 2, 2, 20, 20);
                        goto case Glyph.Check;
                    case Glyph.Check:
                        g.DrawLines(pen, new[] { new Point(7, 12), new Point(10, 15), new Point(17, 8) });
                        break;
                    case Glyph.Trash:
                        g.DrawLine(pen, 3, 6, 21, 6);
                        g.DrawLine(pen, 9, 2, 15, 2);
                        g.DrawLines(pen, new[] { new Point(5, 6), new Point(6, 21), new Point(18, 21), new Point(19, 6) });
                        g.DrawLine(pen, 10, 10, 10, 17);
                        g.DrawLine(pen, 14, 10, 14, 17);
                        break;
                    case Glyph.Settings:
                    case Glyph.Sun:
                        bool sun = glyph == Glyph.Sun;
                        g.DrawEllipse(pen, 8, 8, 8, 8);
                        if (!sun) g.DrawEllipse(pen, 3.5f, 3.5f, 17, 17);
                        g.TranslateTransform(12, 12);
                        if (!sun) pen.Width = 3;
                        for (int i = 0; i < 8; i++)
                        {
                            g.DrawLine(pen, 0, sun ? 7.5f : 8, 0, sun ? 10.5f : 9.5f);
                            g.RotateTransform(45);
                        }
                        break;
                    case Glyph.Moon:
                        g.DrawArc(pen, 2, 2, 20, 20, 12, 246);
                        g.DrawBezier(pen, 10, 2.3f, 6, 10, 14, 18, 21.8f, 14);
                        break;
                    case Glyph.Calendar:
                        Outline(g, new RectangleF(3, 5, 18, 16), 2.5f, color, pen.Width);
                        g.DrawLine(pen, 3, 10, 21, 10);
                        g.DrawLine(pen, 8, 2, 8, 7);
                        g.DrawLine(pen, 16, 2, 16, 7);
                        g.FillEllipse(dot, 7, 14, 2.5f, 2.5f);
                        break;
                    case Glyph.Clock:
                        g.DrawEllipse(pen, 2, 2, 20, 20);
                        g.DrawLines(pen, new[] { new Point(12, 6), new Point(12, 12), new Point(16, 14) });
                        break;
                    case Glyph.Alert:
                        g.DrawEllipse(pen, 2, 2, 20, 20);
                        g.DrawLine(pen, 12, 7, 12, 13);
                        g.FillEllipse(dot, 10.7f, 15.5f, 2.6f, 2.6f);
                        break;
                    case Glyph.Add:
                        g.DrawLine(pen, 4, 12, 20, 12);
                        g.DrawLine(pen, 12, 4, 12, 20);
                        break;
                    case Glyph.Back:
                    case Glyph.Next:
                    case Glyph.Down:
                        g.TranslateTransform(12, 12);
                        g.RotateTransform(glyph == Glyph.Back ? 180 : glyph == Glyph.Down ? 90 : 0);
                        g.DrawLines(pen, new[] { new Point(-3, -6), new Point(3, 0), new Point(-3, 6) });
                        break;
                    case Glyph.Search:
                        g.DrawEllipse(pen, 3, 3, 14.5f, 14.5f);
                        g.DrawLine(pen, 16, 16, 21, 21);
                        break;
                    case Glyph.Close:
                        g.DrawLine(pen, 5, 5, 19, 19);
                        g.DrawLine(pen, 5, 19, 19, 5);
                        break;
                    case Glyph.Edit:
                        g.DrawLines(pen, new[] { new Point(4, 20), new Point(5, 15), new Point(17, 3),
                            new Point(21, 7), new Point(9, 19), new Point(4, 20) });
                        g.DrawLine(pen, 14, 6, 18, 10);
                        break;
                    case Glyph.Arrow:
                        g.DrawLine(pen, 3, 12, 21, 12);
                        g.DrawLines(pen, new[] { new Point(15, 6), new Point(21, 12), new Point(15, 18) });
                        break;
                    case Glyph.Folder:
                        g.DrawPolygon(pen, new[] { new Point(2, 5), new Point(10, 5), new Point(13, 8),
                            new Point(22, 8), new Point(22, 20), new Point(2, 20) });
                        break;
                }
            }
            g.Restore(state);
        }
    }
}
