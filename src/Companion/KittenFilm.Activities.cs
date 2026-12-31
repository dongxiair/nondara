using System;

namespace nondara
{
    internal static partial class KittenFilm
    {
        // Each part plays at its own cadence. Share gestures, not the whole
        // action: the book opens once, and the laptop stays out between bursts.
        private sealed class Part
        {
            internal readonly int Milliseconds, Page;
            internal readonly int[] Cels;
            internal Part(int milliseconds, int page, params int[] cels)
            {
                Milliseconds = milliseconds;
                Page = page;
                Cels = cels;
            }
        }

        private sealed class Routine
        {
            private readonly Part[] parts;
            internal readonly int Milliseconds;
            internal Routine(params Part[] parts)
            {
                this.parts = parts;
                foreach (var part in parts) Milliseconds += part.Milliseconds;
            }

            internal int At(float phase)
            {
                float time = phase*Milliseconds;
                for (int i=0; ;i++)
                {
                    var part = parts[i];
                    if (time<part.Milliseconds || i==parts.Length-1)
                        return part.Page+Select(part.Cels,time/part.Milliseconds);
                    time -= part.Milliseconds;
                }
            }
        }

        // Gaze across the spread, lift a paw, turn a page, then look up.
        private static readonly Part Scan = new Part(2600,Book,3,3,3,4,4,4,4,3,3,4,4,4,5,5,5,5);
        private static readonly Part Turn = new Part(850,Book,5,6,6,7,7,8,9,9,9);
        private static readonly Part Study = new Part(3300,Book,9,9,4,4,4,4,3,3,3,3,3,4,4,5,5,5,5,5,4,4,4);
        private static readonly Part Glance = new Part(1850,Book,9,9,9,10,10,10,10,10,9,9,4,4,3);
        private static readonly Routine Reading = new Routine(
            new Part(1100,Book,0,0,1,1,1,2,2,3,3),
            Scan,Turn, Study,Turn, Glance,Scan,Turn, Study,
            new Part(1600,Book,4,4,3,3,3,4,4,5,5,5,5),
            Turn, Glance,Scan,Turn, Study,
            new Part(1650,Book,4,4,5,5,9,9,10,10,10,10,10,11,11,11));

        // Alternate the two paw contacts. A nod belongs to a pause between
        // words, not to every keystroke.
        private static readonly Part Keys = new Part(1800,Laptop,3,4,3,4,4,3,4,3,3,4,3);
        private static readonly Part Edit = new Part(1450,Laptop,8,9,9,8,4,3,4,3,4,8);
        private static readonly Part Pause = new Part(1650,Laptop,8,8,7,7,7,7,7,8,8,3);
        private static readonly Part Wink = new Part(1100,Laptop,4,5,6,6,5,4,3);
        private static readonly Routine Typing = new Routine(
            new Part(850,Laptop,0,1,1,2,2,3),
            Keys,Wink,Edit,Pause, Keys,Edit,Keys,Pause,
            new Part(1350,Laptop,8,8,9,9,10,10,10,10,9,9,8),
            Edit,Keys,Wink,Pause, Keys,Edit,Pause, Keys,Wink,
            new Part(1300,Laptop,8,9,10,10,10,9,3,2,2,1,1,11));

        // Long holds while asleep are broken by small shifts of the head.
        private static readonly Part Doze = new Part(6500,Nap,11,11,11,11,10,10,11,11,11,11,11,11,10,11,11,11);
        private static readonly Routine Sleeping = new Routine(
            new Part(1650,Nap,0,1,2,3,4,5,6,7,8,9,10,11), Doze,
            new Part(7400,Nap,11,11,10,9,9,10,10,11,11,11,11,11,10,11,11,11,11,11,11),
            Doze, new Part(6600,Nap,11,11,11,11,10,10,9,8,8,9,9,10,11,11,11,11,11,11,11),
            new Part(1350,Nap,11,10,9,8,4,3,2,1,0));

