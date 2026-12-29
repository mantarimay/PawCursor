#if PAW_PACKS
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// PAWFUR01 is a complete revision of one cat's stock slot. It adds choices,
// not companions. Numeric slots survive reordering. No runtime scripting.
internal sealed partial class CompanionPack
{
    sealed class Recipe
    {
        readonly string[] lines;
        int next;
        internal Recipe(byte[] data,int length){
            Require(length<=16384,"Oversized coat bundle.");
            string text=new UTF8Encoding(false,true).GetString(data,0,length);
            lines=text.Replace("\r\n","\n").TrimEnd('\n').Split('\n');
            Require(lines.Length<=256 && lines[0]=="PAWFUR01","Invalid coat header.");
            next=1;
        }
        internal bool Done {get{return next==lines.Length;}}
        internal bool Has(string name){return !Done && lines[next].StartsWith(name+" ",StringComparison.Ordinal);}
        internal string[] Row(string name,int count){
            Require(Has(name),"Expected coat field "+name);
            string[] values=lines[next++].Substring(name.Length+1).Split(' ');
            Require(values.Length==count,"Invalid coat field "+name);
            return values;
        }
        internal string Text(string name){
            Require(Has(name),"Missing coat label "+name);
            return lines[next++].Substring(name.Length+1);
        }
        internal static int Whole(string value,int min,int max){
            int n;
            Require(Int32.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out n) &&
                n>=min && n<=max && n.ToString(CultureInfo.InvariantCulture)==value,"Invalid coat number.");
            return n;
        }
        static double Number(string value,double min,double max){
            double n=0;
            Require(value.Length<=12 && Double.TryParse(value,NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture,out n) && n>=min && n<=max,"Invalid coat coordinate.");
            return n;
        }
        static int Colour(string value){
            int n;
            Require(Int32.TryParse(value,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out n) &&
                value.Length==6,"Invalid coat colour.");
            return n;
        }
        static string ShortName(string text){
            Require(text.Length<=16,"Coat name too long.");
            return Title(text);
        }
        CoatPattern.Band[] Bands(bool body){
            var result=new List<CoatPattern.Band>();
            string tag=body?"back":"leg";
            while(Has(tag)){
                Require(result.Count<6,"Too many coat bands.");
                var f=Row(tag,3);
                result.Add(new CoatPattern.Band(Number(f[0],body?-1:0,body?2:32),
                    Number(f[1],body?.01:.2,body?1:12),Number(f[2],0,1)));
            }
            return result.ToArray();
        }
        internal CoatPattern Pattern(int id){
            int slot=Whole(Row("slot",1)[0],0,CoatPattern.Slots);
            Require(slot!=0 || id==Cat.Siamese,"Unknown built-in coat.");
            var d=new CoatPattern();
            d.Code=slot==0?PrintType.LynxPoint:(PrintType)(CoatPattern.First+id*CoatPattern.Slots+slot-1);
            if(slot!=0){
                d.Zh=ShortName(Text("zh"));d.Hant=ShortName(Text("hant"));d.En=ShortName(Text("en"));
            }
            var paint=Row("paint",6);
            d.Fur=Colour(paint[0]);d.Ink=Colour(paint[1]);d.Seam=Colour(paint[2]);
            d.Border=Colour(paint[3]);d.Shadow=Colour(paint[4]);d.Light=Colour(paint[5]);
            var face=Row("face",3);
            d.Mask=Colour(face[0]);d.Bridge=Colour(face[1]);d.Pad=Colour(face[2]);
            var body=Row("body",4);
            d.Back=Colour(body[0]);d.Saddle=Number(body[1],0,1);
            d.Leg=Colour(body[2]);d.Feet=Number(body[3],0,1);
            var tail=Row("tail",6);
            d.Root=Colour(tail[0]);d.Tip=Colour(tail[1]);d.RingStart=Whole(tail[2],0,26);
            d.Period=Whole(tail[3],1,27);d.RingWidth=Whole(tail[4],0,d.Period);d.TipLength=Whole(tail[5],0,27);
            var strokes=new List<CoatPattern.Stroke>();
            while(Has("mark")){
                Require(strokes.Count<10,"Too many face markings.");
                var f=Row("mark",6);
                CoatPattern.Shape shape;
                switch(f[0]){
                    case "fork":shape=CoatPattern.Shape.Fork;break;
                    case "brow":shape=CoatPattern.Shape.Brow;break;
                    case "cheek":shape=CoatPattern.Shape.Cheek;break;
                    case "spot":shape=CoatPattern.Shape.Spot;break;
                    default:throw new InvalidDataException("Unknown face marking.");
                }
                bool spot=shape==CoatPattern.Shape.Spot;
                bool span=spot||shape==CoatPattern.Shape.Fork;
                strokes.Add(new CoatPattern.Stroke(shape,Number(f[1],-24,24),Number(f[2],spot?-20:-4,spot?20:4),
                    Number(f[3],.2,16),Number(f[4],span?1:0,span?20:0),Number(f[5],0,1)));
            }
            d.Face=strokes.ToArray();d.Legs=Bands(false);d.Body=Bands(true);
            return d;
        }
    }
    // Called only after CompanionPack.Parse authenticates the entire payload.
    void ReadPatterns(byte[] data,int length){
        var input=new Recipe(data,length);
        var row=input.Row("coat",2);
        Target=Recipe.Whole(row[0],0,CoatPattern.Targets-1);
        Revision=Recipe.Whole(row[1],BaseRevision+1,Int32.MaxValue);
        Key=StockPrefix+Target.ToString(CultureInfo.InvariantCulture);
        Chinese=Title(input.Text("title"));English=Title(input.Text("english"));Family="";
        Require(Encoding.UTF8.GetByteCount(Chinese)<=96 && Encoding.UTF8.GetByteCount(English)<=96,
            "Coat title does not fit the update index.");
        if(input.Has("default")){
            string text=input.Text("default");
            PetLook value;
            Require(PetLook.Read(Target,text,out value) && (int)value.Print<CoatPattern.First &&
                value.Pack()==text,"Invalid base preset.");
            Look=value;
        }
        var recipes=new List<CoatPattern>();
        var choices=new List<PrintType>(AnimalBook.StockPrints(Target));
        var codes=new HashSet<PrintType>();
        while(!input.Done){
            var item=input.Pattern(Target);
            Require(codes.Add(item.Code),"Duplicate coat slot.");
            recipes.Add(item);
            if(item.Code!=PrintType.LynxPoint)choices.Add(item.Code);
        }
        Require(recipes.Count>0,"Empty coat bundle.");
        Patterns=recipes.ToArray();Choices=choices.ToArray();
    }
}
#endif
