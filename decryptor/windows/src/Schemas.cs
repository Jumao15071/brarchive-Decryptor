using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

internal sealed class Schemas
{
    private class Obj : Dictionary<string,object> {
        public object get(string k) { object v; return TryGetValue(k,out v)?v:null; }
        public string str(string k) {
            if(k=="type" && get(k) is object[])
                foreach(var t in arr(k)) if(t is string && (string)t!="null") return (string)t;
            return get(k) as string ?? "";
        }
        public int num(string key,int fallback) {
            if(!ContainsKey(key)) return fallback;
            if(!(get(key) is int)) throw new IOException("Invalid "+key);
            return (int)get(key);
        }
        public object[] arr(string key) { return get(key) as object[] ?? new object[0]; }
        public bool has(string key,string value) { return arr(key).Contains(value); }
        public void put(string k, object v) { this[k]=v; }
        public void putAll(Obj src) { foreach(var pair in src) this[pair.Key]=pair.Value; }
    }

    private sealed class Parser {
        private string s;
        private int p, nodes;
        internal Parser(string s) { this.s=s; }
        private IOException Invalid() { return new IOException("Invalid JSON at "+p); }
        private char Peek() {
            while(p<s.Length && " \r\n\t".IndexOf(s[p])>=0) p++;
            if(p>=s.Length) throw Invalid();
            return s[p];
        }
        private string Text() {
            if(Peek()!='"') throw Invalid();
            p++;
            var b=new StringBuilder();
            while(p<s.Length) {
                char c=s[p++];
                if(c=='"') return b.ToString();
                if(c<32) throw Invalid();
                if(c=='\\') {
                    if(p==s.Length) throw Invalid();
                    char e=s[p++];
                    if(e=='u') {
                        int n=0;
                        for(int i=0;i<4;i++) {
                            int d=p<s.Length?"0123456789abcdef".IndexOf(char.ToLowerInvariant(s[p++])):-1;
                            if(d<0) throw Invalid();
                            n=n*16+d;
                        }
                        c=(char)n;
                    } else {
                        int i="\"\\/bfnrt".IndexOf(e);
                        if(i<0) throw Invalid();
                        c="\"\\/\b\f\n\r\t"[i];
                    }
                }
                b.Append(c);
            }
            throw Invalid();
        }
        private object Value(int depth) {
            if(depth>96 || ++nodes>150000) throw Invalid();
            char c=Peek();
            if(c=='"') return Text();
            if(c=='{' || c=='[') {
                p++;
                bool map=c=='{';
                char end=map?'}':']';
                Obj dict=new Obj();
                var list=new List<object>();
                if(Peek()!=end) for(;;) {
                    if(map) {
                        string k=Text();
                        if(dict.ContainsKey(k) || Peek()!=':') throw Invalid();
                        p++;
                        dict.Add(k,Value(depth+1));
                    } else list.Add(Value(depth+1));
                    if(Peek()==end) break;
                    if(Peek()!=',') throw Invalid();
                    p++;
                }
                p++;
                return map?(object)dict:list.ToArray();
            }
            int start=p;
            while(p<s.Length && ",]} \t\r\n".IndexOf(s[p])<0) p++;
            string v=s.Substring(start,p-start);
            if(v=="null") return null;
            if(v=="true" || v=="false") return v=="true";
            if(!Regex.IsMatch(v,@"^-?(0|[1-9][0-9]*)(\.[0-9]+)?([Ee][+-]?[0-9]+)?$")) throw Invalid();
            int number;
            if(int.TryParse(v,NumberStyles.Integer,CultureInfo.InvariantCulture,out number)) return number;
            return 0.0; // Only presence matters for non-integer defaults.
        }
        internal object Parse() {
            if(s.StartsWith("\ufeff",StringComparison.Ordinal)) p++;
            object result=Value(0);
            if(s.Substring(p).Trim().Length!=0) throw Invalid();
            return result;
        }
    }

