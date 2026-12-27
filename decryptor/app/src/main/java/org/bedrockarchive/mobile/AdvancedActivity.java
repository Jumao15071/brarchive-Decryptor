package org.bedrockarchive.mobile;

import android.app.*;
import android.content.Intent;
import android.database.Cursor;
import android.graphics.*;
import android.net.Uri;
import android.os.Bundle;
import android.provider.DocumentsContract;
import android.provider.DocumentsContract.Document;
import android.view.*;
import android.widget.*;
import com.whl.quickjs.android.QuickJSLoader;
import java.io.*;
import java.util.*;
import java.util.zip.*;
import java.nio.charset.StandardCharsets;
import org.json.JSONObject;
import org.json.JSONArray;

public final class AdvancedActivity extends Activity {
    private static final int INPUT=1,TREE=2,SCHEMA=3,CONFIG=4,PREVIOUS=5,SAVE=6;
    private final List<Uri> files=new ArrayList<>();
    private final List<String> keys=new ArrayList<>();
    private final List<CheckBox> options=new ArrayList<>();
    private Uri folder,schema,previous;
    private File output,changes;
    private TextView source,ruleName,priorName,report;
    private EditText config,extra,width;
    private Spinner version,filter,conflict;
    private Button save,apply,go;
    private LinearLayout page;
    private ScrollView scroll;
    private boolean busy;
    private int dp(int n){return Math.round(getResources().getDisplayMetrics().density*n);}
    private <T extends View> T add(T v){
        LinearLayout.LayoutParams lp=new LinearLayout.LayoutParams(-1,-2);lp.topMargin=dp(7);
        page.addView(v,lp);return v;
    }
    private TextView text(String s,int size){
        TextView v=new TextView(this);v.setText(s);v.setTextSize(size);v.setTextColor(0xffe6f4ee);
        if(size>=18){v.setTypeface(Typeface.DEFAULT_BOLD);v.setPadding(0,dp(9),0,0);}
        return add(v);
    }
    private Button button(String label,Runnable command){
        Button b=new Button(this);b.setText(label);b.setAllCaps(false);b.setTextColor(0xffa4efcf);
        b.setBackgroundTintList(android.content.res.ColorStateList.valueOf(0xff224337));
        b.setOnClickListener(v->{if(!busy)command.run();});return add(b);
    }
    private void group(String title,Runnable fill){
        LinearLayout outer=page,inner=new LinearLayout(this);
        inner.setOrientation(LinearLayout.VERTICAL);
        Button b=new Button(this);b.setText("＋  "+title);b.setAllCaps(false);add(b);
        b.setOnClickListener(v->{
            boolean open=inner.getVisibility()==View.GONE;
            inner.setVisibility(open?View.VISIBLE:View.GONE);b.setText((open?"－  ":"＋  ")+title);
        });
        add(inner);inner.setVisibility(View.GONE);page=inner;fill.run();page=outer;
    }
    private Spinner list(String... items){
        Spinner s=new Spinner(this);s.setMinimumHeight(dp(48));
        ArrayAdapter<String> a=new ArrayAdapter<>(this,android.R.layout.simple_spinner_item,items);
        a.setDropDownViewResource(android.R.layout.simple_spinner_dropdown_item);s.setAdapter(a);return add(s);
    }
    private EditText field(String hint,int lines){
        EditText v=new EditText(this);v.setHint(hint);v.setMinLines(lines);v.setMaxLines(Math.max(3,lines));
        v.setTextSize(15);v.setTextColor(Color.WHITE);v.setHintTextColor(0xffb7c8c0);return add(v);
    }
    private String asset(String name)throws IOException{
        return new String(NativeEngine.read(getAssets().open(name),4000000),StandardCharsets.UTF_8);
    }
    private void message(String s){runOnUiThread(()->Toast.makeText(this,s,Toast.LENGTH_LONG).show());}
    @Override public void onCreate(Bundle state){
        super.onCreate(state);
        scroll=new ScrollView(this);scroll.setBackgroundColor(0xff101916);
        page=new LinearLayout(this);page.setOrientation(LinearLayout.VERTICAL);
        page.setPadding(dp(18),dp(12),dp(18),dp(32));scroll.addView(page);setContentView(scroll);
        text("高级解包 · brax",24);
        text("离线处理，默认另存 ZIP。输入合计上限 160 MiB，大文件建议使用主界面。",14);
        button("选择文件（可多选）",()->pick(INPUT));
        button("选择本机文件夹",()->pick(TREE));
        source=text("未选择输入",15);
        text("游戏版本",18);
        List<String> labels=new ArrayList<>();labels.add("自动识别游戏版本");
        for(File f:OnlineRules.cached(new File(getFilesDir(),"BDS"))){
            String k=f.getName().replace(".zip","");labels.add("已下载 · "+k);keys.add("online:"+k);
        }
        for(String k:Schemas.VERSIONS){labels.add(k);keys.add(k);}
        labels.add("仅展开，不还原 MCB");version=list(labels.toArray(new String[0]));
        group("外部规则和自定义配置",()->{
            button("选择 Schema ZIP（优先）",()->pick(SCHEMA));ruleName=text("使用上方规则",14);
            button("取消外部规则",()->{schema=null;version.setEnabled(true);ruleName.setText("使用上方规则");reset();});
            button("导入 schema-config.json",()->pick(CONFIG));
            config=field("留空使用默认配置，支持 JSONPath 与旧版迁移",5);
            File prefs=new File(getFilesDir(),"advanced-config.json");
            if(prefs.isFile())try{config.setText(new String(NativeEngine.read(new FileInputStream(prefs),4000000),StandardCharsets.UTF_8));}catch(IOException e){message(e.toString());}
            button("载入默认模板",()->{try{config.setText(asset("schema-config.json"));}catch(IOException e){message(e.toString());}});
            button("恢复默认",()->{config.setText("");prefs.delete();});
        });
        text("输出方式",18);
        filter=list("全部资源","仅 MCB","MCB 和 JSON");
        conflict=list("重名时保留两个文件","保留已有文件","使用新文件");
        group("格式、报告和冲突选项",()->{
            try{
                for(String row:asset("options.tsv").trim().split("\n")){
                    String[] pair=row.split("\t");CheckBox box=new CheckBox(this);
                    box.setText(pair[1].trim());box.setTag(pair[0]);box.setMinHeight(dp(45));options.add(add(box));
                }
            }catch(IOException e){message(e.toString());}
            text("缩进宽度（0 至 10）",14);width=field("2",1);width.setInputType(android.text.InputType.TYPE_CLASS_NUMBER);width.setText("2");
            button("合并已有输出 ZIP",()->pick(PREVIOUS));priorName=text("新建输出",14);
            button("取消合并",()->{previous=null;priorName.setText("新建输出");reset();});
            extra=field("附加参数，如 --list-all --no-verbose",2);
            text("清空输出只作用于内存副本。选择文件夹并启用在输入副本内展开后，可确认写回。写回前请备份。",14);
        });
        go=button("开始解包",this::run);
        go.setTextColor(0xff0a3526);go.setBackgroundTintList(android.content.res.ColorStateList.valueOf(0xff99e4c2));
        save=button("保存 ZIP",()->pick(SAVE));
        apply=button("将更改写回已选目录",this::confirmChanges);
        report=text("",15);report.setTextIsSelectable(true);
        group("开源许可",()->{try{text(asset("brax-LICENSE.txt")+"\n"+asset("QuickJS-LICENSE.txt"),12);}catch(IOException e){message(e.toString());}});
        reset();
    }
    private void reset(){
        if(output!=null)output.delete();if(changes!=null)changes.delete();output=changes=null;
        save.setVisibility(View.GONE);apply.setVisibility(View.GONE);report.setText("");
    }
    private void pick(int kind){
        Intent i=new Intent(kind==TREE?Intent.ACTION_OPEN_DOCUMENT_TREE:kind==SAVE?Intent.ACTION_CREATE_DOCUMENT:Intent.ACTION_OPEN_DOCUMENT);
        if(kind!=TREE)i.addCategory(Intent.CATEGORY_OPENABLE).setType(kind==SAVE?"application/zip":"*/*");
        if(kind==INPUT)i.putExtra(Intent.EXTRA_ALLOW_MULTIPLE,true);
        if(kind==SAVE)i.putExtra(Intent.EXTRA_TITLE,"brax-output.zip");
        i.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
        if(kind==TREE||kind==SAVE)i.addFlags(Intent.FLAG_GRANT_WRITE_URI_PERMISSION);
        try{startActivityForResult(i,kind);}catch(RuntimeException e){message(e.toString());}
    }
    @Override protected void onActivityResult(int kind,int result,Intent data){
        super.onActivityResult(kind,result,data);
        if(result!=RESULT_OK||data==null||busy)return;
        List<Uri> list=new ArrayList<>();
        if(data.getClipData()!=null&&kind==INPUT){
            for(int i=0;i<data.getClipData().getItemCount();i++)list.add(data.getClipData().getItemAt(i).getUri());
        }else list.add(data.getData());
        for(Uri u:list)if(u==null||!"content".equals(u.getScheme()))return;
        if(list.isEmpty())return;
        Uri uri=list.get(0);
        if(kind==SAVE){if(output!=null)copy(uri);return;}
        reset();
        String name=DeviceFiles.name(getContentResolver(),uri,kind==TREE);
        switch(kind){
            case INPUT:folder=null;files.clear();files.addAll(list);source.setText(files.size()+" 个文件 · "+name);break;
            case TREE:folder=uri;files.clear();source.setText("目录 · "+name);break;
            case SCHEMA:schema=uri;version.setEnabled(false);ruleName.setText(name);break;
            case PREVIOUS:previous=uri;priorName.setText(name);break;
            case CONFIG:try{config.setText(new String(NativeEngine.read(DeviceFiles.open(getContentResolver(),uri),4000000),StandardCharsets.UTF_8));}
                catch(Exception e){message(e.toString());}break;
        }
    }
    private void run(){
        if(folder==null && files.isEmpty()){message("请选择输入文件或文件夹");return;}
        String n=width.getText().toString();
        if(!n.matches("([0-9]|10)")){width.setError("0 至 10");return;}
        int ix=version.getSelectedItemPosition();
        String key=ix==0?"auto":ix>keys.size()?"":keys.get(ix-1);
        String opts=new String[]{"","--mcb-only","--json-only"}[filter.getSelectedItemPosition()]+" --indent-size "+n;
        for(CheckBox box:options)if(box.isChecked())opts+=" "+box.getTag();
        String flags=opts+" "+extra.getText(),custom=config.getText().toString();
        String policy=new String[]{"coexist","keep","overwrite"}[conflict.getSelectedItemPosition()];
        reset();busy=true;go.setEnabled(false);report.setText("正在解包…");
        new Thread(null,()->{
            File full=null,delta=null;
            try{
                QuickJSLoader.init();
                try(NativeEngine js=new NativeEngine()){
                    if(schema!=null)js.add(1,DeviceFiles.open(getContentResolver(),schema),64<<20);
                    if(previous!=null)js.add(2,DeviceFiles.open(getContentResolver(),previous),160<<20);
                    List<Batch.Item> items=new ArrayList<>();
                    if(folder!=null)items=DeviceFiles.list(getContentResolver(),folder,null,()->{});
                    else for(Uri u:files)items.add(new Batch.Item(DeviceFiles.name(getContentResolver(),u,false),()->DeviceFiles.open(getContentResolver(),u)));
                    JSONArray names=new JSONArray();
                    int budget=160<<20;
                    for(Batch.Item item:items){
                        if(item.open==null)continue;
                        if(names.length()>=40000)throw new IOException("文件过多");
                        budget-=js.add(3+names.length(),item.open.open(),budget);
                        names.put(Batch.safePath(item.path));
                    }
                    budget=64<<20;
                    for(int i=0;i<keys.size();i++){
                        String k=keys.get(i);
                        if(schema!=null||(!key.equals("auto")&&!key.equals(k)))continue;
                        InputStream pack=k.startsWith("online:")?new FileInputStream(new File(getFilesDir(),"BDS/"+k.substring(7)+".zip")):getAssets().open("rules/"+k+".gz");
                        budget-=js.add(3+names.length()+i,pack,budget);
                    }
                    JSONObject meta=new JSONObject().put("names",names).put("folder",folder!=null).put("versions",new JSONArray(keys))
                        .put("key",key).put("flags",flags).put("conflict",policy).put("custom",custom);
                    String text=js.run(asset("brax.js"),meta.toString());
                    full=js.save(getCacheDir(),"archive");delta=js.save(getCacheDir(),"modified");
                    if(full!=null)try(FileOutputStream prefs=openFileOutput("advanced-config.json",MODE_PRIVATE)){prefs.write(custom.getBytes(StandardCharsets.UTF_8));}
                    finishRun(text,full,delta);
                }
            }catch(Exception|LinkageError|OutOfMemoryError e){
                if(full!=null)full.delete();if(delta!=null)delta.delete();finishRun("处理失败　"+e,null,null);
            }
        },"brax-native",4<<20).start();
    }
    private void finishRun(String text,File full,File delta){
        runOnUiThread(()->{
            if(isDestroyed()){if(full!=null)full.delete();if(delta!=null)delta.delete();return;}
            busy=false;go.setEnabled(true);output=full;changes=delta;
            save.setVisibility(full==null?View.GONE:View.VISIBLE);
            apply.setVisibility(delta==null||folder==null?View.GONE:View.VISIBLE);
            report.setText(text);scroll.post(()->scroll.smoothScrollTo(0,Math.max(0,go.getTop()-dp(18))));
        });
    }
    private void copy(Uri uri){
        busy=true;
        File saved=output;
        new Thread(()->{
            try(InputStream in=new FileInputStream(saved);OutputStream out=getContentResolver().openOutputStream(uri,"wt")){
                if(out==null)throw new IOException("无法保存 ZIP");
                byte[] buf=new byte[65536];for(int n;(n=in.read(buf))!=-1;)out.write(buf,0,n);
                out.flush();
                message("已保存 "+DeviceFiles.name(getContentResolver(),uri,false));
            }catch(Exception e){message(e.toString());}
            finally{runOnUiThread(()->busy=false);}
        },"save-zip").start();
    }
    private void confirmChanges(){
        try(ZipFile zip=new ZipFile(changes)){
            new AlertDialog.Builder(this).setTitle("确认写回已选目录")
                .setMessage(DeviceFiles.name(getContentResolver(),folder,true)+"\n将写入 "+zip.size()+" 个文件，可能覆盖同名内容。请确认已有备份。")
                .setNegativeButton(android.R.string.cancel,null)
                .setPositiveButton(android.R.string.ok,(d,i)->{busy=true;apply.setVisibility(View.GONE);writeTree(folder,changes);}).show();
        }catch(Exception e){message(e.toString());}
    }
    @Override protected void onDestroy(){reset();super.onDestroy();}
    private Uri child(Uri parent,String name,boolean folder) throws IOException {
        Uri children=DocumentsContract.buildChildDocumentsUriUsingTree(parent,DocumentsContract.getDocumentId(parent));
        try(Cursor c=getContentResolver().query(children,new String[]{Document.COLUMN_DISPLAY_NAME,Document.COLUMN_DOCUMENT_ID,Document.COLUMN_MIME_TYPE},null,null,null)){
            if(c==null)throw new IOException(name);
            while(c.moveToNext())if(name.equals(c.getString(0))){
                if(folder!=Document.MIME_TYPE_DIR.equals(c.getString(2)))throw new IOException("Path conflict: "+name);
                return DocumentsContract.buildDocumentUriUsingTree(parent,c.getString(1));
            }
        }
        Uri created=DocumentsContract.createDocument(getContentResolver(),parent,folder?Document.MIME_TYPE_DIR:"application/octet-stream",name);
        if(created==null)throw new IOException(name);
        return created;
    }
    private void writeTree(Uri tree,File archive){
        new Thread(()->{
            int count=0;
            try(ZipFile zip=new ZipFile(archive)){
                Uri root=DocumentsContract.buildDocumentUriUsingTree(tree,DocumentsContract.getTreeDocumentId(tree));
                byte[] buf=new byte[65536];
                for(Batch.Item item:Batch.zipItems(zip,false,()->{})){
                    if(item.open==null||Batch.isArchive(item.path))continue;
                    String[] path=Batch.safePath(item.path).split("/");
                    Uri dir=root;
                    for(int i=0;i<path.length-1;i++)dir=child(dir,path[i],true);
                    Uri doc=child(dir,path[path.length-1],false);
                    try(InputStream in=item.open.open();OutputStream out=getContentResolver().openOutputStream(doc,"wt")){
                        if(out==null)throw new IOException(item.path);
                        for(int n;(n=in.read(buf))!=-1;)out.write(buf,0,n);
                    }
                    count++;
                }
                message("已写回 "+count+" 个文件，请重新选择目录刷新。");
            }catch(Exception e){message("写回中断，已写入 "+count+" 个文件。"+e);}
            finally{archive.delete();runOnUiThread(()->busy=false);}
        },"brax-write").start();
    }
}
