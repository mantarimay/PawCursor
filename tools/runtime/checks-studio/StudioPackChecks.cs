#if PAW_PACKS
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

// Compile alongside tools/animals/tests/Panel.cs and the normal pack build
// sources in a separate executable, with /main:StudioPackChecks. Pass an
// optional output directory. Never use the live Studio settings directory.
internal static class StudioPackChecks
{
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            string parent=args.Length==0?Path.GetTempPath():Path.GetFullPath(args[0]);
            string folder=Path.Combine(parent,"studio-check-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            Console.WriteLine("Studio check output "+folder);
            using(var studio=new StudioWindow())studio.CheckPacks(folder);
            return 0;
        }
        catch(Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }
}

sealed partial class StudioWindow
{
    string root;
    readonly List<CompanionPack> rows=new List<CompanionPack>();

    // Exercise the real in-memory catalog and Studio. Package decoding and
    // filesystem watching are tested separately, outside the gallery.
    void AddPacks(string name,string kind,int count,bool separate)
    {
        int index=Array.FindIndex(AnimalBook.OriginalItems,c=>c.Kind==kind);
        Check(index>=0,"Missing template "+kind);
        for(int i=0;i<count;i++)
        {
            var c=AnimalBook.OriginalItems[index].Copy();
            string suffix=name+i;
            c.Label="模型"+suffix;
            c.English="Studio "+suffix;
            rows.Add(new CompanionPack{
                Template=index+AnimalBook.First,Model=c,Scale=1,Revision=1,
                Key="studio."+suffix,Family=separate?suffix:"",
                Chinese="测试"+suffix,English="Test "+suffix,Digest=kind+"-"+suffix
            });
        }
    }

    // Exercise Visible, Enter and Esc without activating or displaying a window.
    protected override bool ShowWithoutActivation {get{return true;}}
    void CheckPreview()
    {
        int id=PawCatalog.IdFor("studio.flight59");
        Check(!PreviewPack(id),"Preview while hidden");
        Location=new Point(-30000,-30000);
        Opacity=0;
        ShowInTaskbar=TopMost=false;
        Show();
        try
        {
            var before=Book.Current;
            int chosen=-1;
            Chosen+=delegate(Partner next){chosen=next.Id;};
            activeTab=3;
            Check(!PreviewPack(0) && !PreviewPack(-1) && !PreviewPack(256),"Invalid preview id");
            Check(PreviewPack(id) && Selection.Id==id && activeTab==0 && detailView,"Drop preview");
            Check(before.Equals(Book.Current) && chosen==-1 && !ChangedLooks(),"Unrequested commit");
            Render();
            using(var tile=new Bitmap(80,80))
            using(var g=Graphics.FromImage(tile))Portrait(g,id,R(0,0,80,80));
            Check(heads[id]!=null,"Portrait cache was not populated");
            var ordered=rows.ToArray();
            Swap(delegate{rows.AddRange(ordered.Reverse());});
            Check(Visible && detailView && Selection.Id!=id &&
                Selection.Id==PawCatalog.IdFor("studio.flight59"),"Reorder in open Studio");
            Swap(delegate{rows.AddRange(ordered);});
            Check(Selection.Id==id && !ChangedLooks(),"Lost live preview");
            Message msg=new Message();
            Check(ProcessCmdKey(ref msg,Keys.Escape) && !detailView && chosen==-1,"Preview Esc");
            BeginTry();
            Check(CatalogBusy && !PreviewPack(id),"Interrupted trial");
            EndTry();
            Revise(new PetLook{Hat=HatType.Knit});
            Check(CatalogBusy && !PreviewPack(PawCatalog.IdFor("studio.v8")),"Interrupted edit");
            Rewind(true);
            Check(!CatalogBusy && PreviewPack(id),"Unable to preview after undo");
            Check(ProcessCmdKey(ref msg,Keys.Enter) && chosen==id,"Preview Enter");
            Console.WriteLine("PASS preview, live reorder, Esc, Enter, trial and edit guards");
        }
        finally{HidePanel();}
    }

