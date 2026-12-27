package org.bedrockarchive.mobile;

import com.whl.quickjs.wrapper.QuickJSContext;
import com.whl.quickjs.wrapper.JSObject;
import java.io.*;
import java.nio.charset.StandardCharsets;

// The only code evaluated here is the packaged computation bundle.
// Neither paths nor user data are interpolated into scripts.
final class NativeEngine implements AutoCloseable {
    private final QuickJSContext context;
    private final JSObject global;
    NativeEngine(){
        context=QuickJSContext.create();
        context.setMaxStackSize(1024*1024);
        context.setMemoryLimit(512*1024*1024);
        global=context.getGlobalObject();
    }
    static byte[] read(InputStream source,int limit)throws IOException{
        try(InputStream in=source;ByteArrayOutputStream data=new ByteArrayOutputStream()){
            byte[] buf=new byte[32768];
            for(int n;(n=in.read(buf))!=-1;){
                if(n>limit-data.size())throw new IOException("文件过大，请使用主界面");
                data.write(buf,0,n);
            }
            return data.toByteArray();
        }
    }
    int add(int index,InputStream in,int max)throws IOException{
        byte[] bytes=read(in,max);
        global.setProperty("part"+index,bytes);
        return bytes.length;
    }
    String run(String program,String metadata)throws IOException{
        global.setProperty("part0",metadata.getBytes(StandardCharsets.UTF_8));
        context.evaluate(program,"brax.js");
        byte[] bytes=global.getBytes("report");
        if(bytes==null)throw new IOException("未收到计算结果");
        return new String(bytes,StandardCharsets.UTF_8);
    }
    File save(File dir,String field)throws IOException{
        byte[] bytes=global.getBytes(field);
        if(bytes==null)return null;
        if(bytes.length<22||bytes.length>384*1024*1024)throw new IOException("无效 ZIP");
        File file=File.createTempFile("brax-", ".zip",dir);
        try(FileOutputStream output=new FileOutputStream(file)){output.write(bytes);}
        catch(IOException e){file.delete();throw e;}
        return file;
    }
    public void close(){context.close();}
}
