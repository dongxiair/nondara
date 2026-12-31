using System;

namespace nondara
{
    internal enum CatPose
    {
        Idle, Curious, Pat, Stretch, Walk, Run, Jump, Rest, Notify, Urgent, Celebrate,
        Wash, Roll, Treat, Yarn, Knead, Drink, Read, Type, Carry, Dance
    }

    // Every index identifies a complete cel. Durations are exposures on a
    // timeline, so a late Windows timer tick never slows the action down.
    internal static partial class KittenFilm
    {
        internal static readonly string[] Pages = { "sit","breathe","wave","nap","stretch","hop","run","walk",
            "wash","roll","fish","yarn","knead","water","read","type","carry","dance","leap" };
        internal const int PerPage = 12;
        internal const int Sit = 0, Breathe = 12, Wave = 24, Nap = 36, Stretch = 48, Hop = 60, Run = 72, Walk = 84;
        internal const int Wash = 96, Roll = 108, Fish = 120, Yarn = 132, Knead = 144,
            Water = 156, Book = 168, Laptop = 180, Carry = 192, Dance = 204, Leap = 216;
        private static readonly int[] Still = new int[0];
        private static readonly int[] Blink = {1,3,2,2,3,1};
        private static readonly int[] Curious = {4,4,5,6,7,7,7,7,7,7,6,6,5,4,4};
        private static readonly int[] Purr = {0,1,3,2,9,10,10,10,9,2,8,8,8,2,3,1,0};
        private static readonly int[] Reach = {0,0,1,2,3,4,5,6,7,7,7,7,7,7,7,7,8,8,9,10,11,0};
        private static readonly int[] Greet = {0,1,2,3,4,5,5,5,6,6,7,7,7,7,6,6,5,5,6,7,7,8,8,8,9,10,11,11};
        private static readonly int[] Call = {0,1,2,3,4,5,6,6,7,7,6,6,5,5,4,5,6,6,6,7,7,6,5,4,3,2,1,0};
        private static readonly int[] Rise = {11,10,9,8,4,3,2,1,0};
        private static readonly int[] Approach = {0,1,2,3};
        private static readonly int[] SitDown = {3,2,1,0};
        private static readonly int[] Steps = {3,4,5,6,7,8,9,10,11,0,1,2};
        private static readonly int[] Bounds = {8,9,10,11,4,5,6,7};

        private static readonly int[] Lift = {0,1,2,3,4,4,5,5,6,6,7,7,5,5,4,4,5,8,9,10,10,11};
        private static readonly int[] Dangle = {5,5,5,6,6,6,6,5,5,5,4,4,4,4,5,5,7,5};

        internal static int Held(double seconds)
        {
            if (seconds < .4) return Carry + Math.Min(4,(int)(Math.Max(0,seconds)/.08));
            return Carry + Select(Dangle,(float)((seconds-.4)%3.2/3.2));
        }

        private static int Select(int[] sequence,float fraction)
        {
            int index = Math.Min(sequence.Length-1,Math.Max(0,(int)(fraction*sequence.Length)));
            return sequence[index];
        }

        // Time reserved for getting up and sitting is independent of distance.
        internal static float Travel(float phase,double duration)
        {
            float lead = Math.Min(.26f, .255f/(float)Math.Max(.01,duration));
            return Math.Min(1,Math.Max(0,(phase-lead)/(1-2*lead)));
        }

