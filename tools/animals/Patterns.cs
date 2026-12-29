using System;

internal sealed partial class Cat
{
    void NativeColours(){
        if(look.Print==PrintType.LynxPoint){
            fur=look.Colour(coat,0);stripe=patternPaint;
            seam=RGB(0xaaa4aa);border=RGB(0xa29ca6);
            shadeLo=RGB(0xd9dce4);shadeHi=RGB(0xffffff);
        }
        if(look[0]!=0){
            fur=look[0];
            seam=Blend(fur,RGB(0x342036),.65);
            border=seam;
            shadeLo=Blend(fur,RGB(0x241c37),.69);
            shadeHi=Blend(fur,RGB(0xfffbef),.86);
        }
        if(look[1]!=0)muzzle=bellyPaint;
        if(look[2]!=0){
            if(look.IsLining(coat))peach=patternPaint;
            else stripe=patternPaint;
        }
        if(look[3]!=0){iris=look[3];if(coat==0)lid=iris;}
        if(look[5]!=0&&coat==3)apricot=tipPaint;
    }
    int AccessoryColour(int id,double shade){
        int col;
        switch(id){
            case ButtonFoot:col=footPaint;break;
            case NosePink:col=Blend(peach,seam,.24);break;
            case HatCloth:col=hatPaint;break;
            case HatDark:col=Blend(hatPaint,RGB(0x3b213e),.27);break;
            case HatTrim:col=Blend(hatPaint,RGB(0xfff8da),.59);break;
            case HatLight:col=RGB(0xfff3b8);break;
            case Trim:col=Blend(neckPaint,RGB(0xfff4dc),.59);break;
            case NeckDark:col=Blend(neckPaint,RGB(0x341e34),.42);break;
            case Charm:col=RGB(0xffc341);break;
            default:col=neckPaint;break;
        }
        return Blend(col,shade>0?RGB(0xfff8eb):RGB(0x24162f),Math.Abs(shade)*.23);
    }
    static double Ellipse(double x,double y,double rx,double ry){
        return (x*x)/(rx*rx)+(y*y)/(ry*ry);
    }
    // Skull-local coordinates keep the M, cheek bars and whisker pads fixed to the face.
    int LynxMask(double x,double y,double z)
    {
        double point=Ease.Ramp(z,0,12);
        double a=x-8, b=y-1;
        double mask=Ease.Ramp(a*a*.006+b*b*.008,1.9,.20);
        int col=Blend(fur,RGB(0xc0b9b8),point*mask);
        if(z<0)return col;
        double bridge=Ease.Ramp(x,4,1)*Ease.Window(y,-6,-3,3,7);
        col=Blend(col,RGB(0xf4eae5),bridge);
        double pad=(x-3.4)*(x-3.4)+(y+7)*(y+7)*1.35;
        col=Blend(col,RGB(0xffffff),Ease.Ramp(pad,45,15)*point);
        double bars=0;
        if(y>4)
        {
            double m=7+1.18*Math.Min(x,5.2);
            double fork=Ease.Pulse(y,m,2.3)*Ease.Ramp(x,6,4.6);
            double stem=Ease.Pulse(x,4.6+.24*(y-6),1.85);
            double crown=Ease.Pulse(x,10.5+.37*(y-6),1.65)*.8;
            bars=Math.Max(fork,Math.Max(stem,crown))*Ease.Ramp(y,4,6);
        }
        if(x>10)
        {
            double line=y-.34*(x-12);
            double cheeks=Math.Max(Ease.Pulse(line,-2,2.0),Ease.Pulse(line,-6.2,1.9));
            bars=Math.Max(bars,cheeks*Ease.Ramp(x,10,13));
        }
        return Blend(col,overlayPaint,bars*Ease.Ramp(z,0,4));
    }