        private static readonly Routine Feeding = new Routine(
            new Part(850,Fish,0,0,1,1,2,2,2), new Part(1250,Fish,2,2,3,3,3,2,2,2,3,3),
            new Part(1100,Fish,4,4,4,5,5,5,5,5,5), new Part(1450,Fish,5,5,6,7,7,6,6,7,6,6,5),
            new Part(1100,Fish,5,5,5,5,6,6,7,7), new Part(1250,Fish,6,7,7,6,7,7,8,8,8),
            new Part(1300,Fish,8,8,9,9,9,10,10,10,9,9), new Part(1700,Fish,9,10,10,10,11,11,11,11,11));

        private static readonly Routine Drinking = new Routine(
            new Part(1050,Water,0,0,1,1,2,3,3,3), new Part(1650,Water,4,5,5,4,4,5,4,4,5,5,4,5,5,4,5),
            new Part(1450,Water,5,6,6,7,7,7,7,8,8,8), new Part(1050,Water,9,9,8,8,8,2,3,3),
            new Part(1900,Water,3,4,4,5,5,4,5,4,4,5,4,5,5,4,5,4,4,5),
            new Part(1450,Water,5,4,5,5,6,6,6,7,7,7,8,8), new Part(1450,Water,8,9,9,9,10,10,10,11,11,11));

        private static readonly Routine Playing = new Routine(
            new Part(1350,Yarn,0,0,1,2,2,1,2,3,3), new Part(1150,Yarn,3,2,1,2,3,3,4,4),
            new Part(1550,Yarn,4,4,5,5,6,6,7,7,8), new Part(1350,Yarn,8,8,7,7,6,7,8,8),
            new Part(1400,Yarn,8,8,7,7,6,6,9,9), new Part(1450,Yarn,9,9,6,6,7,7,6,9),
            new Part(1750,Yarn,9,9,5,5,10,10,10,11,11));

        // Pass through the centered, two-paws-up drawing between the opposite
        // tilts. Let the kitten settle on each beat before changing direction.
        private static readonly Routine Dancing = new Routine(
            new Part(750,Dance,0,1,1,2,2,3,3), new Part(1350,Dance,3,4,4,3,6,7,8,8),
            new Part(1550,Dance,8,7,6,4,4,3,6,5,5), new Part(1150,Dance,5,6,3,2,2,3,3),
            new Part(1250,Dance,3,6,7,8,8,7,6), new Part(1300,Dance,6,4,4,6,5,5,6,3),
            new Part(1550,Dance,3,4,4,6,7,8,8,7,6), new Part(1100,Dance,6,9,9,10,10,11,11));

        private static readonly Routine Rolling = new Routine(
            new Part(1500,Roll,0,1,2,3,3,3,4,4,5,5,6,6), new Part(1350,Roll,7,8,8,8,8,8,7,7,7),
            new Part(1350,Roll,7,9,9,10,10,9,9,7,7,8), new Part(1600,Roll,8,8,8,7,7,6,11,11,11,6),
            new Part(1350,Roll,7,7,9,9,10,10,9,7,8,8), new Part(1350,Roll,8,8,8,8,7,7,6,6,11,11),
            new Part(1500,Roll,11,11,5,5,4,4,3,3,2,1,1,0));

        // Playful hops alternate with looking up and gathering for the next
        // bounce. Recalls and point-to-point travel use their own short timing.
        private static readonly int[] Jump = {0,1,2,2,1,3,4,5,5,8,9,10,10,11,0};
        private static readonly int[] Joy = {0,1,2,2,1,3,4,5,6,7,6,5,8,9,10,10,11,0};
        private static readonly Routine Bouncing = new Routine(
            new Part(850,Sit,0,0,4,5,5,4), new Part(1450,Hop,Jump),
            new Part(1000,Sit,0,1,3,2,3,1,0,0,4), new Part(1400,Hop,Joy),
            new Part(1500,Hop,Jump), new Part(1200,Sit,0,4,5,6,7,7,6,5,4,0),
            new Part(1600,Hop,Joy), new Part(1000,Sit,0,1,3,2,8,8,2,3,1,0));

