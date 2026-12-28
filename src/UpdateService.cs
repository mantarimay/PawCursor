#if PAW_PACKS
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

// One authenticated inventory for every platform. No profile, installed IDs,
// desktop details or language are sent when looking for companion updates.
internal sealed class UpdatePack
{
    internal readonly string Key,Sha256,Chinese,English,Previous;
    internal readonly int Revision,Bytes;
    internal readonly Version Minimum;
    internal bool New {get{return Previous==null && CompanionPack.Address(Key)<0;}}
    static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);

    static void Require(bool valid)
    {
        if(!valid)throw new InvalidDataException("Invalid companion index.");
    }
    static int Number(string text,int max)
    {
        int n;
        Require(Int32.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out n)
            && n>0 && n<=max && n.ToString(CultureInfo.InvariantCulture)==text);
        return n;
    }
    static string Title(string field)
    {
        Require(field.Length>0 && field.Length<=128);
        try
        {
            byte[] data=Convert.FromBase64String(field);
            Require(Convert.ToBase64String(data)==field);
            string name=Utf8.GetString(data);
            Require(name.Trim()==name && name.Length>0 && name.Length<=48);
            foreach(char c in name)
            {
                var cat=Char.GetUnicodeCategory(c);
                Require(!Char.IsControl(c) && cat!=UnicodeCategory.Format &&
                    cat!=UnicodeCategory.LineSeparator && cat!=UnicodeCategory.ParagraphSeparator);
            }
            return name;
        }
        catch(FormatException){throw new InvalidDataException("Invalid companion name.");}
        catch(DecoderFallbackException){throw new InvalidDataException("Invalid companion name.");}
    }
    UpdatePack(string[] fields,string previous)
    {
        Key=fields[0];Previous=previous;
        Revision=Number(fields[1],Int32.MaxValue);
        Minimum=UpdateFeed.ReadVersion(fields[2]);
        Bytes=Number(fields[3],CompanionPack.MaxFile);
        Require(Bytes>400);
        Sha256=fields[4];
        Require(Sha256.Length==64);
        foreach(char c in Sha256)Require("0123456789abcdef".IndexOf(c)>=0);
        Chinese=Title(fields[5]);English=Title(fields[6]);
    }

    internal static UpdateOffer Select(byte[] data,string current,int source,
        PawCatalog.Snapshot snapshot,bool discover)
    {
        string[] rows=UpdateFeed.Authenticate(data);
        Require(rows.Length>=2 && rows.Length<=2+PawCatalog.MaxExternal+CompanionPack.StockLimit &&
                rows[0]=="PawCursor-Companions-1" && rows[1]==UpdateFeed.Channel);
        Version app=UpdateFeed.ReadVersion(current);
        var seen=new HashSet<string>(StringComparer.Ordinal);
        var updates=new List<UpdatePack>();
        var additions=new List<UpdatePack>();
        for(int i=2;i<rows.Length;i++)
        {
            string[] fields=rows[i].Split('|');
            Require(fields.Length==7 && CompanionLibrary.ValidFileName(fields[0]) && seen.Add(fields[0]));
            var old=snapshot.Find(fields[0]);
            var item=new UpdatePack(fields,old==null?null:old.Digest);
            if(item.Minimum>app)continue;
            if(item.New)
            {
                if(discover && additions.Count+snapshot.Extras.Length<PawCatalog.MaxExternal)
                    additions.Add(item);
            }
            else if(item.Revision>(old==null?CompanionPack.BaseRevision:old.Revision))updates.Add(item);
        }
        // Do not make a requested upgrade conditional on accepting new pets.
        // Uninstalled companions only appear during explicit discovery.
        return new UpdateOffer((updates.Count>0?updates:additions).ToArray(),source);
    }

    internal byte[] Download(int source,Action<int> progress,CancellationToken cancel)
    {
        var file=new UpdateOffer("companions",Revision.ToString(CultureInfo.InvariantCulture),
            Key+".paw",Sha256,Bytes,true,source);
        for(int attempt=0;attempt<2;attempt++)
        {
            cancel.ThrowIfCancellationRequested();
            try
            {
                using(var target=new MemoryStream(Bytes))
                using(var sha=SHA256.Create())
                {
                    UpdateFeed.Fetch(attempt==0?source:3-source,file.Key,file,target,progress,cancel);
                    cancel.ThrowIfCancellationRequested();
                    var data=target.GetBuffer();
                    Require(target.Length==Bytes && data.Length==Bytes);
                    Require(BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant()==Sha256);
                    return data;
                }
            }
            catch(Exception ex){if(!UpdateFeed.Retry(ex,cancel))throw;}
        }
        throw new IOException("The approved companion file could not be verified.");
    }
}

