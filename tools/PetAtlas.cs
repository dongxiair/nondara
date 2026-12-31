using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

// Register each complete drawing once, before estimating inter-frame motion.
public static class PetAtlas
{
    private const int Cell = 362;
    private static readonly string[] Sheets = {
        "sit", "breathe", "wave", "nap", "stretch", "hop", "run", "walk",
        "wash", "roll", "fish", "yarn", "knead", "water", "read", "type", "carry", "dance", "leap"
    };

    // Ground line in sheet coordinates. Airborne drawings keep their original
    // foot clearance. The hop's two highest cels get a little more headroom.
    private static readonly int[,] Ground = {
        {339,700,1063}, {341,700,1064}, {339,699,1063}, {341,686,1045},
        {339,691,1059}, {339,716,1064}, {336,688,1047}, {320,680,1047},
        {338,700,1062}, {346,685,1047}, {337,699,1062}, {346,675,1070},
        {349,711,1049}, {351,713,1075}, {358,718,1080}, {335,695,1058},
        {326,700,1044}, {337,700,1062}, {341,701,1061}
    };

    // Registration relative to the 260 x 240 master, pivot at the floor
    // (130,224). Each row is one sheet. Each triplet is uniform scale in
    // thousandths, horizontal offset, vertical offset. The same calibration
    // applies on every monitor, for every frame rate and both directions.
    // Use the head and planted paws as references. Tail sweeps, open books,
    // tucked legs and jumps must never cause a live fit-to-bounds resize.
    private static readonly short[,] Registration = {
        // sit
        {1000,  0,  1, 1000,  0,  1, 1000,  0,  1, 1000,  0,  1, 1000,  0,  0, 1002,  0,  0,
         1003,  0,  0, 1004,  0,  0, 1004, -1,  1, 1007, -1,  1, 1008,  0,  1,  994,  3,  1},
        // breathe
        { 984,  0,  1,  984,  0,  2,  984,  0,  2,  984,  0,  2,  984,  0,  1,  984,  0,  1,
          984,  0,  1,  984,  0,  1,  984,  0,  1,  984,  0,  1,  984,  0,  1,  984,  0,  1},
        // wave
        { 985,  0,  1,  985,  0,  1,  985,  0,  1,  985,  0,  1,  980,  0,  0,  980,  0,  0,
          975,  0,  0,  972,  0,  0,  972,  0,  1,  980,  0,  1,  988,  0,  1,  992,  0,  1},
        // nap
        { 975,  0,  1,  975,  0,  0,  980, -1,  0,  990,  3,  0,  990,  1, -1,  990,  1, -2,
          990,  3, -2,  990,  4, -1,  990, -9, -3,  994, -4, -3, 1001, -1, -3, 1001,  3, -2},
        // stretch
        {1015,  0,  1, 1015,  2,  1, 1010,  1,  0, 1010,  3,  1, 1008, -9, -1, 1005, -6, -1,
          995, -4, -1,  989, -2,  0,  990,-12, -1,  980, -6,  0,  990,  2,  1, 1010,  5,  2},
        // hop
        { 982, -1,  0,  995,  0,  1, 1012,  1,  0,  985,  1,  2,  987, -4, -1, 1024, -1,  5,
         1052,  1,  9, 1066,  3, 16, 1007, -2, -6,  994,  0,  0,  995,  3,  0,  977,  1,  0},
        // run
        {1086, -6,  0, 1086,  5,  0, 1018,  5,  1, 1005,  1,  0, 1040, -2,  5, 1035,  5,  1,
         1035,  7,  0, 1042,  6,  1, 1060, -5,  5, 1036, -2,  2, 1020,  4,  2, 1025,  9,  5},
        // walk
        {1028, -1,  1, 1028,  0,  0, 1028,  0,  0, 1028,  1,  2, 1028,  1,  1, 1028,  2,  0,
         1028,  3,  0, 1028,  0, -1, 1028,  1,  0, 1028,  0,  2, 1028,  1,  0, 1028, -1,  1},
        // wash
        { 998,  0,  0,  998,  0,  0,  998,  0,  0,  998,  0,  0,  998,  0,  0,  998,  0,  0,
          998,  0,  0,  998,  0,  0,  998,  0,  0,  998,  0,  0,  998,  0,  0,  998,  0,  0},
        // roll
        {1021,  6,  2, 1030,  6,  0, 1056,  6,  0, 1090,  9, -1, 1092, -1, -1, 1110,  5,  0,
         1125,  0,  0, 1115,  2,  0, 1115, -3,  1, 1115,  3,  1, 1115,  4,  1, 1124,  5, -1},
        // fish
        { 980, -1,  0,  975,  0,  0,  970,  2,  0,  980,  4, -1,  968, -3,  0,  968,  2,  0,
          971,  3,  0,  971,  3,  0,  968,  1,  1,  968,  0,  0,  967,  0,  0,  967,  2,  0},
        // yarn
        { 984, -5,  0,  983, -3,  0,  978, -1,  0,  978,  7,  0,  997, -4,  0, 1000,  0,  0,
         1004,  3,  0, 1005,  0,  0, 1005, -8,  0, 1005,  0,  0,  984,  5,  0,  984,  0,  0},
        // knead
        { 966,  0,  0,  963,  0,  0,  963,  0,  0,  958,  0,  0,  956,  0,  0,  956,  0,  0,
          955,  0, -1,  955,  0,  0,  983,  0,  0,  990,  0,  1,  998,  0,  0,  998,  0,  0},
        // water
        { 973,  0,  0,  973,  0,  0,  979,  0,  0,  987,  0,  0,  987,  0,  0,  982,  0,  0,
          973,  0,  0,  963,  0,  0,  961,  0,  0,  970,  0,  0,  974,  0,  0,  974,  0,  0},
        // read
        { 964, -1,  0,  964,  0,  0,  964,  0,  0,  964,  1,  0,  964,  0,  0,  964,  0,  0,
          964,  0,  0,  964,  1,  0,  964,  0,  0,  964,  0,  1,  964,  0,  0,  964,  0, -1},
        // type
        {1015, -6,  0, 1015, -2,  0, 1012,  0,  1, 1012,  1,  0, 1012, -1,  0, 1012,  0,  0,
         1012,  0,  0, 1012,  0,  0, 1012, -2,  0, 1012,  0,  0, 1015,  0,  0, 1015, -2, -2},
        // carry
        {1048,  1, -1, 1042,  5,  0, 1032,  3,  0, 1054,  4, 14, 1048,  2,  9, 1036,  0,  8,
         1040, -2,  5, 1037, -2,  5, 1042,  2,  5, 1047,  2,  2, 1050,  0,  1, 1048,  0,  0},
        // dance
        { 965, -1,  0,  965, -1,  0,  965,  0,  0,  965, -1,  0,  965,  1,  0,  965, -3,  0,
          965,  0,  0,  965,  1,  0,  965, -2,  0,  965,  2,  0,  965,  1,  0,  965,  5,  0},
        // leap
        {1118, -8,  0, 1133, -6,  0, 1118, -5,  0, 1090, -4,  6, 1160, -5,  9, 1177, -2,  0,
         1182,  7, -3, 1166,  4, -4, 1128,  2,  0, 1123, -3,  0, 1115, -4,  0, 1087, -7,  0},
    };

