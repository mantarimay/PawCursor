#if PAW_PACKS
using System;
using System.Globalization;
using System.IO;
using System.Text;
using Pocket;

// Stock addresses are fixed by the existing appearance ABI. They never enter
// the external name -> drawing index table and never consume a gallery slot.
internal sealed partial class CompanionPack
{
    internal const string StockPrefix="stock.slot-";
    internal const int BaseRevision=1;
    internal const int StockLimit=PawCatalog.BuiltInCount+Shelf.AllFive-2;
    internal int Target=-1;
    internal PetLook? Look;
    internal CoatPattern[] Patterns;
    internal PrintType[] Choices;
    internal string DisplayZh {get{return Model==null?Chinese:Model.Label;}}
    internal string DisplayEn {get{return Model==null?English:Model.English;}}
    internal static bool StockIndex(int index)
    {
        int art=index-Outfits.Figure;
        return (index>=0 && index<PawCatalog.BuiltInCount) ||
            (art>=0 && art<Shelf.AllFive && !Shelf.IsExpression(art));
    }
    internal static int Address(string key)
    {
        if(!key.StartsWith(StockPrefix,StringComparison.Ordinal))return -1;
        string value=key.Substring(StockPrefix.Length);
        int index;
        Require(Int32.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out index)
            && value==index.ToString(CultureInfo.InvariantCulture) && StockIndex(index),"Invalid built-in look.");
        return index;
    }

    // A signed PAWLOOK1 is a bounded, canonical preset in the exact format
    // used by the editor. It cannot replace code, sound or model identity.
    static string Title(BinaryReader reader)
    {
        return Title(CompanionSeed.Text(reader));
    }
    static string Title(string label)
    {
        Require(label.Length>0 && label.Length<=48 && label.Trim()==label,"Empty appearance title.");
        foreach(char c in label){
            var cat=Char.GetUnicodeCategory(c);
            Require(!Char.IsControl(c)&&cat!=UnicodeCategory.Format&&cat!=UnicodeCategory.LineSeparator &&
                cat!=UnicodeCategory.ParagraphSeparator,"Unsafe appearance title.");
        }
        return label;
    }
    void ReadLook(byte[] data,int length)
    {
        Require(length<1024,"Invalid appearance bounds.");
        using(var ms=new MemoryStream(data,8,length-8,false))
        using(var reader=new BinaryReader(ms))
        {
            Revision=reader.ReadInt32();
            Target=reader.ReadUInt16();
            Require(Revision>BaseRevision && StockIndex(Target),"Invalid stock slot or revision.");
            Key=StockPrefix+Target.ToString(CultureInfo.InvariantCulture);
            Family="";
            Chinese=Title(reader);
            English=Title(reader);
            string preset=CompanionSeed.Text(reader);
            PetLook look;
            Require(PetLook.Read(Target,preset,out look) && (int)look.Print<CoatPattern.First && look.Pack()==preset &&
                ms.Position==ms.Length,"Invalid stock appearance.");
            if(Target>=Outfits.Figure)
                for(int k=1;k<6;k++)Require(look[k]==0,"Unsupported figure part.");
            Look=look;
        }
    }
    void BindModel()
    {
        Target=Address(Key);
        if(Target<0)return;
        Require(Target==Template && Revision>BaseRevision && Family.Length==0 && Call==null &&
                Scale==1,"A stock model must retain its original skeleton, group and scale.");
    }
}
#endif