    int PrintedFace(double x,double y,double z,int c){
        if(originalSkin)return c;
        double ax=Math.Abs(x);
        if(animal==null && z>0){
            if(coat==RedPanda){
                if(look[0]!=0)c=Blend(fur,RGB(0xfff4df),.09*Ease.Ramp(y,0,14));
                if(look[1]!=0||look[0]!=0||look[2]!=0){
                    if(Ellipse(ax-10,y-1,6.8,6.4)<1 || (Math.Abs(ax-10.1+.31*y)<3.1&&y<1&&y>-11))c=patternPaint;
                    if(Ellipse(ax,y+6.6,9.28,7.6)<1 || Ellipse(ax-9.8,y-9.3+.21*(ax-9.8),4.5,2.45)<1 ||
                        (ax-.23*y>12.5 && y<7))c=bellyPaint;
                }
            }else{
                if(look[1]!=0 && y<-3.4+.018*x*x && ax<15.6)c=bellyPaint;

            }
        }
        // A printed mask goes underneath the cheek ovals. This keeps an
        // edited blush visible even when it happens to match the coat.
        if(tintBlush&&look.Print!=PrintType.Cheeks&&z>3&&y<0&&ax>7&&ax<18)
            foreach(Patch mark in animal.Marks)if(mark.pigment==4&&mark.Includes(ax,y))return patternPaint;
        switch(look.Print){
            case PrintType.Natural:return c;
            case PrintType.Splash:
                if(Ellipse(x-10,y-5,10.3,12.4)<1 && z>1 || Ellipse(x+15,y+4,4.25,3.5)<1 && z>1)return overlayPaint;
                break;
            case PrintType.Cap:
                if(y>6.5+.023*ax*ax||z<0&&y>5)return overlayPaint;
                if(y>3.7+.023*ax*ax&&z>0)return bellyPaint;
                break;
            case PrintType.Tips:
                if(Ellipse(ax-9,y-8.3,3.35,1.89)<1 && z>1)return overlayPaint;
                break;
            case PrintType.Saddle:
                if(y>6.87-.022*ax*ax&&ax>2+.22*y || z<0&&y>0)return overlayPaint;
                break;
        }
        if(z<1.5)return c;
        switch(look.Print){
            case PrintType.Blaze:
                if(y<14 && ax<1.2+.038*(y+1)*(y+1))return bellyPaint;
                if(y<-.5&&ax<7-y)return bellyPaint;
                if(ax>5&&Ellipse(ax-12,y-2,6.9,7)<1)return overlayPaint;
                break;
            case PrintType.Socks:
                if(y<-4.9+.15*ax || Ellipse(x,y+2,5.3,4.2)<1)return overlayPaint;
                break;
            case PrintType.Domino:
                if(Ellipse(ax-10,y-.5+.17*(ax-10),8.25,7.85)<1)return overlayPaint;
                if(y>8&&ax<11&&y<11)return bellyPaint;
                break;
            case PrintType.Freckles:
                if(Ellipse(ax-10.4,y+5.3,1.35,1.22)<1 || Ellipse(ax-14,y+3.7,1.23,1.25)<1 ||
                   Ellipse(ax-14.3,y+7.2,1.13,1.2)<1 || Ellipse(x,y-9.63,2.8,2.7)<1)return overlayPaint;
                break;
            case PrintType.Cheeks:
                if(Ham!=null)return Blend(c,overlayPaint,Felt(Ellipse(ax-13.7,y+5.27,4.42,2.65),.81)*Ease.Ramp(z,1,6));
                if(Ellipse(ax-13.6,y+4.84,4.14,3.14)<1)return overlayPaint;
                if(y>9.4 && Ellipse(ax-4.8,y-12.28,2.3,3.79)<1)return overlayPaint;
                break;
            case PrintType.Bib:
                if(Ellipse(ax-8.1,y-.2,10.7,11.2)<1 || y<-.25&&ax<16)return bellyPaint;
                return fur;
            case PrintType.Ring:
                if((Ellipse(ax-10,y,9,8.25)<1 && Ellipse(ax-10,y,7,6.3)>1)||Math.Abs(y-10.5)<1.4&&ax<6)return overlayPaint;
                break;
        }
        return c;
    }
    int PrintedBody(V q,int c){
        if(Ham!=null)return c;
        if(originalSkin)return c;
        V rel=q-hips;
        double t=rel.Dot(bodyFwd)*invLen,top=rel.Dot(brow),x=rel.Dot(bodyAcr);
        if(Bird){
            V b=body.Inverse(q-V.Mix(hips,chest,.42));
            if(look.Print==PrintType.Cheeks && b.z>3 && Ellipse(Math.Abs(b.x)-8,b.y+4,2.6,2.8)<1)return patternPaint;
            if(look.Print==PrintType.Bib && b.z>3 && Ellipse(b.x,b.y,14,16)>1&&Ellipse(b.x,b.y,17.36,20)<1)return overlayPaint;
            if(look.Print==PrintType.Cap && b.y>10)return overlayPaint;
            if(look.Print==PrintType.Freckles && b.z>0 && (Ellipse(Math.Abs(b.x)-6,b.y-3,2.2,2.36)<1 ||
                Ellipse(b.x,b.y+4.5,2.2,2.4)<1))return overlayPaint;
            return c;
        }
        if(animal==null && coat==RedPanda && (look[0]!=0 ||look[2]!=0 || look[4]!=0))c=top<2?footPaint:fur;
        if(animal==null&&coat==Cameo&&(look[0]!=0||look[2]!=0))c=Blend(fur,patternPaint,Ease.Ramp(top,-3,14));
        if(look[1]!=0||look.Print==PrintType.Socks||look.Print==PrintType.Blaze){
            if(top<-6.8 && t>.13 && Math.Abs(x)<13.8)return bellyPaint;
        }
        if(look.Print==PrintType.Splash && (Ellipse(t-.29,top-8,.39,12)<1&&x<5 ||
            Ellipse(t-.89,top-6,.29,11.52)<1&&x>1))return overlayPaint;
        if(look.Print==PrintType.Saddle&&top>-.5+9.41*(t-.25)*(t-.25))return overlayPaint;
        if(look.Print==PrintType.Domino && top>3 && t<.33)return overlayPaint;
        if(look.Print==PrintType.Ring && top>6.2&&t<.88&&Ease.Fraction(3*t+.55)<.44)return overlayPaint;
        return c;
    }
    int SockColour(V q,int leg,int c){
        double r=look.Print==PrintType.Socks?14:animal==null?10:Math.Max(9,animal.Socks);
        int color=look[4]!=0?footPaint:look.Print==PrintType.Socks?overlayPaint:bellyPaint;
        return Blend(color,c,Ease.Ramp((q-paws[leg]).Squared,r*r,(r+2)*(r+2)));
    }
    int PrintedTail(V q,int j,double shade){
        V delta=tail[Math.Min(j+1,Segments)]-tail[Math.Max(j-1,0)];
        double dist=(q-tail[j]).Dot(delta)/Math.Max(delta.Squared,1);
        double t=Ease.Limit((j+(j>0&&j<Segments?2:1)*dist)/Segments);
        int first=coat==RedPanda?fur:animal!=null?fur:Plume?fur:tailBase[j];
        double bands=look.Print==PrintType.Ring?6:coat==RedPanda?4.4:animal==null?0:animal.Bands;
        if(bands>0){
            double ring=Ease.Ramp(Math.Abs(Ease.Fraction(t*bands+.32)-.5),.255,.193);
            return Velvet(Blend(first,tipPaint,Math.Max(ring,Ease.Ramp(t,.88,.92))),shade);
        }
        int end=look.Print==PrintType.Tips&&look[5]==0?overlayPaint:tipPaint;
        return Velvet(Blend(first,end,Ease.Ramp(t,.66,.76)),shade);
    }
}
