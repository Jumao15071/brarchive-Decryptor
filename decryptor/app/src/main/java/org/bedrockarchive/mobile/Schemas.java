package org.bedrockarchive.mobile;

import java.io.*;
import java.util.*;
import java.nio.charset.StandardCharsets;
import java.nio.ByteBuffer;
import java.util.zip.ZipFile;

final class Schemas {
    private static class Obj extends LinkedHashMap<String,Object> {
        String str(String key) {
            if(key.equals("type") && get(key) instanceof Object[])
                for(Object t:arr(key)) if(t instanceof String && !t.equals("null")) return (String)t;
            return get(key) instanceof String ? (String)get(key) : "";
        }
        int num(String key, int fallback) throws IOException {
            if (!containsKey(key)) return fallback;
            if (!(get(key) instanceof Integer)) throw new IOException("Invalid " + key);
            return (Integer)get(key);
        }
        Object[] arr(String key) { return get(key) instanceof Object[] ? (Object[])get(key) : new Object[0]; }
        boolean has(String key, String value) { return Arrays.asList(arr(key)).contains(value); }
    }

    // Parse metadata as data only. Large defaults and floating-point literals need
    // no arithmetic here: only integer ordinals and lengths are interpreted.
    private static class Parser {
        final String s;
        int p, nodes;
        Parser(String s) { this.s=s; }
        IOException invalid() { return new IOException("Invalid JSON at " + p); }
        char peek() throws IOException {
            while (p<s.length() && " \r\n\t".indexOf(s.charAt(p))>=0) p++;
            if (p>=s.length()) throw invalid();
            return s.charAt(p);
        }
        String string() throws IOException {
            if (peek()!='"') throw invalid();
            p++;
            StringBuilder b=new StringBuilder();
            while (p<s.length()) {
                char c=s.charAt(p++);
                if (c=='"') return b.toString();
                if (c<32) throw invalid();
                if (c=='\\') {
                    if (p==s.length()) throw invalid();
                    char e=s.charAt(p++);
                    if (e=='u') {
                        int n=0;
                        for(int i=0;i<4;i++) {
                            int d=p<s.length()?Character.digit(s.charAt(p++),16):-1;
                            if(d<0) throw invalid();
                            n=n*16+d;
                        }
                        c=(char)n;
                    } else {
                        int i="\"\\/bfnrt".indexOf(e);
                        if(i<0) throw invalid();
                        c="\"\\/\b\f\n\r\t".charAt(i);
                    }
                }
                b.append(c);
            }
            throw invalid();
        }
        Object value(int depth) throws IOException {
            if(depth>96 || ++nodes>150000) throw invalid();
            char c=peek();
            if(c=='"') return string();
            if(c=='{' || c=='[') {
                p++;
                boolean object=c=='{';
                char end=object?'}':']';
                Obj map=new Obj();
                List<Object> list=new ArrayList<>();
                if(peek()!=end) for(;;) {
                    if(object) {
                        String k=string();
                        if(map.containsKey(k) || peek()!=':') throw invalid();
                        p++;
                        map.put(k,value(depth+1));
                    } else list.add(value(depth+1));
                    if(peek()==end) break;
                    if(peek()!=',') throw invalid();
                    p++;
                }
                p++;
                return object?map:list.toArray();
            }
            int start=p;
            while(p<s.length() && ",]} \t\r\n".indexOf(s.charAt(p))<0) p++;
            String v=s.substring(start,p);
            if(v.equals("null")) return null;
            if(v.equals("true") || v.equals("false")) return Boolean.valueOf(v);
            if(!v.matches("-?(0|[1-9][0-9]*)(\\.[0-9]+)?([Ee][+-]?[0-9]+)?")) throw invalid();
            try { return Integer.valueOf(v); } catch(NumberFormatException e) { return Double.valueOf(v); }
        }
        Object parse() throws IOException {
            if(s.startsWith("\ufeff")) p++;
            Object result=value(0);
            if(!s.substring(p).trim().isEmpty()) throw invalid();
            return result;
        }
    }

    static Schemas zip(File file) throws IOException {
        try(ZipFile zip=new ZipFile(file)) {
            return load(Batch.zipItems(zip,false,()->{}));
        }
    }

