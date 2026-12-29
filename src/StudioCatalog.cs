#if PAW_PACKS
using System;
using System.Collections.Generic;
using System.Drawing;

sealed partial class StudioWindow
{
    bool choosingColour;
    PetLook[] dressBaseline;

    internal bool CatalogBusy
    {
        get {return painting || Trying || choosingColour || Visible && (pinAt>0 || ChangedLooks());}
    }

    void ClearCatalogZones()
    {
        zones.Clear();
        focus=hoverIndex=pressedId=-1;
        hoverTag=pressedTag="";
    }

    internal bool PreviewPack(int id)
    {
        if(IsDisposed || !Visible || looks==null || CatalogBusy ||
            (PawCatalog.KeyFor(id)==null && !PawCatalog.Current.Stock.ContainsKey(id)))return false;
        ClearCatalogZones();
        family=Partner.Cat;
        if(id>=Outfits.Figure){
            id-=Outfits.Figure;
            family=id<25?Partner.Bubu:Partner.Balls;
        }
        activeTab=view=lookTab=colorPart=0;
        detailView=true;
        wearPart=6;
        ChooseId(id);
        CompanionPack patch;
        if(family==Partner.Cat && PawCatalog.Current.Stock.TryGetValue(id,out patch) && patch.Patterns!=null){
            lookTab=view=1;
            printOwner=id;
            printPage=Array.IndexOf(patch.Choices,patch.Patterns[0].Code)/PrintsPerPage;
            ResetStage();
        }
        return true;
    }

    static int MappedLook(int id,int[] map)
    {
        if(id>=Outfits.Figure)return id;
        return id>=0 && id<map.Length?map[id]:-1;
    }

    static bool CompatibleLook(int id,PetLook look)
    {
        if(id<PawCatalog.BuiltInCount || id>=Outfits.Figure)
            return (int)look.Print<CoatPattern.First || Outfits.PrintAllowed(id,look.Print);
        return Outfits.PrintAllowed(id,look.Print) && (!look.Long || AnimalBook.Get(id).Ham!=null);
    }

    static void RemapHistory(Dictionary<int,Stack<PetLook>> history,int[] map)
    {
        var old=new List<KeyValuePair<int,Stack<PetLook>>>(history);
        history.Clear();
        foreach(var entry in old)
        {
            int id=MappedLook(entry.Key,map);
            if(id<0 || entry.Value.Count==0)continue;
            if((id>=CoatPattern.Targets && id<PawCatalog.BuiltInCount) || id>=Outfits.Figure)
            {
                history[id]=entry.Value;
                continue;
            }
            // A new version of this pack can use a different base animal.
            // Preserve stack order while dropping only incompatible states.
            var snapshots=entry.Value.ToArray();
            for(int k=snapshots.Length-1;k>=0;k--)
                if(CompatibleLook(id,snapshots[k]))History(history,id).Push(snapshots[k]);
        }
    }

    // Called on the UI thread after the new roster, outfits and names are ready.
    // The Studio may be hidden or it may never have opened a draft.
    internal void CatalogChanged(int[] map)
    {
        if(IsDisposed)return;
        ClearCatalogArt();
        printPage=-1;
        ClearCatalogZones();
        if(looks==null)return;

        // Compare with the previous draft baseline before rebinding any edits.
        var old=looks;
        looks=(PetLook[])Outfits.Saved.Clone();
        for(int i=0;i<old.Length;i++)
        {
            int next=MappedLook(i,map);
            if(next>=0 && !old[i].Equals(dressBaseline[i]) && CompatibleLook(next,old[i]))looks[next]=old[i];
        }
        dressBaseline=Outfits.Saved;
        RemapHistory(undoLooks,map);
        RemapHistory(redoLooks,map);

        var groups=AnimalBook.Groups;
        var previous=lastIds;
        lastIds=new int[groups.Length];
        for(int i=0;i<groups.Length;i++)lastIds[i]=groups[i].Presets[0];
        foreach(int oldId in previous)
        {
            int id=MappedLook(oldId,map);
            if(id>=0)lastIds[Array.IndexOf(groups,AnimalBook.For(id))]=id;
        }
        var lines=new List<int>(lineMemory.Values);
        lineMemory.Clear();
        foreach(int oldId in lines)
        {
            int id=MappedLook(oldId,map);
            if(id>=0 && AnimalBook.For(id).Tabs)lineMemory[AnimalBook.LineKey(id)]=id;
        }

        int selected=drafts[Partner.Cat].Id;
        int mapped=MappedLook(selected,map);
        drafts[Partner.Cat].Id=mapped>=0?mapped:Book.Slots[Partner.Cat].Id;
        if(family==Partner.Cat)
        {
            if(mapped<0)
            {
                detailView=false;
                view=lookTab=colorPart=0;
                wearPart=6;
            }
            RememberPreset(Selection.Id);
            if(selected>=PawCatalog.BuiltInCount)
            {
                // ResetStage also switches preview audio. A hidden panel
                // must leave the desktop partner's audio alone.
                if(Visible)ResetStage();else stageReset=true;
            }
        }
        else page=TilePage(-family);
        Invalidate();
    }

    // A hamster line uses one row plus the fur selector and the breed hint.
    // Other lines use the standard three-row gallery.
    bool HamsterCards
    {
        get {var a=AnimalBook.Get(Selection.Id);return a!=null && a.Ham!=null;}
    }
    int PresetLimit {get{return HamsterCards?5:15;}}
    List<int> PresetLine
    {
        get
        {
            var group=Group;
            if(group.Tabs)
                foreach(var line in AnimalBook.Lines(group))
                    if(line.Contains(Selection.Id))return line;
            return group.Presets;
        }
    }
    List<int> PresetPage()
    {
        var line=PresetLine;
        int limit=PresetLimit;
        if(line.Count<=limit)return line;
        int first=line.IndexOf(Selection.Id)/limit*limit;
        return line.GetRange(first,Math.Min(limit,line.Count-first));
    }
    void SelectPresetPage(int index)
    {
        var line=PresetLine;
        int first=index*PresetLimit;
        if(first<0 || first>=line.Count)return;
        ChooseId(line[first]);
        focus=-1;
    }
    void PresetTabs(Graphics g,string[] tabs)
    {
        float width=Rw;
        if(family==Partner.Cat && Group.Tabs && lookTab==0)
        {
            var line=PresetLine;
            int limit=PresetLimit;
            if(line.Count>limit)
            {
                int count=(line.Count+limit-1)/limit,selected=line.IndexOf(Selection.Id)/limit;
                width-=131;
                Btn(g,R(Rx+Rw-121,225,31,30),"‹","lookPagePrev",(selected+count-1)%count);
                Write(g,(selected+1)+" / "+count,R(Rx+Rw-88,225,54,30),12,muted);
                Btn(g,R(Rx+Rw-31,225,31,30),"›","lookPageNext",(selected+1)%count);
            }
        }
        Bar(g,R(Rx,222,width,36),tabs,lookTab,"lookTab",13);
    }
}
#endif
