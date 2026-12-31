using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace nondara
{
    internal static partial class Calico
    {
        // The desktop and settings preview share the UI thread. Four source
        // buffers cover two simultaneous pairs, with one reusable output tile.
        private static class Inbetween
        {
            private const int W=260, H=240, Step=4, Pitch=(W/Step+1)*2;
            private static readonly Bitmap Tile = new Bitmap(W,H,PixelFormat.Format32bppPArgb);
            private static readonly int[] Output = new int[W*H];
            private static readonly int[][] Sources = new int[4][];
            private static readonly int[] Frames = {-1,-1,-1,-1};
            private static int cursor;
            private static readonly Dictionary<int,short[]> Fields = new Dictionary<int,short[]>();
            private static readonly Queue<int> Recent = new Queue<int>();
            private static readonly byte[] Bytes = new byte[Pitch*(H/Step+1)*2];
            private static readonly short[] Current = new short[Pitch*(H/Step+1)];

            private static short[] Field(int pair)
            {
                short[] data;
                if (Fields.TryGetValue(pair,out data)) return data;
                long offset;
                if (!MotionOffsets.TryGetValue(pair,out offset)) return null;
                using (var file=Open())
                {
                    file.BaseStream.Position=offset;
                    using (var bytes=new MemoryStream(file.ReadBytes(file.ReadInt32())))
                    using (var zip=new DeflateStream(bytes,CompressionMode.Decompress))
                    {
                        int read=0;
                        while (read<Bytes.Length)
                        {
                            int n=zip.Read(Bytes,read,Bytes.Length-read);
                            if (n==0) throw new InvalidDataException("Incomplete kitten motion data");
                            read+=n;
                        }
                    }
                }
                if (Recent.Count>=32) Fields.Remove(Recent.Dequeue());
                data=new short[Bytes.Length/2];
                Buffer.BlockCopy(Bytes,0,data,0,Bytes.Length);
                Fields.Add(pair,data);
                Recent.Enqueue(pair);
                return data;
            }

            private static int[] Pixels(int frame,int[] keep)
            {
                for (int i=0;i<Frames.Length;i++)
                    if (Frames[i]==frame) return Sources[i];
                if (keep!=null && Sources[cursor]==keep) cursor=(cursor+1)%Frames.Length;
                int slot=cursor;
                cursor=(cursor+1)%Frames.Length;
                int[] pixels=Sources[slot] ?? (Sources[slot]=new int[W*H]);
                var tile=Picture(frame);
                var data=tile.LockBits(new Rectangle(0,0,W,H),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
                try { Marshal.Copy(data.Scan0,pixels,0,pixels.Length); }
                finally { tile.UnlockBits(data); }
                Frames[slot]=frame;
                return pixels;
            }

            // Interpolate premultiplied channels in pairs so translucent fur
            // retains its color over both light and dark desktop backgrounds.
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private static uint Mix(uint a,uint b,uint w)
            {
                const uint mask=0x00ff00ff, half=0x00800080;
                uint rb=(a&mask)*(256-w)+(b&mask)*w+half;
                uint ag=((a>>8)&mask)*(256-w)+((b>>8)&mask)*w+half;
                return ((rb>>8)&mask) | (ag&0xff00ff00);
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private static uint Sample(int[] pixels,int x,int y)
            {
                if ((uint)x>=(W-1)*256 || (uint)y>=(H-1)*256) return 0;
                int i=(y>>8)*W+(x>>8);
                uint t=(uint)x&255;
                uint upper=Mix((uint)pixels[i],(uint)pixels[i+1],t);
                uint lower=Mix((uint)pixels[i+W],(uint)pixels[i+W+1],t);
                return Mix(upper,lower,(uint)y&255);
            }

            // The stored vector belongs to the middle of its trajectory.
            // Sample it where the feature actually is at this instant, so the
            // leading and trailing edges travel together on long movements.
            private static short[] AtTime(short[] field,int t)
            {
                int shift=CatSample.One/2-t;
                if (shift==0) return field;
                const int cell=Step*16;
                int n=0;
                for (int y=0;y<=H;y+=Step)
                for (int x=0;x<=W;x+=Step,n+=2)
                {
                    int u=Math.Min(W*16-1,Math.Max(0,x*16+((field[n]*shift+512)>>10)));
                    int v=Math.Min(H*16-1,Math.Max(0,y*16+((field[n+1]*shift+512)>>10)));
                    int i=v/cell*Pitch+2*(u/cell);
                    int fx=u%cell,fy=v%cell;
                    int a=(cell-fx)*(cell-fy),b=fx*(cell-fy),c=(cell-fx)*fy,d=fx*fy;
                    for (int k=0;k<2;k++,i++)
                        Current[n+k]=(short)((a*field[i]+b*field[i+2]+c*field[i+Pitch]+
                            d*field[i+Pitch+2]+2048)>>12);
                }
                return Current;
            }

            internal static Bitmap PictureAt(CatSample sample)
            {
                int a=sample.From,b=sample.To,t=sample.Weight;
                if (a>b) { int swap=a; a=b; b=swap; t=CatSample.One-t; }
                var field=Field((a<<8)|b);
                // A cut between activities can introduce or remove a prop.
                if (field==null) return Picture(sample.Key);
                field=AtTime(field,t);
                int[] first=Pixels(a,null),second=Pixels(b,first);
                uint w=(uint)((t+2)>>2);
                uint soft=w*w*(768-2*w)>>16;
                uint edge=soft*soft*(768-2*soft)>>16;
                int pos=0;
                for (int y=0;y<H;y++)
                {
                    int j=(y/Step)*Pitch, s=y%Step, r=Step-s;
                    int dx=field[j]*r+field[j+Pitch]*s, dy=field[j+1]*r+field[j+Pitch+1]*s;
                    for (int x=0;x<W;x+=Step)
                    {
                        j+=2;
                        int nx=field[j]*r+field[j+Pitch]*s, ny=field[j+1]*r+field[j+Pitch+1]*s;
                        // A 4x4 cell of 1/16 px vectors yields 8 fractional bits.
                        // Follow motion back to the first drawing and forward
                        // to the second before resolving color and coverage.
                        for (int k=0;k<Step;k++)
                        {
                            int u=dx*(Step-k)+nx*k, v=dy*(Step-k)+ny*k;
                            int sx=((x+k)<<8)-((u*t+512)>>10), sy=(y<<8)-((v*t+512)>>10);
                            uint p=Sample(first,sx,sy), q=Sample(second,sx+u,sy+v);
                            int contrast=(int)(p>>24)-(int)(q>>24);
                            int tone=(int)(p>>8&255)-(int)(q>>8&255);
                            // Resolve occlusions more quickly than matched fur,
                            // without switching all edges on a single tick.
                            int error=Math.Min(64,Math.Abs(contrast)+Math.Abs(tone));
                            uint blend=(w*(uint)(64-error)+edge*(uint)error)>>6;
                            Output[pos++]=(int)Mix(p,q,blend);
                        }
                        dx=nx; dy=ny;
                    }
                }
                var data=Tile.LockBits(new Rectangle(0,0,W,H),ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
                try { Marshal.Copy(Output,0,data.Scan0,Output.Length); }
                finally { Tile.UnlockBits(data); }
                return Tile;
            }
        }
    }
}
