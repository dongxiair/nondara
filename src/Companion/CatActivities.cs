using System;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Drawing;

namespace nondara
{
    // The desktop, tray and settings portrait share a single repertoire.
    internal sealed class CatActivities
    {
        private static readonly CatPose[] Choices = {
            CatPose.Treat, CatPose.Drink, CatPose.Yarn, CatPose.Dance, CatPose.Roll, CatPose.Jump,
            CatPose.Knead, CatPose.Wash, CatPose.Stretch, CatPose.Rest, CatPose.Read, CatPose.Type
        };

        internal static string Name(CatPose pose)
        {
            switch (pose)
            {
                case CatPose.Treat: return "喂小鱼干";
                case CatPose.Drink: return "喝点水";
                case CatPose.Yarn: return "玩毛线球";
                case CatPose.Dance: return "跳支舞";
                case CatPose.Roll: return "翻肚皮";
                case CatPose.Jump: return "跳一跳";
                case CatPose.Knead: return "踩奶";
                case CatPose.Wash: return "洗脸";
                case CatPose.Stretch: return "伸懒腰";
                case CatPose.Rest: return "打个盹";
                case CatPose.Read: return "陪我看书";
                case CatPose.Type: return "陪我打字";
                case CatPose.Carry: return "抱起来";
                default: throw new ArgumentOutOfRangeException("pose");
            }
        }

        internal static double Seconds(CatPose pose)
        {
            return KittenFilm.ActivitySeconds(pose);
        }

        private sealed class MenuColors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Ui.Surface; } }
            public override Color MenuBorder { get { return Ui.Border; } }
            public override Color MenuItemSelected { get { return Ui.Highlight; } }
            public override Color MenuItemBorder { get { return Ui.Highlight; } }
            public override Color ImageMarginGradientBegin { get { return Ui.Surface; } }
            public override Color ImageMarginGradientMiddle { get { return Ui.Surface; } }
            public override Color ImageMarginGradientEnd { get { return Ui.Surface; } }
            public override Color SeparatorDark { get { return Ui.Border; } }
            public override Color SeparatorLight { get { return Ui.Surface; } }
        }

        internal static ToolStripDropDown Menu(Action<CatPose> play)
        {
            if (SystemInformation.HighContrast)
            {
                var list = new ContextMenuStrip();
                Fill(list,play);
                return list;
            }
            var grid = QuickMenu.Activities(Choices,play);
            AddThumbnails(grid,Ui.Px(44));
            return grid;
        }

        internal static void Fill(ToolStripDropDown menu, Action<CatPose> play)
        {
            if (!SystemInformation.HighContrast)
            {
                menu.Renderer = new ToolStripProfessionalRenderer(new MenuColors());
                menu.ForeColor = Ui.Ink;
            }
            foreach (var pose in Choices)
            {
                if (pose == CatPose.Yarn || pose == CatPose.Knead || pose == CatPose.Read)
                    menu.Items.Add(new ToolStripSeparator());
                var option = menu.Items.Add(Name(pose), null, delegate { play(pose); });
                option.Tag = pose;
            }
            AddThumbnails(menu,0);
        }

        private static void AddThumbnails(ToolStripDropDown menu, int tile)
        {
            // A tray click alone should not decode a dozen cels. Thumbnails
            // belong to this drop-down and are built only the first time it opens.
            menu.Opening += (sender,e) =>
            {
                if (e.Cancel || menu.Items[0].Image != null) return;
                int edge = tile>0 ? tile : Math.Min(SystemInformation.SmallIconSize.Height*2,
                    Math.Max(22,Screen.FromPoint(Cursor.Position).WorkingArea.Height/15));
                var size = new Size(edge,edge);
                menu.ImageScalingSize = size;
                foreach (ToolStripItem item in menu.Items)
                {
                    if (!(item.Tag is CatPose)) continue;
                    var pose = (CatPose)item.Tag;
                    var icon = new Bitmap(size.Width,size.Height);
                    using (var g = Graphics.FromImage(icon))
                        Calico.Paint(g,new Rectangle(Point.Empty,size),pose,0,pose == CatPose.Jump ? .765f : .5f,
                            false,true,0,Seconds(pose));
                    item.Image = icon;
                    item.Disposed += delegate { icon.Dispose(); };
                }
            };
        }

        internal static CatPose Touch(float x, float y, bool mirrored)
        {
            if (y < .54f) return CatPose.Pat;
            if ((mirrored ? 1-x : x) > .73f) return CatPose.Yarn;
            return y < .76f ? CatPose.Roll : CatPose.Knead;
        }

        // Draw without replacement, including when the position is locked.
        // Treats only come from the user. Quiet cats prefer stationary actions.
        private readonly List<CatPose> remaining = new List<CatPose>();
        private int previousLevel = -1;
        private bool previousLock;
        private CatPose last;

        internal CatPose Next(Random random, int level, bool locked)
        {
            if (remaining.Count == 0 || previousLevel != level || previousLock != locked)
            {
                previousLevel = level;
                previousLock = locked;
                remaining.Clear();
                foreach (var pose in Choices)
                {
                    if (pose == CatPose.Treat || (level < 2 && pose == CatPose.Dance)) continue;
                    if (level == 0 && (pose == CatPose.Jump || pose == CatPose.Roll ||
                        pose == CatPose.Yarn || pose == CatPose.Type)) continue;
                    remaining.Add(pose);
                }
                if (level > 0 && !locked)
                {
                    remaining.Add(CatPose.Walk);
                    remaining.Add(CatPose.Run);
                }
            }
            int i = random.Next(remaining.Count);
            if (remaining[i] == last && remaining.Count > 1) i = (i+1)%remaining.Count;
            last = remaining[i];
            remaining.RemoveAt(i);
            return last;
        }
    }
}