    static Schemas load(List<Batch.Item> files) throws IOException {
        Schemas db=new Schemas();
        boolean standard=false;
        for(Batch.Item f:files) if(("/"+f.path).contains("/metadata/json_schemas/")) standard=true;
        byte[] buf=new byte[16384];
        int total=0;
        for(Batch.Item f:files) {
            if(f.open==null || !lower(f.path).endsWith(".json")) continue;
            String name="/"+f.path;
            boolean info=name.endsWith("/exist.json") || name.endsWith("/export-report.json");
            if(standard && !info && !name.contains("/metadata/json_schemas/")) continue;
            try(InputStream in=f.open.open()) {
                ByteArrayOutputStream out=new ByteArrayOutputStream();
                for(int n;(n=in.read(buf))!=-1;) {
                    total+=n;
                    if(total>32*1024*1024 || out.size()+n>4*1024*1024) throw new IOException("Schema size limit");
                    out.write(buf,0,n);
                }
                String source=StandardCharsets.UTF_8.newDecoder().decode(ByteBuffer.wrap(out.toByteArray())).toString();
                Object json=new Parser(source).parse();
                if(json instanceof Obj) db.register(name,(Obj)json,info);
            } catch(IOException e) { throw new IOException(f.path+": "+e.getMessage(),e); }
        }
        if(db.count==0) throw new IOException("No JSON Schema with $id");
        return db;
    }

    private static String lower(String s) { return s.toLowerCase(Locale.ROOT); }
    private static Obj obj(Object o) throws IOException {
        if(!(o instanceof Obj)) throw new IOException("Expected schema object");
        return (Obj)o;
    }

    private static class Doc {
        String id, file, version, domain;
        Obj node;
        Doc(String id,String file,String version,String domain,Obj node) {
            this.id=id; this.file=file; this.version=version; this.domain=domain; this.node=node;
        }
    }

    private final Map<String,Doc> ids=new HashMap<>();
    private final Map<String,Doc> paths=new HashMap<>();
    private final Map<String,List<Doc>> roots=new HashMap<>();
    int count;
    String version="?";

    private static String unescape(String value) {
        try {
            return java.net.URLDecoder.decode(value.replace("+","%2B"),"UTF-8").replace((char)92,'/');
        } catch(IllegalArgumentException | UnsupportedEncodingException e) { return value; }
    }

    private static String path(String base,String ref) {
        String full=ref.startsWith("/")?ref:base.substring(0,base.lastIndexOf('/')+1)+ref;
        List<String> parts=new ArrayList<>();
        for(String part:unescape(full).split("/")) {
            if(part.isEmpty() || part.equals(".")) continue;
            if(part.equals("..")) {
                if(!parts.isEmpty()) parts.remove(parts.size()-1);
            } else parts.add(part);
        }
        return lower("/"+String.join("/",parts));
    }

    private void index(String key,Doc doc) {
        if(key.isEmpty()) return;
        if(!roots.containsKey(key)) roots.put(key,new ArrayList<Doc>());
        roots.get(key).add(doc);
    }

    static final String[] VERSIONS = { "1.27.0-preview", "1.26.70", "1.26.60", "1.26.50", "1.26.40", "1.26.30", "1.26.20", "1.26.10", "1.26.0", "1.21.130" };
    boolean bundled;
    static String group(String version){
        java.util.regex.Matcher m=java.util.regex.Pattern.compile("^(?:1[.])?([0-9]{2})[.]([0-9]{1,5})(?:[.][0-9]{1,5})?$").matcher(version.trim());
        if(!m.matches()) return null;
        return "1."+m.group(1)+"."+(Integer.parseInt(m.group(2))/10*10);
    }

    static String detect(String name,List<Batch.Item> items){return detect(name,items,false);}
    static String detect(String name, List<Batch.Item> items,boolean allowNew) {
        Set<String> signals = new HashSet<>();
        Map<String,Set<String>> roots = new HashMap<>();
        java.util.regex.Pattern pattern=java.util.regex.Pattern.compile("^(.*?)(?:(behavior_packs|resource_packs)/)?vanilla_(1\\.[0-9]{1,5}\\.[0-9]{1,5})/manifest\\.json$");
        for(Batch.Item item:items) {
            if(item.open==null) continue;
            String path=item.path.toLowerCase(Locale.ROOT);
            if(!path.endsWith("/manifest.json")) continue;
            java.util.regex.Matcher m=pattern.matcher(path);
            if(m.matches()) roots.computeIfAbsent(m.group(1)+m.group(2),k->new HashSet<>()).add(m.group(3));
        }
        boolean tree=false;
        for(Set<String> versions:roots.values()){
            tree |= versions.size()>=2;
            signals.add(group(Collections.max(versions,Comparator.comparingLong(Schemas::gameRank))));
        }
        boolean preview=name.toLowerCase(Locale.ROOT).contains("preview")||name.contains("预览")||name.contains("預覽");
        boolean named=false;
        java.util.regex.Matcher m=java.util.regex.Pattern.compile("(?:^|[^0-9.])(1\\.[0-9]{1,5}\\.[0-9]{1,5})(?:\\.([0-9]{1,5}))?(?![0-9]|\\.[0-9])").matcher(name);
        while(m.find()){
            named=true;
            signals.add(group(m.group(1)));
            preview |= "1.27.0".equals(m.group(1)) && "22".equals(m.group(2));
        }
        if((!named&&!tree)||signals.size()!=1||signals.contains(null))return null;
        String key=signals.iterator().next()+(preview?"-preview":"");
        return allowNew||Arrays.asList(VERSIONS).contains(key)?key:null;
    }

