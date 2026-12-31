using System;

namespace nondara
{
    // A sample references two full drawings. Keep an exact cel as the anchor
    // when an alert, drag or window transition interrupts the current motion.
    internal struct CatSample
    {
        internal const int One = 1024;
        internal readonly int From, To, Weight;
        internal int Key { get { return Weight*2 < One ? From : To; } }
        internal int Id { get { return From<<18 | To<<10 | Weight; } }

        internal CatSample(int frame) : this(frame,frame,0) { }

        internal CatSample(int from,int to,int weight)
        {
            From=from; To=to; Weight=weight;
        }
    }

    // The authored times determine when each gesture happens. Spend a long
    // exposure approaching and easing out of its pose, preserving its center.
    // Frames are indexed by elapsed time, never accumulated timer intervals.
    internal sealed class KittenStrip
    {
        internal const int Fps = 30;
        private readonly CatSample[] samples;
        private readonly int loopStart;
        internal int Count { get { return samples.Length; } }

        internal static int Tick(double seconds)
        {
            return (int)(Math.Max(0,seconds)*Fps+1e-7);
        }

        internal static KittenStrip Action(CatPose pose, double duration, float distance=0)
        {
            if (pose==CatPose.Carry && double.IsPositiveInfinity(duration))
                return new KittenStrip(3.6,KittenFilm.Held,Tick(.4));
            bool idle=pose==CatPose.Idle;
            double length=idle ? 5.8 : duration;
            return new KittenStrip(length,t=>KittenFilm.Frame(pose,t,(float)(t/length),length,distance,true),idle ? 0 : -1);
        }

        internal KittenStrip(double seconds,Func<double,int> cel,int loop=-1)
        {
            loopStart=loop;
            int count=Math.Max(1,(int)Math.Ceiling(seconds*Fps-1e-7));
            samples=new CatSample[count];
            int begin=0,previous=0,frame=cel(0);
            samples[0]=new CatSample(frame);
            for (int n=1;n<=count;n++)
            {
                int next=n==count ? -1 : cel(n/(double)Fps);
                if (next==frame) continue;
                int key=n==count ? count-1 : begin==0 ? 0 : (begin+n-1)/2;
                int middle=KittenFilm.Passing(samples[previous].Key,frame);
                if (middle>=0 && key-previous>=2)
                {
                    int at=(previous+key)/2;
                    Fill(previous,at,middle,false);
                    previous=at;
                }
                Fill(previous,key,frame,next==samples[previous].Key);
                previous=key;
                begin=n;
                frame=next;
            }
        }

        // A flight has physical contacts at specific instants, unlike the
        // exposure lengths in a play sequence. Pin those poses to their ticks.
        internal KittenStrip(double seconds,int initial,Action<Action<double,int>> compose)
        {
            loopStart=-1;
            samples=new CatSample[Tick(seconds)+1];
            samples[0]=new CatSample(initial);
            int previous=0;
            compose((time,frame)=>{
                int end=Math.Min(Count-1,(int)Math.Round(time*Fps));
                if (end<=previous) return;
                Fill(previous,end,frame,false);
                previous=end;
            });
            Fill(previous,Count-1,samples[previous].Key,false);
        }

        private void Fill(int start,int end,int to,bool reverse)
        {
            int from=samples[start].Key;
            // Maintain momentum through consecutive drawings. Ease only into
            // changes of direction or long holds, not every frame of a stride.
            double ease=reverse ? .85 : Math.Min(.55,Math.Max(0,(end-start-5)*.075));
            for (int k=start+1;k<end;k++)
            {
                double t=(k-start)/(double)(end-start);
                double eased=t+ease*t*(1-t)*(2*t-1);
                samples[k]=from==to ? new CatSample(to) :
                    new CatSample(from,to,(int)Math.Round(eased*CatSample.One));
            }
            samples[end]=new CatSample(to);
        }

        internal CatSample At(double seconds)
        {
            int tick=Tick(seconds);
            if (tick>=Count) tick=loopStart<0 ? Count-1 : loopStart+(tick-loopStart)%(Count-loopStart);
            return samples[tick];
        }
    }
}
