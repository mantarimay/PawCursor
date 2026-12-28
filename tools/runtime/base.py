"""Export trusted v2.3 recipes and type declarations without embedding creature data."""
import argparse
import hashlib
import json
from pathlib import Path
from struct import pack
import sys

sys.dont_write_bytecode=True
project=Path(__file__).resolve().parents[2]
animals=project/"tools/animals"
sys.path.insert(0,str(animals))
import catalog

def text(s):
    v=s.encode("utf-8")
    if len(v)>255:raise ValueError("name too long")
    return bytes([len(v)])+v

def row(path,data,skin):
    name=path.stem
    group,zh,en,*designs=data["species"]
    rodent=data.get("rodent")
    layout=skin.get("layout","plain")
    voice=catalog.sound_family(group,rodent[0] if rodent else None,name if group in ("birds","mustelid") else layout)
    result=bytearray()
    for s in (name,skin["label"],skin["english"],group,zh,en,voice,
        layout,skin.get("print","natural"),skin.get("hat","leaf" if data["wear"]=="leaf" else "none"),
        skin.get("collar",data["wear"] if data["wear"] in ("scarf","bell") else "none"),
        skin.get("map","standard")):
        result+=text(s)
    result+=bytes([len(designs)])
    for d in designs:result+=text(d)
    result+=bytes([int(skin.get("hair")=="long"),int(bool(rodent))])
    if rodent:
        for s in rodent[:4]:result+=text(s)
        result+=pack("<5d",*rodent[4:])
    for key in catalog.CHOICES:result+=text(data[key])
    for key in catalog.RANGES:result+=pack("<d",data[key])
    for key in catalog.COLORS:result+=pack("<I",0xff000000|int(skin[key][1:],16))
    result+=bytes([len(data["marks"])])
    for mark in data["marks"]:result+=pack("<5dB",*mark[:5],catalog.PAINT[mark[5]])
    return result

def export(out):
    folder=animals/"recipes"
    records,_=catalog.read(folder)
    out.mkdir(exist_ok=True,parents=True)
    (out/"Content").mkdir(exist_ok=True)
    obj=out/"obj"
    obj.mkdir(exist_ok=True)
    entries={}
    for path in sorted(folder.glob("*.json")):
        data=json.loads(path.read_text("utf-8-sig"))
        for skin in data["skins"]:entries[skin["id"]]=row(path,data,skin)
    if sorted(entries)!=sorted(records) or len(entries)!=73:
        raise ValueError("Legacy ids are frozen. Add a companion pack for new designs.")
    block=b'PAWBASE1'+pack("<I",len(entries))+b"".join(entries[i] for i in sorted(entries))
    (out/"Content/animals.pawbase").write_bytes(block)
    # Keep exactly the same ABI as the classic C# seed catalogue.
    source=(animals/"generated/AnimalBook.g.cs").read_text("utf-8-sig")
    declarations,tag,_=source.partition("public const int Count=")
    if not tag:raise ValueError("Unexpected declarations in generated AnimalBook")
    declarations=declarations.replace("internal sealed class Creature {",
        "internal sealed class Creature {\ninternal Creature Copy(){return (Creature)MemberwiseClone();}")
    declarations+="""
    internal const int Builtins=%d;
    internal const int BaseBytes=%d;
    internal const string BaseHash="%s";
    internal static readonly Creature[] OriginalItems=CompanionSeed.Read();
    internal static Creature[] Items=OriginalItems;
    internal static int Count {get{return Items.Length;}}
}
""" % (len(entries),len(block),hashlib.sha256(block).hexdigest().upper())
    (obj/"AnimalBook.g.cs").write_text(declarations,encoding="utf-8")
    print("Base models:",len(entries),len(block),"bytes")
if __name__=="__main__":
    p=argparse.ArgumentParser()
    p.add_argument("--out",type=Path,required=True)
    export(p.parse_args().out.resolve())
