using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

// Offline packaging from an externally signed recipe. The publisher executable
// uses the same verification keys and byte-level parser as a normal installation.
internal static class SealPattern
{
    static string Name(string label){return Convert.ToBase64String(Encoding.UTF8.GetBytes(label));}
    internal static string Compose(byte[] body,byte[] signature,string minimum,out byte[] wire){
        if(UpdateFeed.ReadVersion(minimum)<=new Version(2,4,1))throw new InvalidDataException("Minimum build lacks coat support.");
        if(signature.Length!=384 || body.Length<8 || body.Length>16384 ||
            Encoding.ASCII.GetString(body,0,8)!="PAWFUR01")throw new InvalidDataException("Expected a recipe and raw signature.");
        wire=new byte[body.Length+384];
        Buffer.BlockCopy(body,0,wire,0,body.Length);
        Buffer.BlockCopy(signature,0,wire,body.Length,384);
        var item=CompanionPack.Parse(wire);
        string hash;
        using(var h=SHA256.Create())hash=BitConverter.ToString(h.ComputeHash(wire)).Replace("-","").ToLowerInvariant();
        return item.Key+"|"+item.Revision+"|"+minimum+"|"+wire.Length+"|"+hash+"|"+
            Name(item.DisplayZh)+"|"+Name(item.DisplayEn);
    }
    static int Main(string[] args){
        try{
            if(args.Length!=4)throw new ArgumentException("SealPattern.exe recipe.txt detached.sig minimum-version output-folder");
            byte[] wire;
            string line=Compose(File.ReadAllBytes(args[0]),File.ReadAllBytes(args[1]),args[2],out wire);
            Directory.CreateDirectory(args[3]);
            string destination=Path.Combine(args[3],line.Split('|')[4]+".paw");
            using(var file=new FileStream(destination,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                file.Write(wire,0,wire.Length);
            Console.WriteLine(line);
            return 0;
        }catch(Exception error){Console.Error.WriteLine(error.Message);return 1;}
    }
}
