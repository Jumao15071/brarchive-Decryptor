package org.bedrockarchive.mobile;
import java.io.*;
import java.util.zip.*;
import java.nio.charset.StandardCharsets;
public final class VerifyNative {
 public static void main(String[] args)throws Exception{
    System.load(new File(args[0]).getAbsolutePath());
    File assets=new File(args[1]);
    File out=new File(args[3]);out.mkdirs();
    for(String kind:new String[]{"explicit","auto","folder","unknown","external"}){
        boolean folder=kind.equals("folder"),external=kind.equals("external");
        String key=kind.equals("auto")||kind.equals("unknown")?"auto":"1.27.0-preview";
        String name=kind.equals("auto")?"cameras-1.27.0.22.brarchive":"cameras.brarchive";
        try(NativeEngine js=new NativeEngine()){
            js.add(3,new FileInputStream(args[2]),160<<20);
            if(external)js.add(1,new FileInputStream(args[4]),64<<20);
            else js.add(4,new FileInputStream(new File(assets,"rules/1.27.0-preview.gz")),64<<20);
            String meta="{\"names\":[\""+name+"\"],\"key\":\""+key+"\",\"folder\":"+folder+",\"versions\":[\"1.27.0-preview\"],\"flags\":\"--report --list-all --indent-size 2"+(folder?" --in-place":"")+"\",\"conflict\":\"coexist\",\"custom\":\"\"}";
            String program=new String(NativeEngine.read(new FileInputStream(new File(assets,"brax.js")),4000000),StandardCharsets.UTF_8);
            String log=js.run(program,meta);
            System.out.println(kind+" "+log.substring(0,Math.min(95,log.length())));
            File archive=js.save(out,"archive"),changes=js.save(out,"modified");
            if(kind.equals("unknown")){
                if(archive!=null||!log.contains("手动选择"))throw new AssertionError(log);
                continue;
            }
            if(archive==null||!log.contains("失败 0")||folder!=(changes!=null))throw new AssertionError(log);
            try(ZipFile zip=new ZipFile(archive)){
                String root=name.replace(".brarchive","");
                if(zip.getEntry(root+"/.brarchive-report.json")==null)throw new IOException("report");
                String json=new String(NativeEngine.read(zip.getInputStream(zip.getEntry(root+"/death.json")),1<<20),StandardCharsets.UTF_8);
                if(!json.contains("minecraft:death_camera"))throw new IOException("camera");
            }
        }
    }
    System.out.println("PASS JVM native");
 }
}