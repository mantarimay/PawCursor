#if PATTERN_CHECKS
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

// Test-only identity providers. Keep normal parsing, signature validation,
// discovery and installation code intact, and never ship these keys.
internal static class CompanionTrust
{
    internal static readonly RSACryptoServiceProvider Key=PatternChecks.MakeKey();
    internal static string Modulus {get{return Convert.ToBase64String(Key.ExportParameters(false).Modulus);}}
    internal const string Exponent="AQAB";
}
internal static class UpdateTrust
{
    internal static readonly RSACryptoServiceProvider Key=PatternChecks.MakeKey();
    internal static string Modulus {get{return Convert.ToBase64String(Key.ExportParameters(false).Modulus);}}
    internal const string Exponent="AQAB";
}

sealed partial class StudioWindow
{
    internal void PickPattern(int code){
        RuntimeChecks.Need(lookTab==1 && Selection.Id==Cat.Siamese && !ChangedLooks(),"drop opened wrong tab");
        using(var b=Frame(1,false)){}
        ClickCard("lookPrint",code);
        TestEnter();
    }
    internal void CheckPatterns(string folder,int code){
        var s=new State{Book=new Roster(),Lang=0,Size=1,Dpi=1,ArtReady=true};
        using(var b=Snapshot(s,0,false)){}
        Opacity=0;ShowInTaskbar=false;Show();
        try{
            if(!PreviewPack(Cat.Siamese) || lookTab!=1 || ChangedLooks())
                throw new InvalidDataException("Import must open markings with a clean draft");
            using(var b=Frame(1,false)){}
            ClickCard("lookPrint",code);
            if((int)looks[Cat.Siamese].Print!=code)throw new InvalidDataException("select print");
            bool paged=AnimalBook.Patterns(Cat.Siamese).Length>7;
            Shot(folder,paged?"studio-pages":"studio",false);
            if(paged)ClickCard("lookPrintPrev",0);
            ClickCard("lookPrint",0);
            if(paged)ClickCard("lookPrintNext",1);
            ClickCard("lookPrint",(int)PrintType.LynxPoint);
            if(looks[Cat.Siamese].Print!=PrintType.LynxPoint)throw new InvalidDataException("restore Lynx Point");
        }finally{Hide();}
    }
}
partial class DesktopCat
{
    internal void LiveSkin(string source,byte[] next,int code){
        var window=Handle;
        lang=0;
        ConnectPackages();
        StartWatching();
        studio.TestOpen(BuildStudioState(1));
        studio.PickPack(source);
        RuntimeChecks.Until(()=>PawCatalog.Current.Stock.ContainsKey(6) && previewKey==null,"live drop");
        studio.PickPattern(code);
        RuntimeChecks.Need(!studio.Visible && roster.Current.Id==6 && (int)Outfits.Saved[6].Print==code,"apply");
        string file=Path.Combine(library.Folder,"stock.slot-6.paw");
        File.WriteAllBytes(file,next);
        RuntimeChecks.Until(()=>PawCatalog.Current.Stock[6].Revision==3,"live pattern update");
        RuntimeChecks.Need((int)Outfits.Saved[6].Print==code,"update deselected pattern");
        File.Delete(file);
        RuntimeChecks.Until(()=>!PawCatalog.Current.Stock.ContainsKey(6),"live removal");
        RuntimeChecks.Need(Handle==window && roster.Current.Id==6 && Outfits.Saved[6].Print==PrintType.Natural,
            "window or selection changed");
    }
}
internal static class PatternChecks
{
    internal static RSACryptoServiceProvider MakeKey(){
        var rsa=new RSACryptoServiceProvider(3072,new CspParameters(24));
        rsa.PersistKeyInCsp=false;
        return rsa;
    }
    static byte[] Sign(byte[] raw,RSACryptoServiceProvider key){
        using(var h=SHA256.Create())return key.SignHash(h.ComputeHash(raw),CryptoConfig.MapNameToOID("SHA256"));
    }
    static byte[] Pack(string raw){
        var bytes=Encoding.UTF8.GetBytes(raw);
        return bytes.Concat(Sign(bytes,CompanionTrust.Key)).ToArray();
    }
    static byte[] Feed(byte[] wire){
        byte[] output;
        var body=wire.Take(wire.Length-384).ToArray();
        var signature=wire.Skip(body.Length).ToArray();
        Reject(()=>SealPattern.Compose(body,signature,"2.4.1",out output));
        var line=SealPattern.Compose(body,signature,"9.0.0",out output);
        Require(wire.SequenceEqual(output),"publisher wire changed");
        string raw="PawCursor-Companions-1\n"+UpdateFeed.Channel+"\n"+line+"\n";
        var data=Encoding.ASCII.GetBytes(raw);
        return Encoding.ASCII.GetBytes(raw+Convert.ToBase64String(Sign(data,UpdateTrust.Key))+"\n");
    }
    static void Require(bool ok,string label){if(!ok)throw new InvalidDataException(label);}
    static void Reject(Action test){
        try{test();}catch(InvalidDataException){return;}
        throw new Exception("Invalid coat accepted");
    }
    static void Swap(CompanionLibrary lib){
        var scan=lib.Scan();
        Require(scan.Faults==0,"Bad catalog: "+scan.Diagnostic);
        Outfits.RefreshCatalog(PawCatalog.Publish(scan));
    }
    static byte[] Render(PetLook look,string file){
        using(var b=AnimalBook.Portrait(Cat.Siamese,look,-.53))
        using(var stream=new MemoryStream()){
            b.Save(stream,System.Drawing.Imaging.ImageFormat.Png);
            if(file!=null)File.WriteAllBytes(file,stream.ToArray());
            return stream.ToArray();
        }
    }
    [STAThread]
    static int Main(string[] args){
        try{
            using(CompanionTrust.Key)using(UpdateTrust.Key){
                if(args.Length==3 && args[0]=="--preview")Preview(File.ReadAllBytes(args[1]),args[2]);
                else Check(File.ReadAllText(args[0]).Replace("\r\n","\n").TrimEnd('\n')+"\n",args[1]);
            }
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
    // Offline authoring. Render from the same authenticated reader and model
    // as the desktop. The test signature never leaves this process.
    static void Preview(byte[] raw,string destination){
        var pack=CompanionPack.Parse(raw.Concat(Sign(raw,CompanionTrust.Key)).ToArray());
        Require(pack.Patterns!=null,"Expected PAWFUR01");
        PawCatalog.Publish(new PawCatalog.Snapshot(new[]{pack},0,null));
        int id=pack.Target,count=1+pack.Patterns.Length;
        using(var canvas=new Bitmap(920,86+count*268))
        using(var g=Graphics.FromImage(canvas))
        using(var title=new Font("Microsoft YaHei UI",25,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var text=new Font("Microsoft YaHei UI",19,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var sub=new Font("Segoe UI",16,FontStyle.Regular,GraphicsUnit.Pixel))
        using(var ink=new SolidBrush(Color.FromArgb(38,36,52)))
        using(var muted=new SolidBrush(Color.FromArgb(107,98,110)))
        using(var accent=new SolidBrush(Color.FromArgb(190,75,21)))
        using(var line=new Pen(Color.FromArgb(231,221,211)))
        using(var cat=new Cat(2)){
            Pocket.PenKit.Quality(g);
            g.Clear(Color.FromArgb(255,251,245));
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.DrawString("PawCursor",title,accent,34,23);
            g.DrawString(pack.Chinese,title,ink,210,23);
            for(int row=0;row<count;row++){
                int y=78+row*268;
                var v=new PetLook();
                if(row!=0)v.Print=pack.Patterns[row-1].Code;
                g.DrawLine(line,36,y,884,y);
                g.DrawString(PartnerTitles.Print((int)v.Print,0),text,ink,35,y+106);
                g.DrawString(PartnerTitles.Print((int)v.Print,2),sub,muted,36,y+141);
                int x=285;
                foreach(double a in new[]{0.0,-.62,-1.92}){
                    using(var b=AnimalBook.Portrait(cat,id,v,a))
                        g.DrawImageUnscaled(b,x-b.Width/2,y+(268-b.Height)/2);
                    x+=237;
                }
            }
            canvas.Save(destination,System.Drawing.Imaging.ImageFormat.Png);
        }
        Console.WriteLine(destination);
    }
    static void Check(string text,string folder){
        Directory.CreateDirectory(folder);
        Console.WriteLine("Output "+folder);
        Preview(Encoding.UTF8.GetBytes(text),Path.Combine(folder,"preview.png"));
        PawCatalog.Publish(new PawCatalog.Snapshot(new CompanionPack[0],0,null));
        var lib=new CompanionLibrary(Path.Combine(folder,"library"));
        Outfits.Load(folder);
        FusionChecks.Verify();
        const int id=Cat.Siamese;
        var plain=PetLook.Original(id);
        var lynx=plain;lynx.Print=PrintType.LynxPoint;
        var original=Render(plain,Path.Combine(folder,"original.png"));
        var before=Render(lynx,Path.Combine(folder,"lynx.png"));
        int count=Cat.CoatCount;
        var wire=Pack(text);
        var tampered=(byte[])wire.Clone();tampered[96]^=1;
        Reject(()=>CompanionPack.Parse(tampered));
        foreach(string bad in new[]{text.Replace("coat 6 2","coat 13 2"),text.Replace("coat 6 2","coat 6 1"),
            text.Replace("slot 1","slot 0"),text.Replace("3 5 2 4","3 0 2 4"),text.Replace(" .42 "," NaN "),
            text.Replace("fffefa","fffffa00"),text.Replace("mark brow","mark script"),text+"run bad\n",
            text+"back 0 .2 1\nback 0 .2 1\nback 0 .2 1\nback 0 .2 1\n",
            text.Substring(0,text.IndexOf("slot 0",StringComparison.Ordinal))})
            Reject(()=>CompanionPack.Parse(Pack(bad)));
        Console.WriteLine("PASS signature, schema, limits");
        string source=Path.Combine(folder,"test-only.paw");
        File.WriteAllBytes(source,wire);
        var stock=UpdatePack.Select(Feed(wire),"9.0.0",1,PawCatalog.Current,false);
        Require(stock.Available && stock.NewCount==0 && stock.Packs[0].Key=="stock.slot-6","stock discovery");
        string header=text.Substring(0,text.IndexOf("slot 0",StringComparison.Ordinal));
        var preset=plain;preset.Collar=CollarType.Bow;
        var bundle=CompanionPack.Parse(Pack(header+"default "+preset.Pack()+"\n"+text.Substring(header.Length)));
        Require(bundle.Look.HasValue && bundle.Look.Value.Equals(preset),"carry forward stock preset");
        var item=lib.Import(source);
        Require(item.Key=="stock.slot-6" && item.Revision==2 && item.Patterns.Length==2,"identity");
        Swap(lib);
        Require(Cat.CoatCount==count && PawCatalog.Current.Extras.Length==0 && AnimalBook.Patterns(id).Length==7 &&
            AnimalBook.Patterns(id).Distinct().Count()==7,"do not replace or duplicate partners");
        Require(Outfits.Saved[id].Equals(plain) && original.SequenceEqual(Render(plain,null)),"default changed");
        Require(before.SequenceEqual(Render(lynx,Path.Combine(folder,"pack-lynx.png"))),"lynx rendering changed");
        var custom=plain;custom.Print=item.Patterns[1].Code;
        var first=Render(custom,Path.Combine(folder,"star.png"));
        Require(!first.SequenceEqual(before) && !first.SequenceEqual(original),"new skin is visually distinct");
        PetLook restored;
        Require(PetLook.Read(id,custom.Pack(),out restored) && custom.Equals(restored) &&
            !PetLook.Read(1,custom.Pack(),out restored),"scope and persistence");
        Require(PartnerTitles.PrintCount>(int)custom.Print && PartnerTitles.Print((int)custom.Print,1)=="星點暹羅" &&
            PartnerTitles.Print((int)custom.Print,2)=="Star Point","localization");
        using(var ui=new StudioWindow())ui.CheckPatterns(folder,(int)custom.Print);
        string extra=text.Substring(text.IndexOf("slot 1",StringComparison.Ordinal)).Replace("slot 1","slot 8")
            .Replace("星点暹罗","测试斑点").Replace("星點暹羅","測試斑點").Replace("Star Point","Test");
        var paged=CompanionPack.Parse(Pack(text+extra));
        PawCatalog.Publish(new PawCatalog.Snapshot(new[]{paged},0,null));
        using(var ui=new StudioWindow())ui.CheckPatterns(folder,(int)paged.Patterns[2].Code);
        Swap(lib);
        Console.WriteLine("PASS import, UI paging, selection, stock fidelity");
        var dressed=custom;dressed.Hat=HatType.Beret;dressed.Collar=CollarType.Scarf;
        dressed[3]=unchecked((int)0xff2391bf);
        var looks=(PetLook[])Outfits.Saved.Clone();looks[id]=dressed;
        Require(Outfits.Save(looks),"save");
        Outfits.Load(folder);
        Require(Outfits.Saved[id].Equals(dressed),"restart lost appearance");
        string changed=text.Replace("coat 6 2","coat 6 3").Replace("mark spot 0 10","mark spot 0 6")
            .Replace("7 3 5","7 1 5").Replace("back .39","back .24").Replace("mark fork 7","mark fork 4");
        int split=changed.IndexOf("slot 1",StringComparison.Ordinal);
        var next=Pack(changed.Substring(0,header.Length)+extra+changed.Substring(split)+
            changed.Substring(header.Length,split-header.Length));
        var feed=Feed(next);
        Require(!UpdatePack.Select(feed,"2.4.1",1,PawCatalog.Current,false).Available,"minimum version ignored");
        var offer=UpdatePack.Select(feed,"9.0.0",2,PawCatalog.Current,false);
        Require(offer.Available && offer.Packs.Length==1 && !offer.Packs[0].New,"automatic stock update");
        lib.InstallApproved(offer.Packs,new[]{next},CancellationToken.None);
        Swap(lib);
        Require(Outfits.Saved[id].Equals(dressed) && AnimalBook.Patterns(id)[7]==dressed.Print &&
            !before.SequenceEqual(Render(lynx,null)) && !first.SequenceEqual(Render(custom,Path.Combine(folder,"star-v3.png"))) &&
            !UpdatePack.Select(feed,"9.0.0",1,PawCatalog.Current,false).Available,"hot revision");
        Reject(()=>lib.Import(source));
        Reject(()=>lib.InstallApproved(offer.Packs,new[]{next},CancellationToken.None));
        string installed=Path.Combine(lib.Folder,item.Key+".paw");
        File.WriteAllBytes(installed,tampered);
        var repaired=lib.Scan();
        Require(repaired.Faults==1 && repaired.Matches(PawCatalog.Current),"damaged file lost good revision");
        File.Delete(installed);Swap(lib);
        dressed.Print=PrintType.Natural;
        Require(Outfits.Saved[id].Equals(dressed) && !Outfits.PrintAllowed(id,custom.Print) &&
            before.SequenceEqual(Render(lynx,null)),"uninstall lost user edits or fallback");
        Outfits.Load(folder);
        Require(Outfits.Saved[id].Equals(dressed),"removed bundle broke cold start");
        Console.WriteLine("PASS signed update, rollback rejection, corruption recovery, hot/cold removal");
        string variant=text.Substring(0,text.IndexOf("slot 0",StringComparison.Ordinal))+
            text.Substring(text.IndexOf("slot 1",StringComparison.Ordinal));
        for(int i=0;i<CoatPattern.Targets;i++){
            var pack=CompanionPack.Parse(Pack(variant.Replace("coat 6 2","coat "+i+" 2")));
            PawCatalog.Publish(new PawCatalog.Snapshot(new[]{pack},0,null));
            var look=PetLook.Original(i);look.Print=pack.Patterns[0].Code;
            Require(Outfits.PrintAllowed(i,look.Print) && !Outfits.PrintAllowed((i+1)%12,look.Print),"owner");
            using(var image=AnimalBook.Portrait(i,look,1.2))Require(image.Width>0,"profile");
        }
        Console.WriteLine("PASS all 12 short-haired cat templates");
        DesktopCat.CheckLivePacks(Path.Combine(folder,"live"),app=>app.LiveSkin(source,next,(int)custom.Print));
        Console.WriteLine("PASS real drag/drop, apply, watcher and removal in same window");
    }
}
#endif