    private static long gameRank(String version){
        String[] parts=version.split("[.]");
        return Long.parseLong(parts[1])*100000L+Long.parseLong(parts[2]);
    }

    static Schemas builtin(InputStream stream) throws IOException {
        Schemas db = new Schemas();
        db.bundled = true;
        try (InputStream source = stream;
             BufferedReader input = new BufferedReader(new InputStreamReader(
                 new java.util.zip.GZIPInputStream(source), StandardCharsets.UTF_8))) {
            db.version = input.readLine();
            for (String line; (line = input.readLine()) != null;) {
                int tab = line.indexOf('\t');
                if (tab < 1) throw new IOException("Invalid schema pack");
                db.register(line.substring(0, tab), obj(new Parser(line.substring(tab + 1)).parse()), false);
            }
        }
        if (db.count == 0) throw new IOException("Empty schema pack");
        return db;
    }

    private void register(String file,Obj node,boolean info) throws IOException {
        if(info) {
            for(String key:new String[]{"build-version","target_minecraft_version","version"}) {
                if(!node.str(key).isEmpty()) { version=node.str(key); break; }
            }
            return;
        }
        if(node.str("$id").isEmpty()) return;
        String domain=file.contains("/protocol/")?"protocol":file.contains("/editor_studio_bridge/")?"editor":"minecraft";
        String id=path("/",node.str("$id"));
        Doc doc=new Doc(id,file,node.str("x-format-version"),domain,node);
        if(++count>10000) throw new IOException("Too many schema files");
        if(ids.containsKey(domain+id)) throw new IOException("Duplicate $id: "+id);
        ids.put(domain+id,doc);
        paths.put(domain+path("/",file),doc);
        String title=lower(node.str("title").trim().replace("%20"," "));
        // A wrapper title may be identical to its required payload key.
        // Never consume format_version twice or apply Minecraft aliases to protocol packets.
        boolean wrapper=false;
        if(node.get("properties") instanceof Obj) {
            Obj properties=obj(node.get("properties"));
            if(properties.containsKey("format_version")) {
                for(String k:properties.keySet()) {
                    if(!k.equals("format_version") && node.has("required",k) && properties.get(k) instanceof Obj) {
                        if(lower(k).equals(title)) wrapper=true;
                        index(lower(k),new Doc(id,file,doc.version,domain,obj(properties.get(k))));
                    }
                }
            }
        }
        if(!wrapper) index(title,doc);
        if(domain.equals("minecraft") && !alias(title).equals(title)) index(alias(title),doc);
    }

    private static long rank(String s) {
        if(!s.matches("[0-9]{1,5}\\.[0-9]{1,5}\\.[0-9]{1,5}")) return -1;
        long n=0;
        for(String part:s.split("\\.")) n=n*100000+Integer.parseInt(part);
        return n;
    }

    private Doc select(String key,String target) throws IOException {
        List<Doc> options=roots.get(lower(key));
        if(options==null) {
            String words=lower(key.substring(key.indexOf(':')+1)).replace('_',' ').replace('-',' ').trim();
            for(String suffix:new String[]{""," document"," file"}) {
                options=roots.get(words+suffix);
                if(options!=null) break;
            }
        }
        Doc best=null, newest=null;
        long wanted=rank(target), score=-1, latest=-1;
        if(options!=null) for(Doc doc:options) {
            if(newest!=null && !newest.domain.equals(doc.domain))
                throw new IOException("Ambiguous schema domain "+key);
            long v=rank(doc.version);
            if(newest==null || v>latest) { newest=doc; latest=v; }
            long priority=lower(doc.version).equals(lower(target))?Long.MAX_VALUE:
                    v>=0 && v<=wanted?v:-1;
            if(priority>score) { best=doc; score=priority; }
        }
        // Match brax when a numeric header (including 0.0.0) predates all layouts.
        if(best==null && wanted>=0) best=newest;
        if(best==null) throw new IOException("Missing schema: "+key+" "+target);
        return best;
    }