        internal static int Frame(CatPose pose,double seconds,float phase,double duration,float distance,bool play)
        {
            if (!play)
            {
                if (pose == CatPose.Celebrate) return Wave+8;
                if (pose == CatPose.Notify || pose == CatPose.Urgent) return Wave+(pose == CatPose.Urgent ? 6 : 5);
                return pose == CatPose.Pat ? Sit+2 : Sit;
            }
            // A short recall or a compact sample can still use the original
            // single gesture. Real activities play the full authored sequence.
            var routine = Activity(pose);
            if (routine!=null && duration*1000>=routine.Milliseconds) return routine.At(phase);
            switch (pose)
            {
                case CatPose.Carry: return Carry+Select(Lift,phase);
                case CatPose.Curious: return Sit+Select(Curious,phase);
                case CatPose.Pat: return Sit+Select(Purr,phase);
                case CatPose.Stretch: return Stretch+Select(Reach,phase);
                case CatPose.Notify: return phase >= .95f ? Sit+3 : Wave+Select(Greet,phase/.95f);
                case CatPose.Urgent: return Wave+Select(Call,phase);
                case CatPose.Jump: return Hop+Select(Jump,phase);
                case CatPose.Celebrate: return Hop+Select(Joy,phase);
                case CatPose.Rest:
                    float elapsed = phase*(float)duration;
                    float left = (float)duration-elapsed;
                    if (elapsed<1.65f) return Nap+Math.Min(11,(int)(elapsed/.1375f));
                    if (left<.92f) return Nap+Select(Rise,1-left/.92f);
                    return Nap+11;
                case CatPose.Walk:
                case CatPose.Run:
                    bool run = pose == CatPose.Run;
                    float lead = Math.Min(.26f,.255f/(float)Math.Max(.01,duration));
                    if (phase<lead) return Run+Select(Approach,phase/lead);
                    if (phase>=1-lead) return Run+Select(SitDown,1-(1-phase)/lead);
                    float travel = Travel(phase,duration);
                    int loops = Math.Max(1,(int)Math.Round(distance/(run ? 128f : 112f)));
                    float cycle = travel*loops;
                    return (run ? Run : Walk) + Select(run ? Bounds : Steps,cycle-(int)cycle);
                default:
                    if (routine!=null) return routine.At(phase);
                    double tick = seconds%5.8;
                    if (tick < .10) return Sit;
                    if (tick < 3.5) return Breathe + Math.Min(11,(int)(tick/3.5*12));
                    if (tick >= 4.42 && tick<4.79) return Sit+Select(Blink,(float)((tick-4.42)/.37));
                    return Sit;
            }
        }

        // Passing poses for the two big changes in head angle. The upright
        // drawing takes the kitten through the middle of a turn.
        internal static int Passing(int a,int b)
        {
            int first=Math.Min(a,b), last=Math.Max(a,b);
            if (first==Dance+4 && last==Dance+5) return Dance+6;
            if (first==Yarn+9 && last==Yarn+10) return Yarn+5;
            return -1;
        }

        // A short, authored return to the common seated pose if an interaction
        // interrupts a longer action. Notice controls are available immediately.
        internal static int[] ReturnFrom(int cel)
        {
            int n = cel%PerPage;
            switch (cel/PerPage*PerPage)
            {
                case Carry:
                    if (n>=3 && n<=8) return new[] {Carry+8,Carry+9,Carry+10,Carry+10,Carry+11};
                    if (n>0 && n<3) return new[] {Carry+1,Carry};
                    break;
                case Roll:
                    if (n>=4) return new[] {Roll+6,Roll+5,Roll+4,Roll+3,Roll+2,Roll+1,Roll};
                    if (n>0) return new[] {Roll+1,Roll};
                    break;
                case Yarn:
                    if (n>=5 && n<10) return new[] {Yarn+9,Yarn+10,Yarn+11};
                    if (n>0 && n<=4) return new[] {Yarn+2,Yarn+1,Yarn};
                    break;
                case Knead:
                    if (n>=8) return new[] {Knead+9,Knead+8,Knead+7,Knead+2,Knead+1};
                    if (n>=3) return new[] {Knead+5,Knead+2,Knead+1};
                    break;
                case Water:
                    if (n>=2 && n<=6) return new[] {Water+6,Water+7,Water+8,Water+11};
                    break;
                case Laptop:
                    if (n>=2 && n<11) return new[] {Laptop+3,Laptop+2,Laptop+11};
                    break;
                case Book:
                    if (n>=2 && n<11) return new[] {Book+9,Book+10,Book+11};
                    break;
                case Fish:
                case Wash:
                case Dance:
                    if (n>=2 && n<10) return new[] {cel-n+9,cel-n+10,cel-n+11};
                    break;
                case Walk:
                case Run:
                    if (cel>=Walk || n>2) return new[] {Run+3,Run+2,Run+1,Run};
                    return n>0 ? new[] {Run+1,Run} : Still;
                case Nap:
                    if (n>=8) return new[] {Nap+9,Nap+8,Nap+4,Nap+3,Nap+2,Nap+1};
                    if (n>2) return new[] {Nap+3,Nap+2,Nap+1};
                    break;
                case Stretch:
                    if (n>=4 && n<=9) return new[] {Stretch+9,Stretch+10,Stretch+11};
                    if (n==3) return new[] {Stretch+2,Stretch+1};
                    break;
                case Hop:
                    if (n>=3 && n<=8) return new[] {Hop+8,Hop+9,Hop+10,Hop+11};
                    break;
                case Wave:
                    if (n>=4 && n<=8) return new[] {Wave+5,Wave+4,Wave+3,Wave+2,Wave+1};
                    break;
                case Sit:
                    if (n==7 || n==6) return new[] {Sit+6,Sit+5};
                    break;
            }
            return Still;
        }
    }
}