    static void Check(bool ok,string why){if(!ok)throw new InvalidDataException(why);}
    void Render(){using(var bmp=Frame(1,false)){}}
    bool SaveTestDraft()
    {
        // Avoid a modal warning if the scratch directory is read-only.
        if(!Outfits.Save(looks))return false;
        dressBaseline=Outfits.Saved;
        return true;
    }
    void Swap(Action setup)
    {
        rows.Clear();
        setup();
        int[] map=PawCatalog.Publish(new PawCatalog.Snapshot(rows,0,null));
        Outfits.RefreshCatalog(map);
        Book.RefreshPacks();
        CatalogChanged(map);
        Check(art.Count==0 && zones.Count==0 && heads.All(h=>h==null),"Cached data after refresh");
        Render();
    }
    void VerifyLine(string name,int limit,string file)
    {
        int groupId=IndexOf(name);
        for(int n=0;page!=TilePage(groupId) && n<PageCount;n++)ClickCard("lookNext",0);
        ClickCard("lookSpecies",groupId);
        var list=PresetLine;
        int pages=(list.Count+limit-1)/limit;
        Check(pages>1,"too few pages "+name);
        bool grouped=Group.Tabs;
        for(int p=0;p<pages;p++)
        {
            if(p>0)ClickCard(grouped?"lookPageNext":"lookSub",p);
            var roles=zones.Where(z=>z.Tag=="role").ToList();
            Check(roles.Select(z=>z.Index).SequenceEqual(list.Skip(p*limit).Take(limit)),"page order "+name+" "+p);
            foreach(var z in roles){
                Check(z.Rect.Bottom<579 && z.Rect.Right<=961 && z.Rect.Left>=411 && z.Rect.Top>=259 && z.Rect.Width>=99,"overflow "+name+" "+z.Rect.ToString());
                foreach(var other in zones){
                    if(other.Tag==z.Tag && other.Index==z.Index)continue;
                    Check(!other.Rect.IntersectsWith(z.Rect),"overlap "+name+" "+z.Tag+" "+other.Tag);
                }
            }
            ClickCard("role",roles.Last().Index);
            if(p==0)Shot(root,file,false);
        }
        int selected=Selection.Id;
        if(grouped)
        {
            ClickCard("lookBreed",1);
            ClickCard("lookBreed",0);
            Check(selected==Selection.Id,"line not remembered");
            ClickCard("lookPageNext",0);
        }
        else ClickCard("lookSub",0);
        Check(Selection.Id==list.First(),"failed wrapping to start");
        TurnCollection(-1);Render();Check(Selection.Id==list.Last(),"backward cycle "+name);
        TurnCollection(1);Render();Check(Selection.Id==list.First(),"forward cycle "+name);
        ClickCard("lookAll",0);
        Console.WriteLine("PASS "+name+" presets "+list.Count+" pages "+pages);
    }
    internal void CheckPacks(string folder)
    {
        root=folder;
        var s=new State{Book=new Roster(),Lang=0,Size=1,Dpi=1,ArtReady=true};
        folder=Path.Combine(folder,"settings");
        Directory.CreateDirectory(folder);
        string native=Path.Combine(folder,"outfits-v1.txt"),packs=Path.Combine(folder,"outfits-packs.txt");
        Outfits.Load(folder);
        using(var b=Snapshot(s,0,false)){}
        Action large=delegate {
            AddPacks("v","fox",44,false);
            AddPacks("bird","duck",31,false);
            AddPacks("pet","hamster-syrian",13,false);
            AddPacks("fer","ferret",19,false);
            AddPacks("flight","duck",60,true);
        };
        Swap(large);
        Check(Cat.CoatCount==256,"cap");
        Check(IndexOf("pack.flight59")>=0 && AnimalBook.For(255).Code=="pack.flight59","waddle independent group");
        Check(PageCount>3,"too few group pages");
        int tiles=0;
        for(int p=0;p<PageCount;p++){
            if(p>0)ClickCard("lookNext",0);
            tiles+=zones.Count(z=>z.Tag=="lookSpecies");
        }
        Check(tiles==AnimalBook.Groups.Length,"species count");
        Shot(root,"endgroup",false);
        ClickCard("lookSpecies",IndexOf("pack.flight59"));Check(Selection.Id==255,"last item");ClickCard("lookAll",0);
        Console.WriteLine("PASS "+tiles+" species groups, "+PageCount+" pages, id 255");
        VerifyLine("fox",15,"newfox");
        VerifyLine("birds",15,"newbird");
        VerifyLine("hamster",5,"newham");
        VerifyLine("mustelid",15,"newferret");
        CheckPreview();
        using(var b=Snapshot(s,0,false)){}
        int oldFox=PawCatalog.IdFor("studio.v8"),oldBird=PawCatalog.IdFor("studio.bird0");
        OpenSpecies(IndexOf("fox"));ChooseId(oldFox);Render();
        ClickCard("lookTab",2);ClickCard("lookHat",3);ClickCard("lookNeck",3);
        var changedFox=looks[oldFox];
        OpenSpecies(IndexOf("birds"));ChooseId(oldBird);Revise(new PetLook{Hat=HatType.Beret});
        var changedBird=looks[oldBird];
        looks[0].Hat=HatType.Leaf;looks[Outfits.Figure].Hat=HatType.Knit;
        var oldCat=looks[0];var oldDoll=looks[Outfits.Figure];
        Check(SaveTestDraft(),"persist");
        Check(File.Exists(native)&&File.Exists(packs),"two outfit paths");
        string oldLegacy=File.ReadAllText(native);
        Check(File.ReadAllLines(native).Length==2 && oldLegacy.Contains("0 ")&&oldLegacy.Contains("256 "),"legacy rows");
        Check(File.ReadAllLines(packs).Length==2 && File.ReadAllText(packs).Contains("studio.v8 "),"pack rows");
        Check(!ChangedLooks(),"draft after save");
        var mixed=(PetLook[])Outfits.Saved.Clone();
        mixed[oldFox].Hat=HatType.Leaf;mixed[0].Hat=HatType.Ribbon;
        var oldPack=File.ReadAllText(packs);
        using(var locked=File.Open(native,FileMode.Open,FileAccess.Read,FileShare.None))
            Check(!Outfits.Save(mixed),"locked legacy should report failure");
        Check(File.ReadAllText(native)==oldLegacy&&File.ReadAllText(packs)==oldPack,"first write not rolled back");
        Check(Outfits.Saved[oldFox].Equals(changedFox) && Outfits.Saved[0].Equals(oldCat),"failed save changed memory");
        using(var locked=File.Open(packs,FileMode.Open,FileAccess.Read,FileShare.None))
            Check(!Outfits.Save(mixed),"locked external should report failure");
        Check(File.ReadAllText(native)==oldLegacy&&File.ReadAllText(packs)==oldPack,"second failed save changed data");
        Console.WriteLine("PASS locked mixed save rollback");
        Check(!CatalogBusy,"panel should not block refresh");
        Action swapped=delegate{
            AddPacks("bird","duck",3,false);
            AddPacks("flight","duck",2,true);
            AddPacks("v","fox",10,false);
        };
        Swap(swapped);
        int fox=PawCatalog.IdFor("studio.v8"),bird=PawCatalog.IdFor("studio.bird0");
        Check(fox!=oldFox && bird!=oldBird && Selection.Id==bird && detailView,"selection survived");
        Check(Outfits.Saved[fox].Equals(changedFox) && Outfits.Saved[bird].Equals(changedBird),"swapped stable styles");
        Check(Outfits.Saved[0].Equals(oldCat)&&Outfits.Saved[256].Equals(oldDoll),"native and doll preserved");
        Check(!ChangedLooks(),"unrelated drafts changed");
        Check(lastIds[IndexOf("fox")]==fox,"fox group remembered");
        ClickCard("lookUndo",0);Check(!looks[bird].Equals(changedBird),"undo");
        ClickCard("lookRedo",0);Check(looks[bird].Equals(changedBird),"redo");
        ClickCard("lookAll",0);ClickCard("lookSpecies",IndexOf("fox"));Check(Selection.Id==fox,"fox navigation");
        ClickCard("lookUndo",0);Check(!looks[fox].Equals(changedFox),"fox undo");
        ClickCard("lookRedo",0);Check(looks[fox].Equals(changedFox),"fox redo");
        Console.WriteLine("PASS reorder, selection, line memory, undo and redo, old presets");
        var changedPrint=looks[fox];changedPrint.Print=PrintType.Tips;Revise(changedPrint);changedPrint.Hat=HatType.Leaf;Revise(changedPrint);
        Check(SaveTestDraft(),"save new texture");
        Swap(delegate{AddPacks("v","hamster-syrian",10,false);});
        int ham=PawCatalog.IdFor("studio.v8");
        Check(Selection.Id==ham && looks[ham].Equals(PetLook.Original(ham)),"bad texture applied to new shape");
        Check(History(undoLooks,ham).All(q=>Outfits.PrintAllowed(ham,q.Print)),"incompatible undo texture retained");
        Swap(swapped);
        Check(Selection.Id==fox && looks[fox].Equals(changedPrint),"temporarily incompatible data lost");
        Console.WriteLine("PASS incompatible pack update, retained valid history, original compatible reinstall");
        changedFox=changedPrint;
        Swap(delegate{AddPacks("bird","duck",1,false);});
        Check(Selection.Id==0 && !detailView,"removed active preview");
        OpenSpecies(IndexOf("birds"));ChooseId(PawCatalog.IdFor("studio.bird0"));
        Revise(new PetLook{Hat=HatType.Ribbon});changedBird=looks[Selection.Id];
        Check(SaveTestDraft(),"save remaining");
        Check(File.ReadAllText(native)==oldLegacy,"pack edit rewrote legacy data");
        Check(File.ReadAllText(packs).Contains("studio.v8 "),"missing inactive row");
        File.AppendAllText(native,"89 "+oldCat.Pack()+Environment.NewLine);
        Outfits.Load(folder);Check(Outfits.Saved[89].Equals(changedBird),"legacy numeric row stole new slot");
        Swap(swapped);
        Check(Outfits.Saved[fox].Equals(changedFox),"reinstalled look after reload");
        Outfits.Load(folder);Check(Outfits.Saved[fox].Equals(changedFox),"restart lost installed look");
        ChooseId(fox);Revise(PetLook.Original(fox));Check(SaveTestDraft(),"reset");
        Check(!File.ReadAllText(packs).Contains("studio.v8 "),"reset wrote default row");
        File.Move(native,native+".hold");
        Outfits.Load(folder);Check(Outfits.Saved[bird].Equals(changedBird),"missing legacy skipped new outfits");
        Console.WriteLine("PASS remove, reinstall, disk restart, absent legacy, reset");
        Swap(delegate{AddPacks("v","fox",PawCatalog.MaxExternal,false);});
        OpenSpecies(IndexOf("fox"));Render();ClickCard("lookSub",11);ClickCard("role",255);
        Check(Selection.Id==255,"last large preset");
        Shot(root,"maxfox",true);
        Swap(delegate{});
        Check(Cat.CoatCount==89 && !ChangedLooks(),"purge");
        Console.WriteLine("PASS full capacity and removal of all extra models");
    }
}
#endif
