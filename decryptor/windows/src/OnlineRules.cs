using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

internal static class OnlineRules
{
    internal static string Root { get { return Path.Combine(WebAssets.Storage(),"BDS"); } }
    internal static string[] Cached(){
        try{
            string folder=Root;
            if(Directory.Exists(folder))return Directory.GetFiles(folder,"*.zip")
                .Where(f=>Regex.IsMatch(Path.GetFileName(f),@"^1\.[0-9]{2}\.[0-9]{1,5}(-preview)?\.zip$")).OrderByDescending(f=>f).ToArray();
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return new string[0];
    }
    internal static string Find(string key){
        return Cached().FirstOrDefault(f=>Path.GetFileNameWithoutExtension(f)==key);
    }

    // Cache only importable metadata, never expand archive paths onto disk.
    internal static Schemas Install(string source,string dir,string key){
        string group=Schemas.Group(key.Replace("-preview",""));
        if(group==null || (key!=group && key!=group+"-preview"))throw new InvalidDataException(key);
        Directory.CreateDirectory(dir);
        string temp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".tmp");
        string target=Path.Combine(dir,key+".zip");
        try{
            using(var file=File.OpenRead(source))
            using(var raw=new ZipArchive(file,ZipArchiveMode.Read))
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write))
            using(var compact=new ZipArchive(output,ZipArchiveMode.Create)){
                bool components=false,document=false;
                int info=0,files=0;
                long total=0;
                byte[] buffer=new byte[32768];
                foreach(var e in raw.Entries){
                    int slash=e.FullName.IndexOf('/');
                    string path=e.FullName.Substring(slash+1);
                    if(path=="exist.json"){
                        if((e.FullName.StartsWith("bds-docs-preview/")&&!key.EndsWith("-preview")) || (e.FullName.StartsWith("bds-docs-stable")&&key.EndsWith("-preview")))throw new InvalidDataException(key+" ≠ "+e.FullName);
                        info++;
                    }
                    else if(!path.StartsWith("metadata/json_schemas/",StringComparison.Ordinal) || !path.EndsWith(".json",StringComparison.Ordinal))continue;
                    components |= path=="metadata/json_schemas/server/camera/1.21.100/CameraDefinitions.json";
                    document |= path.EndsWith("/CameraDocument.json",StringComparison.OrdinalIgnoreCase);
                    if(++files>10001 || e.Length>4194304)throw new IOException("Schema size limit");
                    using(var input=e.Open())
                    using(var dest=compact.CreateEntry(path).Open()){
                        int n;
                        while((n=input.Read(buffer,0,buffer.Length))>0){
                            if((total+=n)>33554432)throw new IOException("Schema size limit");
                            dest.Write(buffer,0,n);
                        }
                    }
                }
                // Local root only when the downloaded build provides its component layout.
                if(components&&!document)
                    using(var writer=new StreamWriter(compact.CreateEntry("metadata/json_schemas/client/camera/0.0.0/CameraDocument.json").Open()))
                        writer.Write("{\"title\":\"Camera Document\",\"$id\":\"/client/camera/0.0.0/CameraDocument.json\",\"x-format-version\":\"0.0.0\",\"type\":\"object\",\"required\":[\"description\",\"components\"],\"properties\":{\"description\":{\"type\":\"object\",\"x-ordinal-index\":0,\"required\":[\"identifier\"],\"properties\":{\"identifier\":{\"type\":\"string\",\"x-ordinal-index\":0}}},\"components\":{\"$ref\":\"/server/camera/1.21.100/CameraDefinitions.json\",\"x-ordinal-index\":1}}}");
                if(info!=1 || files<2)throw new InvalidDataException("exist.json / metadata/json_schemas");
            }
            var db=Schemas.Load(temp);
            if(Schemas.Group(db.version)!=group)throw new InvalidDataException(Strings.Get("online_missing",key,db.version));
            if(File.Exists(target))File.Replace(temp,target,null);
            else File.Move(temp,target);
            db.Source=target;
            return db;
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }

    // Only read the version marker. The user's browser handles ZIP downloads.
    internal static string Page(string version,bool preview){
        string group=Schemas.Group(version);
        if(group==null)throw new ArgumentException(Strings.Get("online_bad"));
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        string actual="HTTP 404";
        foreach(string branch in preview?new[]{"preview"}:new[]{"stable-"+group,"stable"}){
            var req=(HttpWebRequest)WebRequest.Create("https://raw.githubusercontent.com/bedrock-apis/bds-docs/"+branch+"/exist.json");
            req.AllowAutoRedirect=false;
            req.Timeout=req.ReadWriteTimeout=12000;
            req.UserAgent="brarchive-unpacker";
            try{
                using(var response=(HttpWebResponse)req.GetResponse())
                using(var reader=new StreamReader(response.GetResponseStream())){
                    if(response.StatusCode!=HttpStatusCode.OK)throw new IOException(branch);
                    char[] buf=new char[65536];
                    int n=reader.ReadBlock(buf,0,buf.Length);
                    var match=Regex.Match(new string(buf,0,n),@"""build-version""\s*:\s*""([0-9.]+)""");
                    if(!match.Success || n==buf.Length)throw new InvalidDataException("exist.json");
                    actual=match.Groups[1].Value;
                    if(Schemas.Group(actual)==group)return "https://github.com/bedrock-apis/bds-docs/tree/"+branch;
                    break;
                }
            }catch(WebException e){
                using(var r=e.Response as HttpWebResponse)if(r==null||r.StatusCode!=HttpStatusCode.NotFound)throw;
            }
        }
        throw new InvalidDataException(Strings.Get("online_missing",group+(preview?"-preview":""),actual));
    }
}
