using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;

sealed partial class StudioWindow
{
    static readonly int[] swatches={
        0xfffcf4,0xefdabc,0xd79d69,0xb96738,0x794c3a,0x453034,0xa6a6ae,0x576272,0x292436,
        0xffc663,0xcb453c,0xf6909e,0x9b75c2,0x506eb8,0x77bfd6,0x238778,0x87a65b,0xa6dbbf
    };
    static readonly string[] hatsZh={"不戴","小绿芽","贝雷帽","毛线帽","蝴蝶结"};
    static readonly string[] hatsEn={"None","Sprout","Beret","Beanie","Ribbon"};
    static readonly string[] collarsZh={"不戴","围巾","铃铛","领结","三角巾"};
    static readonly string[] collarsEn={"None","Scarf","Bell","Bow tie","Bandana"};
    static readonly string[] partsZh={"主色","胸腹","花纹","眼睛","爪子","尾巴","头饰","颈饰"};
    static readonly string[] partsEn={"Coat","Chest","Markings","Eyes","Paws","Tail","Head","Neck"};
    string AreaLabel(int index){
        var a=AnimalBook.Get(Selection.Id);
        if(index==8&&family!=0)return T("贴花","Print");
        if(index==0&&family!=0)return T("主色","Base");
        if(index==8)return PartnerTitles.Print((int)looks[Selection.Id].Print,current.Lang);
        if(a!=null&&a.Group=="mustelid"){
            if(index==2)return T("面罩背毛","Mask / back");
            if(index==5)return T("尾尖","Tail tip");
        }
        if(index==2&&looks[Selection.Id].IsBlush(Selection.Id))return looks[Selection.Id].Print==PrintType.Cheeks?T("腹斑","Dots"):T("脸颊","Cheek");
        if(index==2&&looks[Selection.Id].IsLining(Selection.Id))return T("耳内","Inner ear");
        if(a!=null&&a.Muzzle==MuzzleType.Smooth&&index<6){
            bool insect=a.Gait==GaitType.Bee||a.Gait==GaitType.Butterfly||a.Gait==GaitType.Ladybird;
            if(index==1&&insect)return T("翅面","Wings");
            if(index==2&&a.Gait==GaitType.Pear)return a.Layout==SurfaceLayout.Shorts?T("小黄裤","Shorts"):T("暖色阴影","Shading");
            if(index==4){
                if(a.Gait==GaitType.Pear)return T("手掌","Hands");
                if(a.Gait==GaitType.Slither)return T("舌尖","Tongue");
                return T("脚掌","Feet");
            }
            if(index==5){
                if(a.Gait==GaitType.Pear)return T("脚掌","Feet");
                if(a.Gait==GaitType.Leap)return T("颊斑","Cheeks");
                if(insect)return T("触角","Antennae");
                return T("尾尖","Tail tip");
            }
        }
        if(index==5&&a!=null&&a.Ham!=null)return T("耳内和尾","Ears / tail");
        if(index==5&&Selection.Id==3)return T("橘斑","Ginger");
        if(a!=null&&a.Gait==GaitType.Waddle){
            if(index==4)return T("嘴和脚","Beak");
            if(index==5)return T("翅膀","Wings");
        }
        if(index==5&&a!=null&&a.Bands>0)return T("尾环","Bands");
        return T(partsZh[index],partsEn[index]);
    }
    string GroupName(AnimalFamily group){return T(group.Zh,group.En);}
    struct PortraitKey : IEquatable<PortraitKey>
    {
        readonly int id,angle;
        readonly bool outline;
        readonly PetLook look;
#if PAW_PACKS
        readonly string key;
#endif
        internal PortraitKey(int id,PetLook look,int angle)
        {
            this.id=id;this.angle=angle;this.look=look;outline=Cat.BodyOutline;
#if PAW_PACKS
            key=PawCatalog.KeyFor(id);
#endif
        }
        public bool Equals(PortraitKey other)
        {
#if PAW_PACKS
            if(key!=other.key)return false;
#endif
            return id==other.id && angle==other.angle && outline==other.outline && look.Equals(other.look);
        }
        public override bool Equals(object other){return other is PortraitKey && Equals((PortraitKey)other);}
        public override int GetHashCode(){return ((id*397+angle)*31+(int)look.Print)*31+(int)look.Hat*5+(int)look.Collar;}
    }
    // The first gallery uses one character and all five balls. A tiny,
    // bounded copy of their exact premultiplied pixels avoids rebuilding
    // six complete animated bodies after the desktop evicts those bodies.
    // A PNG round-trip can round partially transparent edge colours.
    sealed class FigureIcons
    {
        readonly PortraitKey[] keys;
        readonly Size[] sizes;
        readonly byte[] packed;
        internal FigureIcons(PortraitKey[] slots,Dictionary<PortraitKey,Bitmap> images)
        {
            keys=(PortraitKey[])slots.Clone();
            sizes=new Size[keys.Length];
            using(var bytes=new MemoryStream()){
                using(var zip=new DeflateStream(bytes,CompressionLevel.Fastest,true)){
                    for(int i=0;i<keys.Length;i++){
                        var image=images[keys[i]];
                        sizes[i]=image.Size;
                        CopyPixels(image,zip,true);
                    }
                }
                packed=bytes.ToArray();
            }
        }
        internal bool Matches(PortraitKey[] slots)
        {
            for(int i=0;i<keys.Length;i++)if(!keys[i].Equals(slots[i]))return false;
            return true;
        }
        internal void Restore(Dictionary<PortraitKey,Bitmap> images)
        {
            using(var bytes=new MemoryStream(packed,false))
            using(var zip=new DeflateStream(bytes,CompressionMode.Decompress)){
                for(int i=0;i<keys.Length;i++){
                    var image=new Bitmap(sizes[i].Width,sizes[i].Height,PixelFormat.Format32bppPArgb);
                    try{CopyPixels(image,zip,false);images.Add(keys[i],image);}
                    catch{image.Dispose();throw;}
                }
            }
        }
        static void CopyPixels(Bitmap image,Stream stream,bool save)
        {
            var row=new byte[image.Width*4];
            var pixels=image.LockBits(new Rectangle(Point.Empty,image.Size),
                save?ImageLockMode.ReadOnly:ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
            try{
                for(int y=0;y<pixels.Height;y++){
                    var address=IntPtr.Add(pixels.Scan0,pixels.Stride*y);
                    if(save){
                        Marshal.Copy(address,row,0,row.Length);
                        stream.Write(row,0,row.Length);
                    }else{
                        for(int offset=0;offset<row.Length;){
                            int count=stream.Read(row,offset,row.Length-offset);
                            if(count==0)throw new EndOfStreamException();
                            offset+=count;
                        }
                        Marshal.Copy(row,0,address,row.Length);
                    }
                }
            }finally{image.UnlockBits(pixels);}
        }
    }
    readonly PortraitKey[] figureSlots=new PortraitKey[6];
    FigureIcons galleryIcons;
    Cat portraitRenderer;
    Bitmap RenderPortrait(int id,PetLook v,double angle){
        if(portraitRenderer==null)portraitRenderer=Renderer(galleryScratch,2);
        return AnimalBook.Portrait(portraitRenderer,id,v,angle);
    }
    Bitmap Sample(int id,PetLook v,int angle,int icon=-1){
        var key=new PortraitKey(id,v,angle);
        if(icon>=0)figureSlots[icon]=key;
        Bitmap b;
        if(!art.TryGetValue(key,out b)){
            if(art.Count>=64)ClearLooks();
            b=id>=Outfits.Figure?Pocket.Art.StyledPortrait(id-Outfits.Figure,v):RenderPortrait(id,v,angle*.01);
            art.Add(key,b);
        }
        return b;
    }
    void ArtTile(Graphics g,RectangleF r,int id,PetLook v,string tag,int k,string label,bool on,int angle,float size,string info){
        bool hover=IsHover(tag,k);
        FillRound(g,r,12,on?peach:hover?panel:soft,on||hover?accent:line,on?1.6f:1);
        float bottom=r.Bottom-(info==null?25:49);
        float h=bottom-r.Y;
        float side=Math.Min(r.Width+4,h+6);
        float x=r.Left+(r.Width-side)*.5f,y=r.Top+(h-side)*.5f+2;
        g.DrawImage(Sample(id,v,angle),R(x,y,side,side));
        Write(g,label,R(r.X+3,bottom-1,r.Width-6,22),size,on?accentInk:ink,true);
        if(info!=null)Write(g,info,R(r.X+2,bottom+19,r.Width-4,22),11.5f,muted);
        if(on)Check(g,r.Right-13,r.Y+13);
        AddZone(r,tag,k,label,on);
    }
    void HistoryButton(Graphics g,float x,bool undo){
        var box=R(x,138,62,30);
        string label=undo?T("撤销","Undo"):T("重做","Redo");
        bool enabled=History(undo?undoLooks:redoLooks,LookId).Count>0;
        if(enabled)Btn(g,box,label,undo?"lookUndo":"lookRedo",0,false,12,true);
        else Write(g,label,box,12,Color.FromArgb(125,muted));
    }
    void Presets(Graphics g){
        if(family!=0){DollPresets(g);return;}
#if PAW_PACKS
        if(HamsterCards){HamsterPresets(g);return;}
#else
        if(Group.Code=="hamster"){HamsterPresets(g);return;}
#endif
        var presets=VisiblePresets;
        int cols=presets.Count>8?5:presets.Count>3?4:3;
        int rows=(presets.Count+cols-1)/cols;
        float gap=8, w=(Rw-gap*(cols-1))/cols;
        float h=rows==1?184:rows==2?136:94;
        for(int i=0;i<presets.Count;i++){
            int id=presets[i];
            var tile=R(Rx+(i%cols)*(w+gap),269+(i/cols)*(h+gap),w,h);
            bool changed=!looks[id].Equals(PetLook.Original(id));
            string info=rows==1?(changed?T("已搭配","Styled"):T("默认搭配","Default")):null;
            ArtTile(g,tile,id,looks[id],"role",id,Loc.Coats[id],id==Selection.Id,-67,rows==1?14:12,info);
            if(changed&&rows>1)Dot(g,tile.Left+12,tile.Top+13,3.2f,green);
        }
        if(rows==1){
            Write(g,T("每一款都能单独调整花色和配件。","Each preset keeps its own colours and accessories."),R(Rx,471,Rw-154,31),12.5f,muted,false,true);
            if(presets.Count>1)Btn(g,R(Rx+405,470,144,31),T("换一款看看","Surprise me"),"lookRandom",0,false,12.5f);
            Btn(g,R(Rx,518,269,40),T("调整花色   ›","Edit markings   ›"),"lookTab",1,true,13);
            Btn(g,R(Rx+279,518,270,40),T("试戴配件   ›","Try accessories   ›"),"lookTab",2,false,13);
        }
    }
    int printPage=-1,printOwner=-1;
    const int PrintsPerPage=5;
    void FurEditor(Graphics g,int id,PetLook look){
        int index=0;
#if PAW_PACKS
        var animal=AnimalBook.Get(id);
        bool frontal=animal!=null && animal.Group=="milkfrog";
#else
        bool frontal=Group.Code=="milkfrog";
#endif
        var options=AnimalBook.Patterns(id);
        int start=0,count=options.Length;
        float margin=0;
        if(count>7){
            int pages=(count+PrintsPerPage-1)/PrintsPerPage;
            if(printOwner!=id||printPage<0||printPage>=pages)
                printPage=Math.Max(0,Array.IndexOf(options,look.Print))/PrintsPerPage;
            printOwner=id;
            start=Math.Min(printPage*PrintsPerPage,count-PrintsPerPage);
            count=PrintsPerPage;
            margin=36;
            Btn(g,R(Rx,294,28,44),"‹","lookPrintPrev",(printPage+pages-1)%pages,false,20);
            Btn(g,R(Rx+Rw-28,294,28,44),"›","lookPrintNext",(printPage+1)%pages,false,20);
        }
        for(int p=start;p<start+count;p++){
            var print=options[p];
            var v=look;v.Print=print;int n=(int)print;
            string label=PartnerTitles.Print(n,current.Lang);
            float width=(Rw+8f-2*margin)/count;
            var tile=R(Rx+margin+index*width,268,width-8,98);
            int angle=frontal?0:print==PrintType.Saddle||print==PrintType.Ring?-123:-53;
            ArtTile(g,tile,id,v,"lookPrint",n,label,look.Print==print,angle,count==7?11:12,null);
            index++;
        }
        int nParts=look.Print==PrintType.Natural?6:7;
        float dx=(Rw+6)/nParts;
        for(int col=0;col<nParts;col++){
            int i=col==6?8:col;
            var r=R(Rx+dx*col,379,dx-6,51);
            bool on=i==colorPart;
            if(on||IsHover("lookPart",i))FillRound(g,r,11,on?peach:panel,on?accent:line,1);
            float mid=r.Left+r.Width*.5f;
            Dot(g,mid,r.Y+14,10.9f,line);
            Dot(g,mid,r.Y+14,10,Color.FromArgb(look.Colour(id,i)));
            Write(g,AreaLabel(i),R(r.Left,r.Y+25,r.Width,24),12,on?accentInk:muted,on);
            AddZone(r,"lookPart",i,AreaLabel(i),on);
        }
        ColourPanel(g,id,look,colorPart,449);
    }
    void Jewelry(Graphics g,int id,PetLook look){
        for(int row=0;row<2;row++){
            bool hat=row==0;
            float y=268+100*row;
            string label=hat?T("头饰","Head"):T("颈饰","Neck");
            Write(g,label,R(Rx,y,50,90),13,ink,true,true);
            for(int i=0;i<5;i++){
                var v=look;
                if(hat)v.Hat=(HatType)i;else v.Collar=(CollarType)i;
                bool on=hat?(int)look.Hat==i:(int)look.Collar==i;
                var tile=R(Rx+51+101*i,y,94,91);
                string name=hat?T(hatsZh[i],hatsEn[i]):T(collarsZh[i],collarsEn[i]);
                ArtTile(g,tile,id,v,hat?"lookHat":"lookNeck",i,name,on,-59,12,null);
            }
        }
        for(int i=6;i<=7;i++){
            var r=R(Rx+(i-6)*113,471,105,31);
            bool on=wearPart==i;
            FillRound(g,r,8,on?peach:soft,IsHover("lookPart",i)||on?accent:line,1);
            Dot(g,r.Left+17,r.Top+15.5f,9,line);
            Dot(g,r.Left+17,r.Top+15.5f,8,Color.FromArgb(look.Colour(id,i)));
            string name=AreaLabel(i)+T("颜色"," tone");
            Write(g,name,R(r.Left+28,r.Top,73,31),12,on?accentInk:ink,on);
            AddZone(r,"lookPart",i,name,on);
        }
        bool off=wearPart==6?look.Hat==HatType.None:look.Collar==CollarType.None;
        if(off)Write(g,wearPart==6?T("先选一件头饰","Choose headwear first"):T("先选一件颈饰","Choose neckwear first"),R(Rx+234,470,315,31),12.5f,muted);
        else ColourPanel(g,id,look,wearPart,470);
    }
    void ColourPanel(Graphics g,int id,PetLook look,int part,float y){
        int rgb=look.Colour(id,part);
        if(part<6||part==8)Write(g,AreaLabel(part)+T("颜色"," colour"),R(Rx,y,207,31),13,ink,true,true);
        Btn(g,R(Rx+226,y,113,31),Hex(rgb),"lookHex",0,false,12.5f);
        Btn(g,R(Rx+347,y,102,31),T("更多颜色","More…"),"lookMore",0,false,12);
        Btn(g,R(Rx+457,y,92,31),T("恢复原色","Default"),"lookDefault",0,false,12);
        float x=Rx,y2=y+44,w=part<6||part==8?39.5f:30.5f;
        for(int i=0;i<swatches.Length;i++){
            if((part<6||part==8)&&i==9){y2+=37;x=Rx;}
            if(part<6||part==8)x=Rx+(i%9)*62.5f;
            else x=Rx+i*w;
            var r=R(x,y2,part<6||part==8?49:29,part<6||part==8?29:36);
            bool on=(rgb&0xffffff)==swatches[i];
            var color=C(swatches[i]);
            if(part<6||part==8){
                FillRound(g,r,9,color,on?accent:IsHover("lookPaint",i)?ink:line,on?2:1);
                if(on)Check(g,r.Right-7,r.Bottom-6);
            }else{
                float cx=r.X+14,cy=r.Y+16;
                Dot(g,cx,cy,13.3f,on?accent:IsHover("lookPaint",i)?ink:line);
                Dot(g,cx,cy,on?10.5f:12.35f,color);
            }
            AddZone(r,"lookPaint",i,Hex(swatches[i]),on);
        }
    }
}
