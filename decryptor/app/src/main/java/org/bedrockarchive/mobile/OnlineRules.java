package org.bedrockarchive.mobile;
import java.io.*;
import java.util.*;
import java.util.zip.*;
import java.net.*;
import java.nio.file.*;

final class OnlineRules {
    static File[] cached(File dir){
        File[] items=dir.listFiles(f->f.isFile()&&f.getName().matches("1[.][0-9]{2}[.][0-9]{1,5}(-preview)?[.]zip"));
        if(items==null)return new File[0];
        Arrays.sort(items,Collections.reverseOrder());
        return items;
    }
    static File find(File dir,String key){
        for(File f:cached(dir))if(f.getName().equals(key+".zip"))return f;
        return null;
    }
    static Schemas install(File source,File dir,String key)throws IOException{
        String group=Schemas.group(key.replace("-preview",""));
        if(group==null||!(key.equals(group)||key.equals(group+"-preview")))throw new IOException(key);
        if(!dir.isDirectory()&&!dir.mkdirs()&&!dir.isDirectory())throw new IOException(dir.toString());
        File tmp=File.createTempFile("verified-", ".tmp",dir);
        File target=new File(dir,key+".zip");
        try{
            try(ZipFile raw=new ZipFile(source);
                ZipOutputStream compact=new ZipOutputStream(new BufferedOutputStream(new FileOutputStream(tmp)))){
                boolean components=false,document=false;
                int info=0,files=0,total=0;
                byte[] buffer=new byte[32768];
                Enumeration<? extends ZipEntry> list=raw.entries();
                while(list.hasMoreElements()){
                    ZipEntry e=list.nextElement();
                    String name=e.getName().substring(e.getName().indexOf('/')+1);
                    if(name.equals("exist.json")){
                        if((e.getName().startsWith("bds-docs-preview/")&&!key.endsWith("-preview"))||(e.getName().startsWith("bds-docs-stable")&&key.endsWith("-preview")))throw new Mismatch(key,e.getName());
                        info++;
                    }
                    else if(!name.startsWith("metadata/json_schemas/")||!name.endsWith(".json"))continue;
                    components |= name.equals("metadata/json_schemas/server/camera/1.21.100/CameraDefinitions.json");
                    document |= name.toLowerCase(Locale.ROOT).endsWith("/cameradocument.json");
                    if(++files>10001||e.getSize()>4194304)throw new IOException("Schema size limit");
                    compact.putNextEntry(new ZipEntry(Batch.safePath(name)));
                    try(InputStream input=raw.getInputStream(e)){
                        for(int n;(n=input.read(buffer))!=-1;){
                            if((total+=n)>33554432)throw new IOException("Schema size limit");
                            compact.write(buffer,0,n);
                        }
                    }
                    compact.closeEntry();
                }
                // Local camera root references the downloaded component layout.
                if(components&&!document){
                    compact.putNextEntry(new ZipEntry("metadata/json_schemas/client/camera/0.0.0/CameraDocument.json"));
                    compact.write("{\"title\":\"Camera Document\",\"$id\":\"/client/camera/0.0.0/CameraDocument.json\",\"x-format-version\":\"0.0.0\",\"type\":\"object\",\"required\":[\"description\",\"components\"],\"properties\":{\"description\":{\"type\":\"object\",\"x-ordinal-index\":0,\"required\":[\"identifier\"],\"properties\":{\"identifier\":{\"type\":\"string\",\"x-ordinal-index\":0}}},\"components\":{\"$ref\":\"/server/camera/1.21.100/CameraDefinitions.json\",\"x-ordinal-index\":1}}}".getBytes(java.nio.charset.StandardCharsets.UTF_8));
                    compact.closeEntry();
                }
                if(info!=1||files<2)throw new IOException("exist.json / metadata/json_schemas");
            }
            Schemas db=Schemas.zip(tmp);
            if(!group.equals(Schemas.group(db.version)))throw new Mismatch(key,db.version);
            Files.move(tmp.toPath(),target.toPath(),StandardCopyOption.ATOMIC_MOVE,StandardCopyOption.REPLACE_EXISTING);
            return db;
        }finally{tmp.delete();}
    }
    static final class Mismatch extends IOException{
        final String expected,actual;
        Mismatch(String expected,String actual){super(expected+" ≠ "+actual);this.expected=expected;this.actual=actual;}
    }
    // Only read the version marker. The user's browser handles ZIP downloads.
    static String page(String version,boolean preview)throws IOException{
        String group=Schemas.group(version);
        if(group==null)throw new IOException("26.51 / 27.10");
        String actual="HTTP 404";
        for(String branch:preview?new String[]{"preview"}:new String[]{"stable-"+group,"stable"}){
            HttpURLConnection conn=(HttpURLConnection)new URL("https://raw.githubusercontent.com/bedrock-apis/bds-docs/"+branch+"/exist.json").openConnection();
            conn.setConnectTimeout(12000);
            conn.setReadTimeout(12000);
            conn.setInstanceFollowRedirects(false);
            conn.setRequestProperty("User-Agent","brarchive-unpacker");
            try{
                int code=conn.getResponseCode();
                if(code==404)continue;
                if(code!=200)throw new IOException("HTTP "+code);
                try(InputStream in=conn.getInputStream()){
                    byte[] buf=new byte[65536];
                    int n=0,r;
                    while(n<buf.length&&(r=in.read(buf,n,buf.length-n))>0)n+=r;
                    java.util.regex.Matcher m=java.util.regex.Pattern.compile("\"build-version\"\\s*:\\s*\"([0-9.]+)\"").matcher(new String(buf,0,n,"UTF-8"));
                    if(!m.find()||n==buf.length)throw new IOException("exist.json");
                    actual=m.group(1);
                    if(group.equals(Schemas.group(actual)))return "https://github.com/bedrock-apis/bds-docs/tree/"+branch;
                    break;
                }
            }finally{conn.disconnect();}
        }
        throw new Mismatch(group+(preview?"-preview":""),actual);
    }
}
