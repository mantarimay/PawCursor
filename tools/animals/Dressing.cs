using System;
using System.Globalization;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Pocket;

sealed partial class StudioWindow
{
    string T(string zh,string en){return current.Lang<=1?zh:en;}
    bool detailView;
    int view;
    bool Inspecting{get{return family==0&&activeTab==0&&detailView&&view!=0;}}
    static readonly double[] angles={0,0,-1.41,1.41,Math.PI};
    Posture InspectionPose(){
        Posture p=Moves.Idle(now);
        var a=AnimalBook.Get(Selection.Id);
        if(a!=null)AnimalMotion.Expression(a,ref p,"idle",now);
        p.yaw=angles[view];
        p.look.x*=.35;p.look.z*=.46;
        p.open=1;p.happy=0;p.gazeX=p.gazeY=0;
        return p;
    }
    void ViewButtons(Graphics g){
        string[] labels={T("互动","Play"),T("正面","Front"),T("左侧","Left"),T("右侧","Right"),T("背面","Back")};
        Bar(g,R(42,411,326,34),labels,view,"lookView",12.5f);
    }
    int lookTab,colorPart=0,wearPart=6;
    PetLook[] looks;
    int[] lastIds;
    readonly Dictionary<PortraitKey,Bitmap> art=new Dictionary<PortraitKey,Bitmap>();
    readonly Dictionary<int,Stack<PetLook>> undoLooks=new Dictionary<int,Stack<PetLook>>(),redoLooks=new Dictionary<int,Stack<PetLook>>();
    AnimalFamily Group { get{return AnimalBook.For(drafts[0].Id);} }
    int LookId{get{return family==0?Selection.Id:Outfits.Figure+Shelf.Character(Selection.Id);}}
    void ClearLooks(){
        foreach(Bitmap b in art.Values)b.Dispose();
        art.Clear();
    }
    void StartDress(){
        if(looks==null || looks.Length!=Outfits.Saved.Length || ReferenceEquals(looks,Outfits.Saved))
            looks=new PetLook[Outfits.Saved.Length];
        Array.Copy(Outfits.Saved,looks,looks.Length);
#if PAW_PACKS
        dressBaseline=Outfits.Saved;
#endif
        undoLooks.Clear();redoLooks.Clear();
        if(lastIds==null){
            lastIds=new int[AnimalBook.Groups.Length];
            for(int i=0;i<lastIds.Length;i++)lastIds[i]=AnimalBook.Groups[i].Presets[0];
        }
        RememberPreset(drafts[0].Id);
        KeepCostume(drafts[1].Id);KeepCostume(drafts[2].Id);
        lookTab=colorPart=0;wearPart=6;
    }
    void RememberPreset(int id){
        if(looks!=null&&looks[id].Print==PrintType.Natural&&colorPart==8)colorPart=2;
        if(id>=Outfits.Figure)return;
        var selected=AnimalBook.For(id);
        if(selected.Tabs)lineMemory[AnimalBook.LineKey(id)]=id;
        int index=Array.IndexOf(AnimalBook.Groups,selected);
        lastIds[index]=id;
        page=TilePage(index);
    }
    void ShowSpecies(){
        detailView=false;view=0;
        RememberPreset(drafts[0].Id);
        page=TilePage(family==0?Array.IndexOf(AnimalBook.Groups,Group):-family);
        focus=-1;places=false;
        Invalidate();
    }
    void OpenSpecies(int i){
        if(i<0||i>=lastIds.Length)return;
        SelectFamily(0);
        detailView=true;view=0;lookTab=colorPart=0;wearPart=6;
        focus=-1;
        ChooseId(lastIds[i]);
    }
    bool ChangedLooks(){
        if(looks!=null)for(int i=0;i<looks.Length;i++)if(!looks[i].Equals(Outfits.Saved[i]))return true;
        return false;
    }
    bool SaveDress(){
        if(Outfits.Save(looks)){
#if PAW_PACKS
            dressBaseline=Outfits.Saved;
#endif
            return true;
        }
        current.Saved=false;
        MessageBox.Show(this,T("搭配保存失败，当前编辑仍保留。请检查本地目录的写入权限。","Unable to save the looks. Your drafts are still here."),"PawCursor",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        Invalidate();
        return false;
    }
    static Stack<PetLook> History(Dictionary<int,Stack<PetLook>> map,int id){
        Stack<PetLook> stack;
        if(!map.TryGetValue(id,out stack)){stack=new Stack<PetLook>();map.Add(id,stack);}
        return stack;
    }
    void Revise(PetLook next){
        int id=LookId;
        if(next.Equals(looks[id]))return;
        History(undoLooks,id).Push(looks[id]);History(redoLooks,id).Clear();
        looks[id]=next;RememberPreset(id);ClearLooks();Invalidate();
    }
    void Rewind(bool undo){
        int id=LookId;
        var from=History(undo?undoLooks:redoLooks,id);
        if(from.Count==0)return;
        History(undo?redoLooks:undoLooks,id).Push(looks[id]);
        looks[id]=from.Pop();printPage=-1;RememberPreset(id);ClearLooks();Invalidate();
    }
    void TurnCollection(int direction){
        if(detailView){if(family!=3)CyclePreset(direction);return;}
        int count=PageCount;
        page=(page+count+direction)%count;
        focus=-1;Invalidate();
    }
    void CyclePreset(int delta){
        if(family==3)return;
#if PAW_PACKS
        var sets=family==0?PresetLine:VisiblePresets;
#else
        var sets=VisiblePresets;
#endif
        int n=sets.Count;
        int i=(sets.IndexOf(Selection.Id)+delta+n*6)%n;
        ChooseId(sets[i]);focus=-1;
    }
    bool DressKey(Keys key){
        if(detailView){
            if(key==Keys.Escape||key==Keys.Back){ShowSpecies();return true;}
            if(key==(Keys.Control|Keys.Z)){Rewind(true);return true;}
            if(key==(Keys.Control|Keys.Y)){Rewind(false);return true;}
        }
        if(!CanFocusZone(focus)&&(key==Keys.Left||key==Keys.Right||key==Keys.Up||key==Keys.Down)){
            int d=key==Keys.Left?-1:key==Keys.Right?1:key==Keys.Down?4:-4;
            if(detailView)CyclePreset(Math.Abs(d)==1?d:Math.Sign(d)*(VisiblePresets.Count>5?5:1));
            else{
                int cur=family==0?Array.IndexOf(AnimalBook.Groups,Group):-family;
                var tiles=AvailableTiles();
                int next=tiles[(tiles.IndexOf(cur)+d+tiles.Count*6)%tiles.Count];
                if(next<0)SelectFamily(-next);else{SelectFamily(0);ChooseId(lastIds[next]);}
                ShowSpecies();
            }
            return true;
        }
        return false;
    }
    bool DressCommand(string tag,int idx){
        if(!tag.StartsWith("look",StringComparison.Ordinal))return false;
        if(NavigateGallery(tag,idx))return true;
        int id=LookId;
        var v=looks[id];
        int part=lookTab==2?wearPart:colorPart;
        switch(tag){
            case "lookSpecies":OpenSpecies(idx);return true;
            case "lookAll":ShowSpecies();return true;
            case "lookPrev":TurnCollection(-1);return true;
            case "lookNext":TurnCollection(1);return true;
            case "lookView":view=idx;ResetStage();break;
            case "lookPrintPrev":case "lookPrintNext":printPage=idx;focus=-1;break;
            case "lookTab":lookTab=idx;printPage=-1;focus=-1;if(family==0&&lookTab!=0&&view==0){view=1;ResetStage();}break;
            case "lookPrint":if(!Outfits.PrintAllowed(id,(PrintType)idx))return true;v.Print=(PrintType)idx;colorPart=idx==0?2:8;Revise(v);break;
            case "lookHat":v.Hat=(HatType)idx;wearPart=6;Revise(v);break;
            case "lookNeck":v.Collar=(CollarType)idx;wearPart=7;Revise(v);break;
            case "lookPart":if(idx<6||idx==8)colorPart=idx;else wearPart=idx;break;
            case "lookPaint":v[part]=C(swatches[idx]).ToArgb();Revise(v);break;
            case "lookDefault":v[part]=0;Revise(v);break;
            case "lookMore":
                using(var d=new ColorDialog{FullOpen=true,AnyColor=true,Color=Color.FromArgb(v.Colour(id,part)),CustomColors=customTones}){
                    if(d.ShowDialog(this)==DialogResult.OK){
                        customTones=d.CustomColors;v[part]=d.Color.ToArgb();Revise(v);
                    }
                }break;
            case "lookHex":
                int? next=EnterHex(v.Colour(id,part));
                if(next.HasValue){v[part]=next.Value;Revise(v);}break;
            case "lookLong":v.Long=idx==1;Revise(v);break;
            case "lookReset":Revise(PetLook.Original(id));break;
            case "lookUndo":Rewind(true);break;
            case "lookRedo":Rewind(false);break;
            case "lookRandom":
#if PAW_PACKS
                var group=family==0?PresetLine:VisiblePresets;
#else
                var group=VisiblePresets;
#endif
                if(group.Count>1)CyclePreset(random.Next(1,group.Count));
                break;
            default:return false;
        }
        Invalidate();return true;
    }
    int[] customTones=new int[16];
    static string Hex(int rgb){return "#"+(rgb&0xffffff).ToString("X6",CultureInfo.InvariantCulture);}
    static bool ColourCode(string input,out int rgb){
        rgb=0;
        string s=input.Trim();
        if(s.StartsWith("#",StringComparison.Ordinal))s=s.Substring(1);
        if(s.Length!=6||!int.TryParse(s,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out rgb))return false;
        rgb|=unchecked((int)0xff000000);
        return true;
    }
    int? EnterHex(int c){
        using(var d=new Form())
        using(var font=new Font("Microsoft YaHei UI",10)){
            d.Text=T("输入颜色值","Enter a colour");d.Font=font;d.AutoScaleMode=AutoScaleMode.Dpi;
            d.FormBorderStyle=FormBorderStyle.FixedDialog;d.MaximizeBox=d.MinimizeBox=d.ShowInTaskbar=false;
            d.StartPosition=FormStartPosition.CenterParent;d.ClientSize=new Size(285,122);
            var chip=new Panel{Bounds=new Rectangle(18,18,34,30),BackColor=Color.FromArgb(c)};
            var text=new TextBox{Bounds=new Rectangle(65,19,200,28),MaxLength=16,Text=Hex(c)};
            var ok=new Button{Bounds=new Rectangle(155,68,110,34),Text=T("使用","Use"),DialogResult=DialogResult.OK};
            var cancel=new Button{Bounds=new Rectangle(18,68,110,34),Text=T("取消","Cancel"),DialogResult=DialogResult.Cancel};
            text.TextChanged+=delegate{int rgb;ok.Enabled=ColourCode(text.Text,out rgb);if(ok.Enabled)chip.BackColor=Color.FromArgb(rgb);};
            d.Controls.AddRange(new Control[]{text,chip,ok,cancel});d.AcceptButton=ok;d.CancelButton=cancel;
            text.SelectAll();
            if(d.ShowDialog(this)==DialogResult.OK)return chip.BackColor.ToArgb();
        }
        return null;
    }
}
