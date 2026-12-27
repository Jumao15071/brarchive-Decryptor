package org.bedrockarchive.mobile;

import java.io.*;
import java.util.*;
import java.util.zip.*;
import java.nio.charset.StandardCharsets;

final class BdsRules {
    final String key,build,url;
    BdsRules(String line){
        String[] parts=line.split("\t");
        key=parts[0]; build=parts[1];
        url=parts[2].equals("-")?null:"https://codeload.github.com/bedrock-apis/bds-docs/zip/"+parts[2];
    }
    static List<BdsRules> read(InputStream stream) throws IOException {
        List<BdsRules> rules=new ArrayList<>();
        try(BufferedReader reader=new BufferedReader(new InputStreamReader(stream,StandardCharsets.UTF_8))){
            for(String s;(s=reader.readLine())!=null;)rules.add(new BdsRules(s));
        }
        return rules;
    }
    public String toString(){return key+"    ·    "+build;}
    String fileName(){return "brarchive-rules-"+build+".zip";}
    private static void add(ZipOutputStream zip,String path,String text) throws IOException {
        zip.putNextEntry(new ZipEntry(path));
        zip.write(text.getBytes(StandardCharsets.UTF_8));
        zip.closeEntry();
    }
    void export(InputStream pack,OutputStream output) throws IOException {
        try(BufferedReader reader=new BufferedReader(new InputStreamReader(new GZIPInputStream(pack),StandardCharsets.UTF_8));
            ZipOutputStream zip=new ZipOutputStream(new BufferedOutputStream(output))){
            if(!build.equals(reader.readLine()))throw new IOException(key);
            add(zip,"exist.json","{\"build-version\":\""+build+"\"}");
            for(String line;(line=reader.readLine())!=null;){
                int tab=line.indexOf('\t');
                if(tab<2||line.charAt(0)!='/')throw new IOException(key);
                add(zip,"metadata/json_schemas"+line.substring(0,tab),line.substring(tab+1));
            }
        }
    }
}
