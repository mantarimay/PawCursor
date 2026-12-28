#if PAW_PACKS
using System;
using System.IO;

internal sealed partial class Roster
{
    // Slot zero and "previous" may both point at external packs. Persist
    // keys independently from temporary slot numbers, including missing ones.
    string selectedPack,previousPack;
    internal string SelectedPack {get{return selectedPack;}}
    static string StoredRole(Partner p,string key)
    {
        if(p.Kind!=Partner.Cat || key==null)return p.Serialize();
        p.Id=0;
        return p.Serialize()+"@"+key;
    }
    static bool UnpackKey(ref string line,out string key)
    {
        int at=line.IndexOf('@');
        key=null;
        if(at<0)return true;
        key=line.Substring(at+1);
        line=line.Substring(0,at);
        if(key.Length<3 || key.Length>49)return false;
        foreach(char c in key)if(!((c>='a'&&c<='z')||(c>='0'&&c<='9')||c=='.'||c=='-'))return false;
        return true;
    }
    internal void RefreshPacks(){ResolvePacks(HasPrevious||previousPack!=null);}
    void ResolvePacks(bool hasBack)
    {
        if(selectedPack!=null)Slots[0].Id=Math.Max(0,PawCatalog.IdFor(selectedPack));
        if(previousPack!=null)
        {
            int id=PawCatalog.IdFor(previousPack);
            Previous.Id=Math.Max(0,id);
            if(id<0)hasBack=false;
        }
        HasPrevious=hasBack&&!Current.Equals(Previous);
    }
}
#endif