// Owned by one open update dialog (or the serialised native bridge). The same
// instance must receive the exact result the user saw, at most once.
internal sealed class UpdateService
{
    readonly CompanionLibrary library;
    UpdateOffer pending;
    internal UpdateService(CompanionLibrary current){library=current;}
    UpdateOffer CheckPacks(string current,int source,bool discover,CancellationToken cancel)
    {
        if(library==null)throw new InvalidOperationException("No companion catalog.");
        var local=library.Scan();
        for(int attempt=0;attempt<2;attempt++)
        {
            int mirror=attempt==0?source:3-source;
            cancel.ThrowIfCancellationRequested();
            try
            {
                using(var response=new MemoryStream())
                {
                    UpdateFeed.Fetch(mirror,"companions",null,response,null,cancel);
                    cancel.ThrowIfCancellationRequested();
                    return UpdatePack.Select(response.ToArray(),current,mirror,local,discover);
                }
            }
            catch(Exception ex){if(!UpdateFeed.Retry(ex,cancel))throw;}
        }
        throw new IOException("No verified companion index was available.");
    }

    // 1 scheduled, 5 manual companion discovery, 6 manual application check.
    internal UpdateOffer Check(int mode,string appKey,string current,int source,CancellationToken cancel)
    {
        Interlocked.Exchange(ref pending,null);
        if((source!=UpdateFeed.Gitee && source!=UpdateFeed.GitHub) || (mode!=1 && mode!=5 && mode!=6))
            throw new InvalidDataException("Invalid update query.");
        cancel.ThrowIfCancellationRequested();
        UpdateFeed.ReadVersion(current);
        UpdateOffer packs=null,app=null;
        if(mode!=6)
        {
            try{packs=CheckPacks(current,source,mode==5,cancel);}
            catch(IOException){if(mode==5)throw;}
            catch(InvalidDataException){if(mode==5)throw;}
            catch(UnauthorizedAccessException){if(mode==5)throw;}
        }
        if(mode!=5)
        {
            try{app=UpdateFeed.Check(appKey,current,source,cancel);}
            catch(IOException){if(mode==6 || packs==null || !packs.Available)throw;}
        }
        cancel.ThrowIfCancellationRequested();
        if(packs!=null)packs.AppAvailable=app!=null && app.Available;
        var result=packs!=null && (packs.Available||app==null)?packs:app;
        if(result==null)throw new IOException("No verified update information.");
        if(result.Available)Interlocked.Exchange(ref pending,result);
        return result;
    }
    internal string Apply(UpdateOffer item,string cacheRoot,Action<int> progress,CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        if(item==null || !item.Available || !Object.ReferenceEquals(Interlocked.CompareExchange(ref pending,null,item),item))
            throw new InvalidOperationException("This offer is no longer pending.");
        if(!item.IsCompanion)return UpdateFeed.Download(item,cacheRoot,progress,cancel);
        var payload=new byte[item.Count][];
        long done=0;
        int percent=-1;
        for(int i=0;i<item.Count;i++)
        {
            var record=item.Packs[i];
            payload[i]=record.Download(item.Source,delegate(int p){
                int next=(int)((100*done+(long)p*record.Bytes)/item.Bytes);
                if(next>percent && progress!=null){progress(next);percent=next;}
            },cancel);
            done+=record.Bytes;
        }
        cancel.ThrowIfCancellationRequested();
        library.InstallApproved(item.Packs,payload,cancel);
        if(progress!=null)progress(100);
        return "";
    }
}
#endif
