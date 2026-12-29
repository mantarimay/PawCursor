using System;

// Program-free paint layers. Coordinates are local to the animated surface,
// never pixels in the desktop window. A frame holds one immutable recipe.
internal sealed class CoatPattern
{
    internal const int Targets=12, Slots=8, First=(int)PrintType.LynxPoint+1;
    internal const int Limit=First+Targets*Slots;
    internal enum Shape { Fork, Brow, Cheek, Spot }
    internal struct Stroke
    {
        internal readonly Shape Kind;
        internal readonly double A,B,Width,Height,Opacity;
        internal Stroke(Shape kind,double a,double b,double width,double height,double opacity){
            Kind=kind;A=a;B=b;Width=width;Height=height;Opacity=opacity;
        }
    }
    internal struct Band
    {
        internal readonly double Center,Width,Opacity;
        internal Band(double center,double width,double opacity){
            Center=center;Width=width;Opacity=opacity;
        }
    }
    internal PrintType Code;
    internal string Zh,Hant,En;
    internal int Fur,Ink,Seam,Border,Shadow,Light,Mask,Bridge,Pad,Back,Leg,Root,Tip;
    internal double Saddle,Feet;
    internal int RingStart,Period,RingWidth,TipLength;
    internal Stroke[] Face;
    internal Band[] Legs,Body;

    // Built-in fallback for old saved looks, and when a signed revision is removed.
    static readonly CoatPattern Lynx=new CoatPattern{
        Code=PrintType.LynxPoint,
        Fur=0xfffefa,Ink=0x686272,Seam=0xaaa4aa,Border=0xa29ca6,Shadow=0xd9dce4,Light=0xffffff,
        Mask=0xc0b9b8,Bridge=0xf4eae5,Pad=0xffffff,Back=0xdad5d1,Leg=0xc8c2c5,
        Root=0xe6e2df,Tip=0xb8b0b3,Saddle=.42,Feet=.28,
        RingStart=3,Period=5,RingWidth=2,TipLength=4,
        Face=new[]{
            new Stroke(Shape.Fork,7,1.18,2.3,5.2,1),
            new Stroke(Shape.Brow,4.6,.24,1.85,0,1),
            new Stroke(Shape.Brow,10.5,.37,1.65,0,.8),
            new Stroke(Shape.Cheek,-2,.34,2,0,1),
            new Stroke(Shape.Cheek,-6.2,.34,1.9,0,1)
        },
        Legs=new[]{new Band(10,2.2,.66),new Band(15,2.3,.66)},Body=new Band[0]
    };
    internal static int Owner(int code){
        return code==First-1?Cat.Siamese:code>=First&&code<Limit?(code-First)/Slots:-1;
    }
    internal static CoatPattern Resolve(int id,PrintType print){
        if((int)print<First-1 || id<0 || Owner((int)print)!=id)return null;
#if PAW_PACKS
        CompanionPack pack;
        if(PawCatalog.Current.Stock.TryGetValue(id,out pack) && pack.Patterns!=null){
            foreach(var item in pack.Patterns)if(item.Code==print)return item;
        }
#endif
        return print==PrintType.LynxPoint?Lynx:null;
    }
    internal int Pigment(int part){
        return unchecked((int)0xff000000)|(part==0?Fur:Ink);
    }
    internal static double Bands(Band[] layers,double t){
        double value=0;
        foreach(var layer in layers)
            value=Math.Max(value,layer.Opacity*Ease.Pulse(t,layer.Center,layer.Width));
        return value;
    }
    internal double FaceInk(double x,double y){
        double bars=0;
        foreach(var s in Face){
            double w;
            switch(s.Kind){
                case Shape.Fork:
                    if(y<=4 || x>=s.Height+.8)continue;
                    w=Ease.Pulse(y,s.A+s.B*Math.Min(x,s.Height),s.Width)*
                        Ease.Ramp(x,s.Height+.8,s.Height-.6)*Ease.Ramp(y,4,6);
                    break;
                case Shape.Brow:
                    if(y<=4)continue;
                    w=Ease.Pulse(x,s.A+s.B*(y-6),s.Width)*Ease.Ramp(y,4,6);
                    break;
                case Shape.Cheek:
                    if(x<=10)continue;
                    w=Ease.Pulse(y-s.B*(x-12),s.A,s.Width)*Ease.Ramp(x,10,13);
                    break;
                default:
                    double dx=(x-s.A)/s.Width,dy=(y-s.B)/s.Height;
                    w=Ease.Ramp(dx*dx+dy*dy,1,.25);
                    break;
            }
            bars=Math.Max(bars,w*s.Opacity);
        }
        return bars;
    }
}