    private int total;
    private void Import(string path, Func<Stream> open,bool standard) {
        string name="/"+path;
        bool info=name.EndsWith("/exist.json") || name.EndsWith("/export-report.json");
        if(!lower(name).EndsWith(".json") || (standard && !info && !name.Contains("/metadata/json_schemas/"))) return;
        try {
            using(var input=open())
            using(var output=new MemoryStream()) {
                var buffer=new byte[16384];
                int n;
                while((n=input.Read(buffer,0,buffer.Length))>0) {
                    total+=n;
                    if(total>32*1024*1024 || output.Length+n>4*1024*1024) throw new IOException("Schema size limit");
                    output.Write(buffer,0,n);
                }
                var node=new Parser(Archive.Utf8.GetString(output.ToArray())).Parse() as Obj;
                if(node!=null) register(name,node,info);
            }
        } catch(IOException ex) { throw new IOException(path+": "+ex.Message,ex); }
    }

    internal static Schemas Load(string source) {
        if (source.StartsWith("builtin:", StringComparison.Ordinal)) return Builtin(source.Substring(8));
        var db=new Schemas();
        if(Directory.Exists(source)) {
            var files=new List<string>();
            var stack=new Stack<string>();
            stack.Push(source);
            while(stack.Count>0) {
                foreach(string file in Directory.EnumerateFileSystemEntries(stack.Pop())) {
                    var attrs=File.GetAttributes(file);
                    if((attrs & FileAttributes.ReparsePoint)!=0) continue;
                    if((attrs & FileAttributes.Directory)!=0) stack.Push(file);
                    else if(lower(file).EndsWith(".json")) files.Add(file);
                }
            }
            bool standard=files.Any(f=>f.Substring(source.Length).Replace('\\','/').Contains("/metadata/json_schemas/"));
            foreach(string file in files) db.Import(file.Substring(source.Length).TrimStart('\\','/').Replace('\\','/'),()=>File.OpenRead(file),standard);
        } else {
            using(var stream=File.OpenRead(source))
            using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)) {
                bool standard=zip.Entries.Any(e=>("/"+e.FullName).Contains("/metadata/json_schemas/"));
                foreach(var e in zip.Entries) db.Import(e.FullName,e.Open,standard);
            }
        }
        if(db.count==0) throw new IOException("No JSON Schema with $id");
        db.Source=source;
        return db;
    }

    private static string lower(string s) { return s.ToLowerInvariant(); }
    private static Obj obj(object o) {
        if(!(o is Obj)) throw new IOException("Expected schema object");
        return (Obj)o;
    }

    private class Doc {
        internal string id,file,version,domain;
        internal Obj node;
        internal Doc(string id,string file,string version,string domain,Obj node) {
            this.id=id; this.file=file; this.version=version; this.domain=domain; this.node=node;
        }
    }

    private readonly Dictionary<string,Doc> ids=new Dictionary<string,Doc>();
    private readonly Dictionary<string,Doc> paths=new Dictionary<string,Doc>();
    private readonly Dictionary<string,List<Doc>> roots=new Dictionary<string,List<Doc>>();
    internal int count;
    internal string version="?";
    internal string Summary { get { return "Schema "+version+" · "+count+" · "+Path.GetFileName(Source); } }
    internal string Source;
    private static string path(string basePath,string id) {
        string full=id.StartsWith("/")?id:basePath.Substring(0,basePath.LastIndexOf('/')+1)+id;
        var parts=new List<string>();
        foreach(string part in Uri.UnescapeDataString(full).Replace((char)92,'/').Split('/')) {
            if(part=="" || part==".") continue;
            if(part=="..") {
                if(parts.Count>0) parts.RemoveAt(parts.Count-1);
            } else parts.Add(part);
        }
        return lower("/"+string.Join("/",parts));
    }
    private static long rank(string s) {
        if(!Regex.IsMatch(s,@"^[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}$")) return -1;
        long n=0;
        foreach(string part in s.Split('.')) n=n*100000+int.Parse(part,CultureInfo.InvariantCulture);
        return n;
    }
    private void index(string key,Doc doc) {
        if(key.Length==0) return;
        if(!roots.ContainsKey(key)) roots.Add(key,new List<Doc>());
        roots[key].Add(doc);
    }

    internal static readonly string[] Versions = { "1.27.0-preview", "1.26.70", "1.26.60", "1.26.50", "1.26.40", "1.26.30", "1.26.20", "1.26.10", "1.26.0", "1.21.130" };
    internal bool Bundled;
    // A vanilla pack tree includes historic versions. Compare numeric maxima per root.
    internal static string Group(string version) {
        var m=Regex.Match(version.Trim(),@"^(?:1\.)?([0-9]{2})\.([0-9]{1,5})(?:\.[0-9]{1,5})?$");
        if(!m.Success)return null;
        return "1."+m.Groups[1].Value+"."+(int.Parse(m.Groups[2].Value)/10*10);
    }

    internal static string Detect(string name, IEnumerable<string> paths,bool allowNew=false) {
        var signals = new HashSet<string>();
        var candidates = new Dictionary<string,HashSet<Version>>();
        var pattern = new Regex(@"^(.*?)(?:(behavior_packs|resource_packs)/)?vanilla_(1\.[0-9]{1,5}\.[0-9]{1,5})/manifest\.json$",RegexOptions.IgnoreCase);
        foreach (var path in paths) {
            if (!path.EndsWith("/manifest.json", StringComparison.OrdinalIgnoreCase)) continue;
            var m = pattern.Match(path);
            if (!m.Success) continue;
            string root=m.Groups[1].Value+m.Groups[2].Value;
            if (!candidates.ContainsKey(root)) candidates[root]=new HashSet<Version>();
            candidates[root].Add(new Version(m.Groups[3].Value));
        }
        bool tree=false;
        foreach (var versions in candidates.Values) {
            signals.Add(Group(versions.Max().ToString()));
            tree |= versions.Count>=2;
        }
        bool preview=Regex.IsMatch(name, "preview|预览|預覽", RegexOptions.IgnoreCase);
        bool named=false;
        foreach (Match m in Regex.Matches(name,@"(?:^|[^0-9.])(1\.[0-9]{1,5}\.[0-9]{1,5})(?:\.([0-9]{1,5}))?(?![0-9]|\.[0-9])")) {
            named=true;
            signals.Add(Group(m.Groups[1].Value));
            preview |= m.Groups[1].Value=="1.27.0" && m.Groups[2].Value=="22";
        }
        if ((!named && !tree) || signals.Count!=1 || signals.Contains(null)) return null;
        string key=signals.First()+(preview ? "-preview" : "");
        return allowNew || Versions.Contains(key) ? key : null;
    }

    internal static Schemas Builtin(string name) {
        if (!Versions.Contains(name)) throw new IOException("Unknown schema version: " + name);
        var db = new Schemas { Source = name, Bundled = true };
        using (var stream = typeof(Schemas).Assembly.GetManifestResourceStream("rules." + name))
        using (var gzip = new GZipStream(stream, CompressionMode.Decompress))
        using (var input = new StreamReader(gzip, Archive.Utf8)) {
            db.version = input.ReadLine();
            for (string line; (line = input.ReadLine()) != null;) {
                int tab = line.IndexOf('\t');
                if (tab < 1) throw new IOException("Invalid schema pack " + name);
                db.register(line.Substring(0, tab), obj(new Parser(line.Substring(tab + 1)).Parse()), false);
            }
        }
        if (db.count == 0) throw new IOException("Empty schema pack " + name);
        return db;
    }

    private void register(string file,Obj node,bool info) {
        if(info) {
            foreach(string key in new string[]{"build-version","target_minecraft_version","version"}) {
                if(!node.str(key).Equals("")) { version=node.str(key); break; }
            }
            return;
        }
        if(node.str("$id").Equals("")) return;
        string domain=file.Contains("/protocol/")?"protocol":file.Contains("/editor_studio_bridge/")?"editor":"minecraft";
        string id=path("/",node.str("$id"));
        Doc doc=new Doc(id,file,node.str("x-format-version"),domain,node);
        if(ids.ContainsKey(domain+id)) throw new IOException("Duplicate $id: "+id);
        ids.Add(domain+id,doc);
        paths.Add(domain+path("/",file),doc);
        if(++count>10000) throw new IOException("Too many schema files");
        string title=lower(node.str("title").Trim().Replace("%20"," "));
        // A wrapper title may be identical to its required payload key.
        // Never consume format_version twice or apply Minecraft aliases to protocol packets.
        bool wrapper=false;
        if(node.get("properties") is Obj) {
            Obj properties=obj(node.get("properties"));
            if(properties.ContainsKey("format_version")) {
                foreach(string k in properties.Keys) {
                    if(!k.Equals("format_version") && node.has("required",k) && properties.get(k) is Obj) {
                        if(lower(k).Equals(title)) wrapper=true;
                        index(lower(k),new Doc(id,file,doc.version,domain,obj(properties.get(k))));
                    }
                }
            }
        }
        if(!wrapper) index(title,doc);
        if(domain.Equals("minecraft") && !alias(title).Equals(title)) index(alias(title),doc);
    }

    private Doc select(string key,string target) {
        List<Doc> options;
        if(!roots.TryGetValue(lower(key),out options)) {
            string words=lower(key.Substring(key.IndexOf(':')+1)).Replace('_',' ').Replace('-',' ').Trim();
            foreach(string suffix in new[]{""," document"," file"})
                if(roots.TryGetValue(words+suffix,out options)) break;
        }
        Doc best=null, newest=null;
        long wanted=rank(target), score=-1, latest=-1;
        if(options!=null) foreach(Doc doc in options) {
            if(newest!=null && !newest.domain.Equals(doc.domain))
                throw new IOException("Ambiguous schema domain "+key);
            long v=rank(doc.version);
            if(newest==null || v>latest) { newest=doc; latest=v; }
            long priority=lower(doc.version).Equals(lower(target))?long.MaxValue:
                    v>=0 && v<=wanted?v:-1;
            if(priority>score) { best=doc; score=priority; }
        }
        // Match brax when a numeric header (including 0.0.0) predates all layouts.
        if(best==null && wanted>=0) best=newest;
        if(best==null) throw new IOException("Missing schema: "+key+" "+target);
        return best;
    }

    private Doc resolve(Doc doc,string reference) {
        int hash=reference.IndexOf('#');
        string id=hash<0?reference:reference.Substring(0,hash);
        Doc target; ids.TryGetValue(doc.domain+((id.Length==0)?doc.id:path(doc.id,id)),out target);
        if(target==null) paths.TryGetValue(doc.domain+path(doc.file,id),out target);
        if(target==null) throw new IOException("Missing $ref "+reference+" in "+doc.id);
        object node=target.node;
        if(hash>=0 && hash+1<reference.Length) {
            if(reference[hash+1]!='/') throw new IOException("Unsupported pointer "+reference);
            foreach(string p in reference.Substring(hash+2).Split('/')) {
                string token=Uri.UnescapeDataString(p).Replace("~1","/").Replace("~0","~");
                if(node is object[]) {
                    int i=int.Parse(token,CultureInfo.InvariantCulture);
                    object[] array=(object[])node;
                    if(i<0 || i>=array.Length) throw new IOException("Invalid pointer "+reference);
                    node=array[i];
                } else node=obj(node).get(token);
            }
        }
        return new Doc(target.id,target.file,target.version,target.domain,obj(node));
    }
    // Root aliases and variant preferences adapted from brarchive-extractor 0.2.5
    // schema-config.json (MIT, see localization/brarchive-extractor-MIT.txt).
    private static string alias(string title) {
        switch (title) {
            case "camera document": return "minecraft:camera_entity";
            case "block culling": return "minecraft:block_culling_rules";
            case "client biome definition": return "minecraft:client_biome";
            case "cameraaimassistcategoriesdefinition": return "minecraft:aim_assist_categories";
            case "camerasplinefile": return "minecraft:camera_custom_splines";
            case "spawn rules": return "minecraft:spawn_rules";
            case "item document": return "minecraft:item";
            case "item document (beta)": return "minecraft:item";
            case "trade table": return "tiers";
            case "crafting catalog document": return "minecraft:crafting_items_catalog";
            case "biome definition": return "minecraft:biome";
            case "camera preset": return "minecraft:camera_preset";
            case "camera preset v1.21.80": return "minecraft:camera_preset";
            case "camera preset v1.26.50": return "minecraft:camera_preset";
            case "dimension": return "minecraft:dimension";
            case "feature rule definition": return "minecraft:feature_rules";
            case "blockdefinitiondocument": return "minecraft:block";
            case "voxelshapefile": return "minecraft:voxel_shape";
            case "rules used by jigsaw structures to determine which blocks to modify or replace when placing a structure template in the world.": return "minecraft:processor_list";
            case "used to pair block rules with structure templates and to randomly place structure templates using a weighted list.": return "minecraft:template_pool";
            case "jigsawstructure": return "minecraft:jigsaw";
            case "a jigsaw structure set is a collection of jigsaw structures that are placed according to a set of rules.": return "minecraft:structure_set";
            case "actor document": return "minecraft:entity";
            case "atomic client entity document": return "minecraft:client_entity";
            case "cameraaimassistpresetdefinition": return "minecraft:aim_assist_preset";
            case "jigsaw structure metadata registry": return "minecraft:jigsaw_structure_metadata";
            case "server sound definition document": return "sound_definitions";
            default: return title;
        }
    }

    private static string preferred(string title) {
        switch (title) {
            case "molang string": return "string";
            case "crafting catalog item": return "string";
            case "vectorevents": return "array";
            case "color_expr": return "array";
            case "particle_motion_collision_event_vector": return "array";
            case "vec3": return "array";
            case "item descriptor": return "object";
            case "minecraft:icon v1.21.80": return "object";
            case "trade quantity": return "object";
            case "minecraft:hand_equipped": return "boolean";
            case "minecraft:max_stack_size": return "integer";
            default: return "";
        }
    }

    private class Session {
        private Schemas db;
        private Mcb.Reader r;
        private int nodes;
        internal Session(Schemas db,Mcb.Reader r) { this.db=db; this.r=r; }

        private int limit(int n) {
            if(n<0 || n>100000) throw r.Error("Invalid container size");
            return n;
        }

        private string resolvedType(Doc doc,Obj node) {
            for(int i=0;i<64;i++) {
                if(node.str("$ref").Equals("")) return node.str("type");
                doc=db.resolve(doc,node.str("$ref"));
                node=doc.node;
            }
            throw r.Error("Circular $ref");
        }

        private object variant(Doc doc,Obj node,int depth,string field) {
            string title=lower(node.str("title").Trim().Replace("%20"," "));
            object[] variants=node.arr("oneOf");
            if(variants.Length==0) throw r.Error("Empty oneOf");
            if(title.Equals("tradeitemlist")) {
                int count=limit(r.Length());
                List<object> items=new List<object>();
                for(int i=0;i<count;i++) items.Add(read(doc,obj(variants[0]),depth+1,field));
                if(count==1) return items[0];
                Obj result=new Obj();
                result.put("choice",items);
                return result;
            }
            bool tag=title.Equals("particle_curve") || title.Equals("particle_appearance_tinting color_data");
            foreach(object entry in variants) if(obj(entry).ContainsKey("x-ordinal-index")) tag=true;
            int selected=tag?r.ReadByte():-1;
            string preference=preferred(title);
            for(int i=0;i<variants.Length;i++) {
                Obj branch=obj(variants[i]);
                if(tag?branch.num("x-ordinal-index",i)==selected:
                        variants.Length==1 || (!(preference.Length==0) && preference.Equals(resolvedType(doc,branch)))) {
                    return read(doc,branch,depth+1,field);
                }
            }
            throw r.Error("Unresolved oneOf "+title+" tag "+selected);
        }

        private static bool ProtocolLength(string id, string field) {
            switch (id) {
                case "/noisedescriptor.json": return field=="amplitudes";
                case "/voxelshapes__serializablevoxelshape.json":
                    return field=="X Coordinates" || field=="Y Coordinates" || field=="Z Coordinates";
                case "/voxelshapes__serializablecells.json": return field=="Storage";
                case "/skinimage.json": return field=="ImageBytes";
                case "/availablecommandspacketconstrainedvaluedata.json": return field=="Constraint Indices";
                case "/legacysetslot.json": return field=="Slots";
                default: return false;
            }
        }

        private object sequence(Doc doc,Obj node,int depth,string field) {
            bool tuple=node.get("items") is object[];
            object[] items=node.arr("items");
            int fixedCount=tuple?items.Length:node.num("minItems",-1);
            if(!tuple && fixedCount!=node.num("maxItems",-1)) fixedCount=-1;
            if((doc.id.EndsWith("/server/biome/1.26.30/noisedescriptor.json") && field.Equals("amplitudes")) ||
               (doc.id.EndsWith("/server/entity/1.26.20/minecraft_behavior.jump_around_target.json") && field.Equals("jump_angles")) ||
               (doc.id.EndsWith("/client/particles/1.27.0/particle_curve_bezier.json") && field.Equals("nodes") && node.num("x-ordinal-index",-1)==0)) fixedCount=-1;
            if (doc.domain=="protocol" && ProtocolLength(doc.id, field)) fixedCount = -1;
            int count=limit(fixedCount<0?r.Length():fixedCount);
            if(!node.ContainsKey("items")) throw r.Error("Missing array items");
            if(tuple && count>items.Length) throw r.Error("Tuple length");
            List<object> result=new List<object>();
            for(int i=0;i<count;i++) {
                Obj child=obj(tuple?items[i]:node.get("items"));
                result.Add(read(doc,child,depth+1,""));
            }
            return result;
        }

        private Obj record(Doc doc,Obj node,int depth) {
            Obj result=new Obj();
            Obj props=node.ContainsKey("properties")?obj(node.get("properties")):new Obj();
            if(props.Count==0) {
                if(!node.ContainsKey("additionalProperties")) return result;
                Obj value=obj(node.get("additionalProperties"));
                int count=limit(r.Length());
                string kind=node.str("x-key-underlying-type");
                for(int i=0;i<count;i++) {
                    string k=(kind.Length==0) || kind.Equals("string")?r.Text():r.mapKey(kind);
                    if(result.ContainsKey(k)) throw r.Error("Duplicate map key "+k);
                    result.put(k,read(doc,value,depth+1,k));
                }
                return result;
            }
            bool components=true;
            foreach(string name in props.Keys) {
                if(!name.Contains(":") || obj(props.get(name)).ContainsKey("x-ordinal-index")) components=false;
            }
            var fields=new SortedDictionary<int,string>();
            foreach(string name in props.Keys) {
                int id=components?unchecked((int)Mcb.Hash(name)):obj(props.get(name)).num("x-ordinal-index",-1);
                if(!components && id<0) throw r.Error("Missing ordinal "+name);
                if(fields.ContainsKey(id)) throw r.Error("Duplicate field ID "+name);
                fields.Add(id,name);
            }
            if(components) {
                int count=limit(r.ReadInt32());
                for(int i=0;i<count;i++) {
                    int id=r.ReadInt32();
                    string name; fields.TryGetValue(id,out name);
                    if(name==null || result.ContainsKey(name)) throw r.Error("Unknown/duplicate component "+id);
                    result.put(name,read(doc,obj(props.get(name)),depth+1,name));
                }
            } else {
                foreach(string name in fields.Values) {
                    Obj prop=obj(props.get(name));
                    if(node.has("required",name) || prop.ContainsKey("default") || r.Bool()) {
                        result.put(name,read(doc,prop,depth+1,name));
                    }
                }
            }
            return result;
        }

        internal object read(Doc doc,Obj node,int depth,string field) {
            if(depth>96 || ++nodes>300000) throw r.Error("MCB nesting/size limit");
            r.checkNow();
            string reference=node.str("$ref");
            if(reference.Length!=0) {
                Doc next=db.resolve(doc,reference);
                Obj merged=new Obj();
                merged.putAll(next.node);
                foreach(string k in node.Keys) if(!k.Equals("$ref")) merged.put(k,node.get(k));
                return read(next,merged,depth+1,field);
            }
            if(node.ContainsKey("oneOf")) return variant(doc,node,depth,field);
            string type=node.str("type");
            if(type.Equals("object") || node.ContainsKey("properties") || node.ContainsKey("additionalProperties"))
                return record(doc,node,depth);
            if(type.Equals("array")) return sequence(doc,node,depth,field);
            if(type.Equals("boolean")) return r.Bool();
            if(type.Equals("string")) {
                string s=r.Text();
                if(node.ContainsKey("enum") && !node.has("enum",s)) throw r.Error("Unknown enum "+s);
                return s;
            }
            if(type.Equals("integer") || type.Equals("number")) return r.numeric(node.str("x-underlying-type"));
            throw r.Error("Unsupported schema "+doc.id+" "+field);
        }
    }

    internal object decode(Mcb.Reader reader,string key,string target) {
        Doc root=select(key,target);
        try {
            return new Session(this,reader).read(root,root.node,0,key);
        } catch(Exception e) {
            if(!(e is IOException || e is InvalidDataException || e is FormatException || e is OverflowException || e is ArgumentException)) throw;
            string detail=key+" "+target+" ["+root.id+"] "+e.Message;
            if(e is InvalidDataException) throw new InvalidDataException(detail,e);
            throw reader.Error(detail);
        }
    }
}