    private Doc resolve(Doc doc,String ref) throws IOException {
        int hash=ref.indexOf('#');
        String id=hash<0?ref:ref.substring(0,hash);
        Doc target=ids.get(doc.domain+(id.isEmpty()?doc.id:path(doc.id,id)));
        if(target==null) target=paths.get(doc.domain+path(doc.file,id));
        if(target==null) throw new IOException("Missing $ref "+ref+" in "+doc.id);
        Object node=target.node;
        if(hash>=0 && hash+1<ref.length()) {
            if(ref.charAt(hash+1)!='/') throw new IOException("Unsupported pointer "+ref);
            for(String p:ref.substring(hash+2).split("/")) {
                String token=unescape(p).replace("~1","/").replace("~0","~");
                if(node instanceof Object[]) {
                    int i=Integer.parseInt(token);
                    Object[] array=(Object[])node;
                    if(i<0 || i>=array.length) throw new IOException("Invalid pointer "+ref);
                    node=array[i];
                } else node=obj(node).get(token);
            }
        }
        return new Doc(target.id,target.file,target.version,target.domain,obj(node));
    }
    // Root aliases and variant preferences adapted from brarchive-extractor 0.2.5
    // schema-config.json (MIT, see localization/brarchive-extractor-MIT.txt).
    private static String alias(String title) {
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

    private static String preferred(String title) {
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

    private static class Session {
        private Schemas db;
        private Mcb.Reader r;
        private int nodes;
        Session(Schemas db,Mcb.Reader r) { this.db=db; this.r=r; }

        private int limit(int n) throws IOException {
            if(n<0 || n>100000) throw r.error("Invalid container size");
            return n;
        }

        private String resolvedType(Doc doc,Obj node) throws IOException {
            for(int i=0;i<64;i++) {
                if(node.str("$ref").isEmpty()) return node.str("type");
                doc=db.resolve(doc,node.str("$ref"));
                node=doc.node;
            }
            throw r.error("Circular $ref");
        }

        private Object variant(Doc doc,Obj node,int depth,String field) throws IOException {
            String title=lower(node.str("title").trim().replace("%20"," "));
            Object[] variants=node.arr("oneOf");
            if(variants.length==0) throw r.error("Empty oneOf");
            if(title.equals("tradeitemlist")) {
                int count=limit(r.length());
                List<Object> items=new ArrayList<>();
                for(int i=0;i<count;i++) items.add(read(doc,obj(variants[0]),depth+1,field));
                if(count==1) return items.get(0);
                Obj result=new Obj();
                result.put("choice",items);
                return result;
            }
            boolean tag=title.equals("particle_curve") || title.equals("particle_appearance_tinting color_data");
            for(Object entry:variants) if(obj(entry).containsKey("x-ordinal-index")) tag=true;
            int selected=tag?r.u8():-1;
            String preference=preferred(title);
            for(int i=0;i<variants.length;i++) {
                Obj branch=obj(variants[i]);
                if(tag?branch.num("x-ordinal-index",i)==selected:
                        variants.length==1 || (!preference.isEmpty() && preference.equals(resolvedType(doc,branch)))) {
                    return read(doc,branch,depth+1,field);
                }
            }
            throw r.error("Unresolved oneOf "+title+" tag "+selected);
        }

        private static boolean protocolLength(String id, String field) {
            switch (id) {
                case "/noisedescriptor.json": return field.equals("amplitudes");
                case "/voxelshapes__serializablevoxelshape.json":
                    return field.equals("X Coordinates") || field.equals("Y Coordinates") || field.equals("Z Coordinates");
                case "/voxelshapes__serializablecells.json": return field.equals("Storage");
                case "/skinimage.json": return field.equals("ImageBytes");
                case "/availablecommandspacketconstrainedvaluedata.json": return field.equals("Constraint Indices");
                case "/legacysetslot.json": return field.equals("Slots");
                default: return false;
            }
        }

        private Object sequence(Doc doc,Obj node,int depth,String field) throws IOException {
            boolean tuple=node.get("items") instanceof Object[];
            Object[] items=node.arr("items");
            int fixed=tuple?items.length:node.num("minItems",-1);
            if(!tuple && fixed!=node.num("maxItems",-1)) fixed=-1;
            if((doc.id.endsWith("/server/biome/1.26.30/noisedescriptor.json") && field.equals("amplitudes")) ||
               (doc.id.endsWith("/server/entity/1.26.20/minecraft_behavior.jump_around_target.json") && field.equals("jump_angles")) ||
               (doc.id.endsWith("/client/particles/1.27.0/particle_curve_bezier.json") && field.equals("nodes") && node.num("x-ordinal-index",-1)==0)) fixed=-1;
            if (doc.domain.equals("protocol") && protocolLength(doc.id, field)) fixed = -1;
            int count=limit(fixed<0?r.length():fixed);
            if(!node.containsKey("items")) throw r.error("Missing array items");
            if(tuple && count>items.length) throw r.error("Tuple length");
            List<Object> result=new ArrayList<>();
            for(int i=0;i<count;i++) {
                Obj child=obj(tuple?items[i]:node.get("items"));
                result.add(read(doc,child,depth+1,""));
            }
            return result;
        }

        private Obj record(Doc doc,Obj node,int depth) throws IOException {
            Obj result=new Obj();
            Obj props=node.containsKey("properties")?obj(node.get("properties")):new Obj();
            if(props.size()==0) {
                if(!node.containsKey("additionalProperties")) return result;
                Obj value=obj(node.get("additionalProperties"));
                int count=limit(r.length());
                String kind=node.str("x-key-underlying-type");
                for(int i=0;i<count;i++) {
                    String k=kind.isEmpty() || kind.equals("string")?r.string():r.mapKey(kind);
                    if(result.containsKey(k)) throw r.error("Duplicate map key "+k);
                    result.put(k,read(doc,value,depth+1,k));
                }
                return result;
            }
            boolean components=true;
            for(String name:props.keySet()) {
                if(!name.contains(":") || obj(props.get(name)).containsKey("x-ordinal-index")) components=false;
            }
            Map<Integer,String> fields=new TreeMap<>();
            for(String name:props.keySet()) {
                int id=components?Mcb.hash(name):obj(props.get(name)).num("x-ordinal-index",-1);
                if(!components && id<0) throw r.error("Missing ordinal "+name);
                if(fields.containsKey(id)) throw r.error("Duplicate field ID "+name);
                fields.put(id,name);
            }
            if(components) {
                int count=limit(r.i32());
                for(int i=0;i<count;i++) {
                    int id=r.i32();
                    String name=fields.get(id);
                    if(name==null || result.containsKey(name)) throw r.error("Unknown/duplicate component "+id);
                    result.put(name,read(doc,obj(props.get(name)),depth+1,name));
                }
            } else {
                for(String name:fields.values()) {
                    Obj prop=obj(props.get(name));
                    if(node.has("required",name) || prop.containsKey("default") || r.bool()) {
                        result.put(name,read(doc,prop,depth+1,name));
                    }
                }
            }
            return result;
        }

        Object read(Doc doc,Obj node,int depth,String field) throws IOException {
            if(depth>96 || ++nodes>300000) throw r.error("MCB nesting/size limit");
            r.checkNow();
            String ref=node.str("$ref");
            if(!ref.isEmpty()) {
                Doc next=db.resolve(doc,ref);
                Obj merged=new Obj();
                merged.putAll(next.node);
                for(String k:node.keySet()) if(!k.equals("$ref")) merged.put(k,node.get(k));
                return read(next,merged,depth+1,field);
            }
            if(node.containsKey("oneOf")) return variant(doc,node,depth,field);
            String type=node.str("type");
            if(type.equals("object") || node.containsKey("properties") || node.containsKey("additionalProperties"))
                return record(doc,node,depth);
            if(type.equals("array")) return sequence(doc,node,depth,field);
            if(type.equals("boolean")) return r.bool();
            if(type.equals("string")) {
                String s=r.string();
                if(node.containsKey("enum") && !node.has("enum",s)) throw r.error("Unknown enum "+s);
                return s;
            }
            if(type.equals("integer") || type.equals("number")) return r.numeric(node.str("x-underlying-type"));
            throw r.error("Unsupported schema "+doc.id+" "+field);
        }
    }

    Object decode(Mcb.Reader reader,String key,String target) throws IOException {
        Doc root=select(key,target);
        try {
            return new Session(this,reader).read(root,root.node,0,key);
        } catch(IOException e) {
            throw new IOException(key+" "+target+" ["+root.id+"] "+e.getMessage(),e);
        }
    }
}
