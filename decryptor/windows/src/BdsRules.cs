using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading.Tasks;

internal sealed class BdsRules
{
    internal readonly string Key,Build,Url;
    internal BdsRules(string line)
    {
        var row=line.Split('\t');
        Key=row[0]; Build=row[1];
        if(row[2]!="-")Url="https://codeload.github.com/bedrock-apis/bds-docs/zip/"+row[2];
    }
    internal BdsRules(string branch,string group){
        Key=branch;
        Build=group;
        Url="https://codeload.github.com/bedrock-apis/bds-docs/zip/refs/heads/"+branch;
    }
    public override string ToString(){return Key+"    ·    "+Build;}
    internal static BdsRules[] Read()
    {
        var list=new List<BdsRules>();
        using(var reader=new StreamReader(typeof(BdsRules).Assembly.GetManifestResourceStream("bds.tsv")))
            for(string s;(s=reader.ReadLine())!=null;)list.Add(new BdsRules(s));
        return list.ToArray();
    }
    internal string FileName(bool raw){return (raw?"bds-docs-"+Key:"brarchive-rules-"+Build)+".zip";}

    private static void Add(ZipArchive zip,string name,string text)
    {
        using(var writer=new StreamWriter(zip.CreateEntry(name).Open(),new UTF8Encoding(false)))writer.Write(text);
    }
    internal void Export(Stream target)
    {
        using(var source=typeof(BdsRules).Assembly.GetManifestResourceStream("rules."+Key))
        using(var reader=new StreamReader(new GZipStream(source,CompressionMode.Decompress)))
        using(var zip=new ZipArchive(target,ZipArchiveMode.Create,true)){
            if(reader.ReadLine()!=Build)throw new InvalidDataException(Key);
            Add(zip,"exist.json","{\"build-version\":\""+Build+"\"}");
            for(string line;(line=reader.ReadLine())!=null;){
                int tab=line.IndexOf('\t');
                if(tab<2 || line[0]!='/')throw new InvalidDataException(Key);
                Add(zip,"metadata/json_schemas"+line.Substring(0,tab),line.Substring(tab+1));
            }
        }
    }
    internal async Task Save(string path,bool raw)
    {
        if(raw && Url==null)throw new InvalidOperationException(Key);
        string temp=Path.Combine(Path.GetDirectoryName(path),Guid.NewGuid().ToString("N")+".zip");
        bool created=false;
        try{
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write)){
                created=true;
                if(raw){
                    // csc targets legacy .NET defaults. Use TLS 1.2 with normal certificate checks.
                    System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
                    var uri=new Uri(Url);
                    if(uri.Scheme!="https" || uri.Host!="codeload.github.com" || !uri.IsDefaultPort ||
                        !uri.AbsolutePath.StartsWith("/bedrock-apis/bds-docs/zip/",StringComparison.Ordinal))throw new IOException("BDS URL");
                    var req=(System.Net.HttpWebRequest)System.Net.WebRequest.Create(uri);
                    req.AllowAutoRedirect=false;
                    req.UserAgent="brarchive-unpacker";
                    using(var timeout=new System.Threading.CancellationTokenSource(TimeSpan.FromMinutes(2)))
                    using(timeout.Token.Register(req.Abort))
                    using(var response=(System.Net.HttpWebResponse)await req.GetResponseAsync()){
                        if(response.StatusCode!=System.Net.HttpStatusCode.OK)throw new IOException(response.StatusCode.ToString());
                        using(var input=response.GetResponseStream()){
                            byte[] buffer=new byte[65536];
                            int n;
                            while((n=await input.ReadAsync(buffer,0,buffer.Length))>0){
                                if(output.Length+n>64*1024*1024)throw new InvalidDataException("ZIP > 64 MiB");
                                await output.WriteAsync(buffer,0,n);
                            }
                        }
                    }
                }else await Task.Run(()=>Export(output));
            }
            var version=await Task.Run(()=>Schemas.Load(temp).version);
            if(Schemas.Group(version)!=Schemas.Group(Build))throw new InvalidDataException(Build+" ≠ "+version);
            if(File.Exists(path))File.Replace(temp,path,null);
            else File.Move(temp,path);
            created=false;
        }finally{if(created)File.Delete(temp);}
    }
}
