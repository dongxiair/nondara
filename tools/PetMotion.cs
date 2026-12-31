using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using nondara;

// Offline motion estimation for the existing animation sheets. Match full
// drawings in both directions about the midpoint of a pair. Luminance tracks
// interior markings and a separate coverage channel tracks the silhouette.
internal static class PetMotion
{
    private const int Pad = 56, Step = 4;
    private sealed class Level
    {
        internal readonly int Width, Height, Pitch;
        internal readonly int[] Luma, Alpha;
        internal Level(int width,int height)
        {
            Width=width; Height=height; Pitch=width+2*Pad;
            Luma=new int[Pitch*(height+2*Pad)];
            Alpha=new int[Luma.Length];
        }
        internal int Index(int x,int y) { return (y+Pad)*Pitch+x+Pad; }
        internal Level Smaller()
        {
            var small = new Level((Width+1)/2,(Height+1)/2);
            for(int y=0;y<small.Height;y++)
            for(int x=0;x<small.Width;x++)
            {
                int a=Index(x*2,y*2), b=a+Pitch, c=small.Index(x,y);
                small.Luma[c]=(Luma[a]+Luma[a+1]+Luma[b]+Luma[b+1]+2)/4;
                small.Alpha[c]=(Alpha[a]+Alpha[a+1]+Alpha[b]+Alpha[b+1]+2)/4;
            }
            return small;
        }
    }