    public static void Main(string[] args)
    {
        using (var writer = new BinaryWriter(File.Create(args[1])))
        {
            for (int s=0; s<Sheets.Length; s++)
            using (var page = new Bitmap(Path.Combine(args[0],"kitten-"+Sheets[s]+".png")))
            {
                if (page.Width != 4*Cell || page.Height != 3*Cell)
                    throw new InvalidDataException("Unexpected layout on "+Sheets[s]);
                Key(page);
                writer.Write(Sheets[s]);
                for (int i=0; i<12; i++) Save(writer,page,s,i);
            }
            PetMotion.Write(writer);
        }
    }

    // Very faint matte pixels must pass mouse input through to the desktop.
    private static void Key(Bitmap page)
    {
        var data = page.LockBits(new Rectangle(0,0,page.Width,page.Height),ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
        try
        {
            var pixels = new int[page.Width*page.Height];
            Marshal.Copy(data.Scan0,pixels,0,pixels.Length);
            for (int i=0;i<pixels.Length;i++)
            {
                int a = (int)((uint)pixels[i]>>24);
                int opacity = Math.Min(255, Math.Max(0,(a-24)*255/212));
                pixels[i] = opacity==0 ? 0 : (pixels[i] & 0xffffff) | (opacity<<24);
            }
            Marshal.Copy(pixels,0,data.Scan0,pixels.Length);
        }
        finally { page.UnlockBits(data); }
    }

    private static void Save(BinaryWriter writer,Bitmap page,int sheet,int frame)
    {
        int row = frame/4, x = (frame%4)*Cell;
        int firstCut = Sheets[sheet]=="hop" ? 351 : 352;
        int secondCut = 723;
        if (Sheets[sheet]=="read") { firstCut=364; secondCut=725; }
        if (Sheets[sheet]=="water" || Sheets[sheet]=="knead") firstCut=360;
        int top = row==0 ? 0 : row==1 ? firstCut : secondCut;
        int bottom = row==0 ? firstCut : row==1 ? secondCut : page.Height;
        int line = Ground[sheet,row];
        if (Sheets[sheet]=="hop" && (frame==6 || frame==7)) line += 2;
        if (Sheets[sheet]=="stretch" && row==1) line += 3*(frame%4)-4;
        int shift = 0;
        if (Sheets[sheet]=="wave") shift = new[] {4,6,6,5,5,6,6,6,6,6,5,5}[frame];
        if (Sheets[sheet]=="nap" && row==1) shift = -12;
        // A prop may extend in front of the paws. Register the contact point,
        // leaving room for ears even at the top of a lift.
        if (Sheets[sheet]=="fish" && row==0 && frame>0) line += 10;
        if (Sheets[sheet]=="yarn")
            line += new[] {0,0,0,0,20,6,0,0,-22,-20,-2,0}[frame];
        if (Sheets[sheet]=="carry")
            line += new[] {0,0,0,17,0,0,0,0,18,0,0,0}[frame];
        if (Sheets[sheet]=="leap")
        {
            // Set a common contact line on the ground and keep the airborne
            // poses centered on the flight path rather than on the furthest paw.
            line += new[] {-3,0,0,3,-15,-11,-9,0,2,1,-3,-5}[frame];
            shift = new[] {0,5,10,15,0,0,0,9,0,6,19,22}[frame];
        }
        // Put the cuts in the actual gutters when a paw or ear crosses a grid line.
        int crossing = Sheets[sheet]=="stretch" ? 7 : Sheets[sheet]=="roll" ? 3 :
            Sheets[sheet]=="yarn" ? 6 : Sheets[sheet]=="leap" ? 3 : -1;
        int inset = Sheets[sheet]=="stretch" ? 20 : Sheets[sheet]=="leap" ? 19 : 6;
        int gutter = frame==crossing ? inset : 0;
        int width = Cell+gutter-(frame==crossing-1 ? inset : 0);
        using (var cell = page.Clone(new Rectangle(x-gutter,top,width,bottom-top),PixelFormat.Format32bppArgb))
        using (var texture = new Bitmap(260,240,PixelFormat.Format32bppArgb))
        using (var stream = new MemoryStream())
        {
            using (var g = Graphics.FromImage(texture))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                int key=frame*3;
                float scale=(Sheets[sheet]=="carry" ? .666f : 260f/416)*Registration[sheet,key]/1000f;
                float originX=130+Registration[sheet,key+1],originY=224.375f+Registration[sheet,key+2];
                g.DrawImage(cell,originX+(shift-gutter-Cell/2)*scale,originY+(top-line)*scale,
                    width*scale,(bottom-top)*scale);
            }
            PetMotion.Add(texture);
            texture.Save(stream, ImageFormat.Png);
            writer.Write((int)stream.Length);
            writer.Write(stream.GetBuffer(),0,(int)stream.Length);
        }
    }
}
