package org.bedrockarchive.mobile;
import java.io.*;
public class VerifyOnline {
 public static void main(String[] args)throws Exception{
    File dir=new File(args[0]);
    dir.mkdirs();
    for(String v:new String[]{"26.51","1.26.70","1.27.0-preview","1.27.10","1.27.20","1.27.0"}){
        boolean preview=v.endsWith("-preview");
        String number=v.replace("-preview","");
        try {
            String url=OnlineRules.page(number,preview);
            if(!url.startsWith("https://github.com/bedrock-apis/bds-docs/tree/")||preview!=url.endsWith("/preview"))throw new AssertionError(v);
            System.out.println("PASS "+v+" => "+url);
        }catch(OnlineRules.Mismatch e){
            if(!v.startsWith("1.27.")||preview)throw e;
            System.out.println("PASS unavailable "+e.getMessage());
        }
    }
 }
}