    private static readonly List<Level[]> Pictures = new List<Level[]>();
    internal static void Add(Bitmap image)
    {
        var levels=new Level[4];
        var full=levels[0]=new Level(image.Width,image.Height);
        var data=image.LockBits(new Rectangle(Point.Empty,image.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
        try
        {
            var row=new int[image.Width];
            for(int y=0;y<image.Height;y++)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0,data.Stride*y),row,0,row.Length);
                for(int x=0;x<row.Length;x++)
                {
                    int v=row[x], p=full.Index(x,y);
                    full.Luma[p]=((v>>16&255)+2*(v>>8&255)+(v&255))/4;
                    full.Alpha[p]=(int)((uint)v>>24);
                }
            }
        }
        finally { image.UnlockBits(data); }
        for (int i=1;i<levels.Length;i++) levels[i]=levels[i-1].Smaller();
        Pictures.Add(levels);
    }

    // A sparse grid at four pyramid levels keeps all searches local. Only
    // the final grid is shipped, at 1/16-pixel displacement precision.
    private sealed class Field
    {
        internal readonly int Width, Height;
        internal readonly float[] X,Y;
        internal Field(Level image)
        {
            Width=(image.Width+Step-1)/Step+1;
            Height=(image.Height+Step-1)/Step+1;
            X=new float[Width*Height]; Y=new float[X.Length];
        }
        internal float Predict(float[] values,int x,int y)
        {
            int i=(y/2)*Width+x/2, j=i+(x&1), k=(y&1)*Width;
            return .5f*(values[i]+values[j]+values[i+k]+values[j+k]);
        }
        internal void Regularize(float[] v)
        {
            var temp = new float[v.Length];
            for(int y=0;y<Height;y++)
            for(int x=0;x<Width;x++)
            {
                int n=y*Width+x;
                float sum=3*v[n], weight=3;
                for(int j=Math.Max(0,y-1);j<=Math.Min(Height-1,y+1);j++)
                for(int i=Math.Max(0,x-1);i<=Math.Min(Width-1,x+1);i++)
                {
                    float value=v[j*Width+i], delta=v[n]-value;
                    float w=.42f+.58f/(1+.1f*delta*delta);
                    sum+=value*w; weight+=w;
                }
                temp[n]=sum/weight;
            }
            Array.Copy(temp,v,temp.Length);
        }
    }

    private static int Error(Level a,Level b,int center,int x,int y)
    {
        int shift=y*a.Pitch+x, begin=center-4*a.Pitch-4;
        int cost=0;
        for(int row=0;row<9;row++,begin+=a.Pitch)
        {
            int l=begin-shift, r=begin+shift;
            for(int i=0;i<9;i++,l++,r++)
            {
                int gray=a.Luma[l]-b.Luma[r], cover=a.Alpha[l]-b.Alpha[r];
                cost+=(gray<0 ? -gray : gray)+(cover<0 ? -cover : cover)/2;
            }
        }
        return cost;
    }

    private static float Refine(int low,int mid,int high)
    {
        int curve=low+high-2*mid;
        return curve<=0 ? 0 : Math.Max(-.5f,Math.Min(.5f,.5f*(low-high)/curve));
    }

    // Eyes, nose and ear tips in the 260 x 240 registered drawings. Only
    // needed for large changes in angle or a paw crossing the face. Each
    // landmark is shared by all the entrances and exits of that pose.
    private static readonly Dictionary<int,int[]> Face = new Dictionary<int,int[]> {
        {57,new[]{72,131,113,134,90,143,66,70,141,70}},
        {58,new[]{83,117,125,119,102,130,66,52,145,47}},
        {59,new[]{97,100,142,100,119,112,77,34,166,32}},
        {61,new[]{96,114,142,113,120,125,68,47,166,47}},
        {62,new[]{92,146,141,145,117,158,60,81,173,79}},
        {63,new[]{101,95,146,94,124,105,74,32,171,32}},
        {65,new[]{101,64,146,57,126,70,67,10,154,5}},
        {66,new[]{98,66,150,56,127,70,65,17,158,5}},
        {108,new[]{97,110,143,101,122,120,67,39,149,20}},
        {109,new[]{84,144,130,136,110,154,55,69,140,52}},
        {110,new[]{77,171,121,160,101,180,40,100,127,76}},
        {111,new[]{80,189,121,163,109,189,21,139,102,87}},
        {112,new[]{79,179,115,151,106,174,19,128,85,81}},
        {113,new[]{83,179,112,146,109,167,15,147,75,84}},
        {114,new[]{71,180,93,144,94,161,10,171,53,97}},
        {115,new[]{66,191,77,151,84,168,10,197,30,117}},
        {117,new[]{76,176,93,139,100,156,17,175,41,98}},
        {119,new[]{73,170,99,135,96,158,14,161,53,82}},
        {121,new[]{99,100,146,96,123,111,72,26,162,22}},
        {122,new[]{93,119,137,113,116,132,59,37,153,25}},
        {123,new[]{89,164,129,159,109,177,49,72,139,56}},
        {124,new[]{96,107,142,100,119,116,65,37,161,29}},
        {125,new[]{98,110,143,100,122,119,59,44,158,24}},
        {135,new[]{102,133,135,121,121,140,50,71,130,33}},
        {136,new[]{90,155,128,146,110,165,41,92,125,57}},
        {137,new[]{100,135,134,114,124,133,33,99,121,36}},
        {138,new[]{90,158,115,129,114,147,21,139,82,61}},
        {139,new[]{82,152,102,119,105,135,18,147,57,73}},
        {140,new[]{81,146,114,111,106,130,19,135,66,62}},
        {141,new[]{96,143,121,116,122,132,25,119,74,50}},
        {142,new[]{86,146,123,137,107,155,44,72,124,50}},
        {143,new[]{101,102,142,93,123,110,70,35,150,21}},
        {158,new[]{92,136,132,131,112,147,52,53,152,43}},
        {159,new[]{86,166,126,161,107,177,41,73,143,64}},
        {172,new[]{97,126,139,119,120,135,59,50,155,32}},
        {173,new[]{118,121,154,107,142,124,55,61,148,24}},
        {177,new[]{115,121,151,104,139,122,46,72,136,19}},
        {202,new[]{96,125,143,121,120,137,68,50,159,45}},
        {203,new[]{105,101,149,99,128,111,77,30,166,30}},
        {207,new[]{104,96,148,99,125,108,78,33,175,32}},
        {208,new[]{108,92,152,104,127,107,102,30,187,48}},
        {210,new[]{105,90,150,86,127,98,77,32,164,27}},
        {211,new[]{103,98,142,80,128,96,54,58,133,23}},
        {212,new[]{103,107,146,85,128,100,48,66,128,23}}
    };

    // A patch search can mistake one eye for the other during a turn, or
    // match a raised paw to the chin. These correspondences disambiguate
    // just those fast passages in the registered artwork. Each group gives
    // the same feature in both drawings (x0,y0,x1,y1) and its search radius.
    private static int[] Guides(int a,int b)
    {
        const int run=KittenFilm.Run,leap=KittenFilm.Leap;
        if (a==KittenFilm.Sit && b==run) return new[] {
            102,92,79,99,36, 149,92,116,94,43, 127,106,92,110,39,
            78,26,95,28,32, 168,25,137,22,44, 115,150,114,151,32 };
        if (a==run && b==run+1) return new[] {
            64,96,60,94,36, 78,99,67,94,22, 66,118,57,112,30, 67,79,62,77,25,
            116,94,83,91,46, 92,110,57,101,23, 138,23,121,22,42, 114,151,93,148,31 };
        if (a==run+1 && b==run+2) return new[] {
            83,91,56,109,47, 121,22,103,48,46, 93,148,76,164,36,
            215,177,199,88,42, 211,199,211,133,40, 184,207,194,165,38 };
        if (a==leap+1 && b==leap+2) return new[] {
            52,145,57,93,56, 69,195,65,147,34, 71,214,54,174,36, 97,214,74,182,40 };
        if (a==leap+2 && b==leap+3) return new[] {
            57,93,60,65,51, 54,174,19,106,38, 74,182,36,122,42, 188,215,214,217,35 };
        if (a==leap+4 && b==leap+5) return new[] {
            52,62,36,91,48, 19,106,32,153,31, 39,119,52,163,38, 217,211,230,187,34 };
        if (a==leap+6 && b==leap+7) return new[] {
            39,101,46,127,43, 83,178,59,195,36, 239,96,231,51,45 };
        if (a==leap+9 && b==leap+10) return new[] {
            51,153,44,151,42, 195,153,181,201,51, 209,31,212,58,42 };
        int[] from,to;
        if (!Face.TryGetValue(a,out from) || !Face.TryGetValue(b,out to)) return null;
        var points=new List<int>(35);
        for (int i=0;i<from.Length;i+=2)
            points.AddRange(new[] {from[i],from[i+1],to[i],to[i+1],i==4 ? 36 : 51});
        if (a==KittenFilm.Stretch+9 && b==a+1)
            points.AddRange(new[] {166,63,186,110,39, 195,91,203,142,40, 58,214,81,213,30});
        if (a==KittenFilm.Hop+1 && b==a+1)
            points.AddRange(new[] {196,157,197,139,38, 113,168,114,199,31});
        if (a==KittenFilm.Hop+5 && b==a+1)
            points.AddRange(new[] {97,127,91,106,33, 140,131,162,103,34});
        if (a==KittenFilm.Roll+7 && b==KittenFilm.Roll+9)
            points.AddRange(new[] {128,144,140,109,40, 114,202,119,190,27, 176,124,186,143,31});
        if (a==KittenFilm.Fish+2 && b==a+1)
            points.AddRange(new[] {121,161,120,194,29, 120,213,120,213,22});
        if (a==KittenFilm.Fish+3 && b==a+1)
            points.AddRange(new[] {120,214,124,137,21, 119,194,122,161,20});
        if (a==KittenFilm.Yarn+4 && b==a+1)
            points.AddRange(new[] {86,203,120,175,29, 190,107,203,154,31});
        if (a==KittenFilm.Yarn+10 && b==a+1)
            points.AddRange(new[] {196,119,206,174,43, 215,146,213,195,35, 98,204,121,204,25});
        if (a==KittenFilm.Carry+10 && b==a+1)
            points.AddRange(new[] {196,141,202,177,41, 211,162,211,191,33});
        if (a==KittenFilm.Dance+6 && b==a+1)
            points.AddRange(new[] {87,134,104,157,32, 168,134,174,115,31});
        return points.ToArray();
    }

    private static void Guide(int[] hints,int level,int x,int y,ref float u,ref float v)
    {
        float scale=1<<level,dx=0,dy=0,total=0,strength=0;
        for (int k=0;k<hints.Length;k+=5)
        {
            float px=(x*scale-(hints[k]+hints[k+2])*.5f)/hints[k+4];
            float py=(y*scale-(hints[k+1]+hints[k+3])*.5f)/hints[k+4];
            float r=px*px+py*py;
            if (r>=1) continue;
            float w=(1-r)*(1-r)/(.06f+r);
            dx+=(hints[k+2]-hints[k])*w;
            dy+=(hints[k+3]-hints[k+1])*w;
            total+=w;
            strength=Math.Max(strength,1-r);
        }
        if (total<=0) return;
        u+=(dx/(2*scale*total)-u)*strength;
        v+=(dy/(2*scale*total)-v)*strength;
    }

    private static byte[] Estimate(int pair)
    {
        Level[] left=Pictures[pair>>8], right=Pictures[pair&255];
        var hints=Guides(pair>>8,pair&255);
        Field field=null;
        for(int level=left.Length-1;level>=0;level--)
        {
            var a=left[level]; var b=right[level];
            var prev=field;
            field=new Field(a);
            int range=prev==null ? 3 : 2;
            int elasticity=prev==null ? 105 : 265;
            for(int j=0;j<field.Height;j++)
            for(int i=0;i<field.Width;i++)
            {
                int center=a.Index(i*Step,j*Step);
                float u=prev==null ? 0 : prev.Predict(prev.X,i,j);
                float v=prev==null ? 0 : prev.Predict(prev.Y,i,j);
                if (hints!=null) Guide(hints,level,i*Step,j*Step,ref u,ref v);
                int cx=(int)Math.Round(u),cy=(int)Math.Round(v);
                int best=int.MaxValue,bx=0,by=0,cost=0;
                int limit=hints==null ? 30 : 46;
                for(int y=Math.Max(-limit,cy-range);y<=Math.Min(limit,cy+range);y++)
                for(int x=Math.Max(-limit,cx-range);x<=Math.Min(limit,cx+range);x++)
                {
                    float dx=x-u,dy=y-v;
                    int error=Error(a,b,center,x,y);
                    int score=error+(int)(elasticity*(dx*dx+dy*dy));
                    if(score<best) { best=score; bx=x; by=y; cost=error; }
                }
                int n=j*field.Width+i;
                field.X[n]=bx+Refine(Error(a,b,center,bx-1,by),cost,Error(a,b,center,bx+1,by));
                field.Y[n]=by+Refine(Error(a,b,center,bx,by-1),cost,Error(a,b,center,bx,by+1));
            }
            for (int pass=0;pass<(level==0 ? 4 : level==1 ? 2 : 1);pass++)
            {
                field.Regularize(field.X);
                field.Regularize(field.Y);
            }
        }
        using(var bytes=new MemoryStream())
        {
            using(var zip=new DeflateStream(bytes,CompressionMode.Compress,true))
            using(var writer=new BinaryWriter(zip))
                for(int n=0;n<field.X.Length;n++)
                {
                    writer.Write((short)Math.Round(field.X[n]*32));
                    writer.Write((short)Math.Round(field.Y[n]*32));
                }
            return bytes.ToArray();
        }
    }

    // Include nonconsecutive pairs actually used in the timelines, e.g.
    // alternating paws. Separate props and unrelated actions are never mixed.
    internal static void Write(BinaryWriter writer)
    {
        var pairs = new SortedSet<int>();
        Action<int,int> connect=(a,b)=>{
            int first=Math.Min(a,b),last=Math.Max(a,b);
            // Breathing, a front-facing bounce and waving each meet the
            // seated sequence at a matching upright drawing.
            bool seated=first<KittenFilm.Breathe && (last<KittenFilm.Wave ||
                last==KittenFilm.Hop || last==KittenFilm.Hop+11 || last==KittenFilm.Wave+11);
            if (a!=b && (a/KittenFilm.PerPage==b/KittenFilm.PerPage || seated))
            {
                int middle=KittenFilm.Passing(a,b);
                if (middle<0) pairs.Add(first*256+last);
                else
                {
                    pairs.Add(Math.Min(a,middle)*256+Math.Max(a,middle));
                    pairs.Add(Math.Min(b,middle)*256+Math.Max(b,middle));
                }
            }
        };
        for (int i=0;i<Pictures.Count;i++)
        {
            if(i%KittenFilm.PerPage!=0) connect(i-1,i);
            int source=i;
            foreach(int to in KittenFilm.ReturnFrom(i)) { connect(source,to); source=to; }
        }
        foreach(CatPose pose in Enum.GetValues(typeof(CatPose)))
        {
            int source=-1;
            for(int i=0;i<=3000;i++)
            {
                float phase=i/3000f;
                int to=KittenFilm.Frame(pose,phase*5.8,phase,30,240,true);
                if (source>=0) connect(source,to);
                source=to;
            }
        }
        for(int i=1;i<360;i++) connect(KittenFilm.Held((i-1)*.01),KittenFilm.Held(i*.01));
        connect(KittenFilm.Leap+11,KittenFilm.Leap+1);
        for (int i=1;i<KittenFilm.Wave;i++) connect(KittenFilm.Sit,i);
        // The side view begins and ends on a three-quarter turn. These
        // contacts span two sheets and aren't part of the play routines.
        connect(KittenFilm.Sit,KittenFilm.Sit+5);
        connect(KittenFilm.Sit+5,KittenFilm.Sit+3);
        foreach (int pair in new[] {
            KittenFilm.Sit*256+KittenFilm.Run, (KittenFilm.Sit+3)*256+KittenFilm.Run,
            (KittenFilm.Sit+5)*256+KittenFilm.Run, (KittenFilm.Run+3)*256+KittenFilm.Walk+3,
            (KittenFilm.Run+3)*256+KittenFilm.Walk+2, (KittenFilm.Run+2)*256+KittenFilm.Leap,
            (KittenFilm.Run+2)*256+KittenFilm.Leap+11 })
            pairs.Add(pair);
        var list=new List<int>(pairs);
        var data=new byte[list.Count][];
        Parallel.For(0,list.Count,new ParallelOptions { MaxDegreeOfParallelism=Math.Min(6,Environment.ProcessorCount) },
            i=> data[i]=Estimate(list[i]));
        writer.Write(list.Count);
        for(int i=0;i<list.Count;i++)
        {
            writer.Write(list[i]); writer.Write(data[i].Length); writer.Write(data[i]);
        }
        Console.WriteLine("Compiled {0} kitten motion pairs.",list.Count);
    }
}