        private static readonly Part Press = new Part(1450,Knead,3,4,5,6,6,5,4,3);
        private static readonly Routine Kneading = new Routine(
            new Part(900,Knead,0,1,2,2,2,3,3), Press, Press,
            new Part(1100,Knead,3,3,4,5,6,5,7,7,7), Press,
            new Part(1250,Knead,3,4,4,5,6,6,5,7,7,8,8),
            new Part(1400,Knead,8,9,9,10,11,11,11,11,11,10),
            new Part(1000,Knead,9,8,8,7,6,5,4,3,2,1,0));

        private static readonly Part Clean = new Part(1550,Wash,2,3,4,5,6,7,8,9,6,5);
        private static readonly Routine Washing = new Routine(
            new Part(900,Wash,0,1,1,1,2,2,3), Clean,
            new Part(1300,Wash,4,4,3,3,4,5,6,6,7,8,8,9), new Part(1100,Wash,9,9,8,8,8,9,9,6,5),
            new Part(1300,Wash,4,4,3,4,4,3,3,2,2,2), Clean,
            new Part(1150,Wash,4,4,5,6,7,8,8,8,9,9), new Part(1150,Wash,9,9,9,10,10,10,11,11,11));

        private static readonly Routine Stretching = new Routine(
            new Part(1800,Stretch,0,0,1,1,2,2,2,3,3,4,4,4),
            new Part(1700,Stretch,5,5,6,6,7,7,7,7,8,8,8),
            new Part(1200,Stretch,7,7,6,6,5,5,4,4,4), new Part(1700,Stretch,4,4,5,6,6,7,7,7,8,8,8),
            new Part(1850,Stretch,8,7,7,8,8,8,8,9,9,9,9), new Part(1750,Stretch,9,9,10,10,10,11,11,11,11));

        private static readonly Routine Cuddling = new Routine(
            new Part(1450,Sit,0,1,3,2,9,10,10,9,2,8),
            new Part(1700,Sit,2,2,8,8,8,11,11,11,11,8,8,2),
            new Part(1400,Sit,2,9,10,10,10,9,2),
            new Part(1250,Sit,3,1,0,0,0,1,3,2,2), new Part(1550,Sit,2,9,10,10,10,9,2,8,8,8,11,11),
            new Part(1550,Sit,11,11,8,8,2,9,9,10,10,9,2,2), new Part(1100,Sit,8,8,2,2,2,3,1,0,0));

        private static readonly Routine Watching = new Routine(
            new Part(1650,Sit,4,4,5,6,7,7,7,7,7,7,6,6,5,4,4),
            new Part(1100,Sit,4,0,0,0,1,3,2,3,1,0), new Part(2200,Breathe,0,1,2,3,4,5,6,7,8,9,10,11),
            new Part(1850,Sit,0,4,5,5,5,5,6,6,7,7,7,7,7),
            new Part(1300,Sit,7,7,6,5,5,4,4,0,0), new Part(1900,Sit,0,0,0,1,3,2,3,1,0,0,0,0));

        private static Routine Activity(CatPose pose)
        {
            switch (pose)
            {
                case CatPose.Read: return Reading;
                case CatPose.Type: return Typing;
                case CatPose.Rest: return Sleeping;
                case CatPose.Treat: return Feeding;
                case CatPose.Drink: return Drinking;
                case CatPose.Yarn: return Playing;
                case CatPose.Dance: return Dancing;
                case CatPose.Roll: return Rolling;
                case CatPose.Jump: return Bouncing;
                case CatPose.Knead: return Kneading;
                case CatPose.Wash: return Washing;
                case CatPose.Stretch: return Stretching;
                case CatPose.Pat: return Cuddling;
                case CatPose.Curious: return Watching;
                default: return null;
            }
        }

        internal static double ActivitySeconds(CatPose pose)
        {
            if (pose==CatPose.Carry) return 2.4; // Preview only. Actual dragging ends on release.
            var routine = Activity(pose);
            if (routine==null) throw new ArgumentOutOfRangeException("pose");
            return routine.Milliseconds/1000d;
        }
    }
}
