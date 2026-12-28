using System;
using Pocket;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;

// The spec defines shape/skin. A patch lives in local face coordinates and
// therefore travels with the skull through yaw, nod, roll and occlusion.
internal struct Patch
{
    readonly double x,y,c,s,rx,ry;
    public readonly int pigment;
    public Patch(double mx,double my,double width,double height,double tilt,int paint)
    {x=mx;y=my;c=Math.Cos(tilt);s=Math.Sin(tilt);rx=1/width;ry=1/height;pigment=paint;}
    public bool Includes(double u,double v)
    {
        double a=u-x,b=v-y,h=(a*c+b*s)*rx,k=(-a*s+b*c)*ry;
        return h*h+k*k<1;
    }
}
internal static partial class AnimalBook
{
    internal const int First=Mist+1;
    internal static Creature Get(int id)
    {
        int i=id-First;
        return i>=0&&i<Items.Length?Items[i]:null;
    }
    public static void Extend(Locale loc,int language)
    {
        Array.Resize(ref loc.Coats,First+Count);
        loc.Coats[Honey]=language<=1?"小熊猫·蜜糖":"Honey red panda";
        loc.Coats[Mist]=language<=1?"小熊猫·银霜":"Frost red panda";
        for(int k=0;k<Count;k++)loc.Coats[First+k]=language<=1?Items[k].Label:Items[k].English;
    }
    public static Bitmap Portrait(int id){return Portrait(id,Outfits.Saved[id],-.58);}
    public static Bitmap Portrait(int id,PetLook look,double angle)
    {
        using(var cat=new Cat(2))return Portrait(cat,id,look,angle);
    }
    // Studio renders a grid on one thread. Reuse the same density-2 scratch
    // surface between portraits, returning a separate cropped bitmap each time.
    internal static Bitmap Portrait(Cat cat,int id,PetLook look,double angle)
    {
        using(var b=new Bitmap(344,344,PixelFormat.Format32bppPArgb)){

        using(var g=Graphics.FromImage(b))
        {
            cat.Preview=look;
            PenKit.Quality(g);
            Posture p=Moves.Sit(.38,false);
            var spec=Get(id);
            if(spec!=null)AnimalMotion.Expression(spec,ref p,"sit",.38);
            p.yaw=angle;
            g.TranslateTransform(164,259);g.ScaleTransform(2,2);cat.Draw(g,id,p,.38);
        }
        return FitPortrait(b);
        }
    }
    static unsafe Bitmap FitPortrait(Bitmap src)
    {
        int x0=src.Width,y0=src.Height,x1=0,y1=0;
        var lockBox=src.LockBits(new Rectangle(0,0,src.Width,src.Height),ImageLockMode.ReadOnly,src.PixelFormat);
        try{
            for(int j=0;j<lockBox.Height;j++){
                byte* row=(byte*)lockBox.Scan0+j*lockBox.Stride+3;
                for(int i=0;i<lockBox.Width;i++)if(row[4*i]>45){
                    if(i<x0)x0=i;if(j<y0)y0=j;if(i>x1)x1=i;if(j>y1)y1=j;
                }
            }
        }finally{src.UnlockBits(lockBox);}
        if(x1<x0||y1<y0)throw new InvalidOperationException("Empty companion portrait");
        int side=Math.Max(x1-x0,y1-y0)+28;
        int left=(x0+x1-side)/2,top=(y0+y1-side)/2;
        var b=new Bitmap(side,side,PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(b))g.DrawImageUnscaled(src,-left,-top);
        return b;
    }
}
