package org.bedrockarchive.mobile;

import android.app.Activity;
import android.content.ActivityNotFoundException;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.content.res.ColorStateList;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.provider.DocumentsContract;
import android.text.SpannableString;
import android.text.Spanned;
import android.text.method.LinkMovementMethod;
import android.text.style.URLSpan;
import android.view.Gravity;
import android.view.View;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.ProgressBar;
import android.widget.ScrollView;
import android.widget.Switch;
import android.widget.TextView;
import android.widget.Toast;

import java.util.Locale;

public final class MainActivity extends Activity {
    private static final int SCHEMA_ZIP=5, SCHEMA_FOLDER=6, EXPORT_RULES=7, RULE_NAME=8, IMPORT_ONLINE=9;
    private android.widget.Spinner guidePicker;
    private String pendingRules, pendingOnline, onlineGuess;
    private android.app.AlertDialog guideDialog;
    private Button schemaButton;
    private TextView schemaInfo, schemaHint;
    private Catalog catalog = new Catalog();

    // Retain selection across theme and orientation changes, without keeping an Activity.
    private static final class Catalog {
        volatile boolean busy;
        volatile Schemas current;
        volatile String label;
        volatile String error;
        volatile String onlineMessage;
        final java.util.LinkedHashMap<Uri,String> recent = new java.util.LinkedHashMap<>();
    }

    private static final int PICK_FOLDER = 1;
    private static final int PICK_ZIP = 2;
    private static final int SAVE_ZIP = 3;
    private static final int PICK_APK = 4;
    private static final String UPSTREAM_URL = "https://github.com/bedrock-crustaceans/brarchive";

    private Strings strings;
    private int background;
    private int panelColor;
    private int border;
    private int textColor;
    private int muted;
    private int accent;
    private int onAccent;
    private boolean light;

    private final Handler handler = new Handler(Looper.getMainLooper());
    private final Runnable refresh = this::render;
    private Uri source;
    private int sourceRequest;
    private String sourceName;
    private Job job;
    private Job.State displayedState;
    private Button folderButton;
    private Button zipButton;
    private Button apkButton;
    private Button openFolderButton;
    private Button openZipButton;
    private Button cancelButton;
    private Switch pretty, restore, only, jsonOnly;
    private TextView status;
    private ProgressBar progress;

    @Override public void onCreate(Bundle saved) {
        super.onCreate(saved);
        strings = new Strings(this);
        light = getPreferences(MODE_PRIVATE).getBoolean("light", false);
        background = light ? 0xfff0f7f1 : 0xff101916;
        panelColor = light ? 0xffffffff : 0xff1a2a23;
        border = light ? 0xffa5baab : 0xff3d5549;
        textColor = light ? 0xff162a21 : 0xffedf6ef;
        muted = light ? 0xff4b6355 : 0xffb4c6bc;
        accent = light ? 0xff246841 : 0xff9ee3a8;
        onAccent = light ? Color.WHITE : background;
        getWindow().setStatusBarColor(background);
        getWindow().setNavigationBarColor(background);
        getWindow().getDecorView().setSystemUiVisibility(light
                ? View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR | View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR : 0);
        Object[] previous = (Object[])getLastNonConfigurationInstance();
        if (previous != null) {
            job = (Job)previous[0];
            catalog = (Catalog)previous[1];
        }
        if (saved != null) {
            source = saved.getParcelable("source");
            sourceRequest = saved.getInt("sourceRequest");
            sourceName = saved.getString("name");
            pendingRules=saved.getString("pendingRules");
            pendingOnline=saved.getString("pendingOnline");
        }
        createScreen(saved == null || saved.getBoolean("pretty", true));
        only.setChecked(saved != null && saved.getBoolean("only", false));
        jsonOnly.setChecked(saved != null && saved.getBoolean("jsonOnly", false));
        restore.setChecked(saved == null || saved.getBoolean("restore", true));
    }

    @Override protected void onStart() {
        super.onStart();
        render();
    }

    @Override protected void onStop() {
        handler.removeCallbacks(refresh);
        super.onStop();
    }

    @Override public Object onRetainNonConfigurationInstance() {
        return new Object[]{job, catalog};
    }

    @Override protected void onSaveInstanceState(Bundle output) {
        super.onSaveInstanceState(output);
        output.putParcelable("source", source);
        output.putInt("sourceRequest", sourceRequest);
        output.putString("name", sourceName);
        output.putString("pendingRules",pendingRules);
        output.putString("pendingOnline",pendingOnline);
        output.putBoolean("jsonOnly", jsonOnly.isChecked());
        output.putBoolean("only", only.isChecked());
        output.putBoolean("restore", restore.isChecked());
        output.putBoolean("pretty", pretty.isChecked());
    }

    @Override protected void onDestroy() {
        if (isFinishing() && job != null && !job.state.finished) job.cancel();
        if(versionDialog!=null) versionDialog.dismiss();
        super.onDestroy();
    }

    private void createScreen(boolean format) {
        ScrollView scroll = new ScrollView(this);
        scroll.setFillViewport(true);
        scroll.setBackgroundColor(background);
        LinearLayout page = column();
        page.setPadding(dp(24), dp(34), dp(24), dp(30));
        scroll.addView(page);
        setContentView(scroll);

        LinearLayout header = new LinearLayout(this);
        header.setGravity(Gravity.CENTER_VERTICAL);
        TextView title = label(strings.get("app_title"), 28, textColor);
        title.setTypeface(Typeface.DEFAULT, Typeface.BOLD);
        header.addView(title, new LinearLayout.LayoutParams(0, -2, 1));
        Button theme = button(light ? "☾" : "☀", false);
        theme.setTextSize(24);
        theme.setPadding(0, 0, 0, 0);
        theme.setMinWidth(0);
        theme.setContentDescription(light ? strings.get("dark_mode") : strings.get("light_mode"));
        theme.setOnClickListener(view -> {
            getPreferences(MODE_PRIVATE).edit().putBoolean("light", !light).apply();
            recreate();
        });
        header.addView(theme, new LinearLayout.LayoutParams(dp(52), dp(52)));
        add(page, header, 0);
        add(page, label(strings.get("android_intro"), 16, muted), 10);

        LinearLayout rules = panel();
        add(page, rules, 16);
        TextView ruleTitle = label(strings.get("schema_title"), 19, accent);
        ruleTitle.setTypeface(Typeface.DEFAULT, Typeface.BOLD);
        add(rules, ruleTitle, 0);
        schemaInfo = label("", 15, textColor);
        add(rules, schemaInfo, 6);
        schemaHint = label("", 14, muted);
        add(rules, schemaHint, 4);
        LinearLayout actions = new LinearLayout(this);
        actions.setGravity(Gravity.CENTER_VERTICAL);
        schemaButton = button(strings.get("schema"), false);
        schemaButton.setOnClickListener(v -> manageSchemas());
        actions.addView(schemaButton,new LinearLayout.LayoutParams(0,-2,1.5f));
        TextView guide = label(strings.get("manual"), 15, accent);
        guide.setMinHeight(dp(48));
        guide.setGravity(Gravity.CENTER);
        guide.setPaintFlags(guide.getPaintFlags() | android.graphics.Paint.UNDERLINE_TEXT_FLAG);
        guide.setOnClickListener(v -> showDocument(strings.get("manual"),null));
        actions.addView(guide,new LinearLayout.LayoutParams(0,-2,1f));
        add(rules,actions,10);
        Button advanced = button(strings.get("advanced"), false);
        advanced.setOnClickListener(v -> startActivity(new Intent(this, AdvancedActivity.class)));
        add(rules,advanced,8);

        LinearLayout choices = panel();
        add(page, choices, 16);
        TextView heading = label(strings.get("choose_source"), 21, textColor);
        heading.setTypeface(Typeface.DEFAULT, Typeface.BOLD);
        add(choices, heading, 0);
        folderButton = button(strings.get("choose_folder"), true);
        folderButton.setOnClickListener(view -> pick(PICK_FOLDER));
        add(choices, folderButton, 16);
        zipButton = button(strings.get("choose_zip"), false);
        zipButton.setOnClickListener(view -> pick(PICK_ZIP));
        add(choices, zipButton, 10);
        apkButton = button(strings.get("extract_apk"), false);
        apkButton.setOnClickListener(view -> pick(PICK_APK));
        add(choices, apkButton, 10);
        openFolderButton = button(strings.get("open_selected_folder"), false);
        openFolderButton.setVisibility(sourceRequest == PICK_FOLDER && source != null && DocumentsContract.isTreeUri(source)
                ? View.VISIBLE : View.GONE);
        openFolderButton.setOnClickListener(view -> openSelectedFolder());
        add(choices, openFolderButton, 10);
        restore = new Switch(this);
        restore.setText(strings.get("restore_mcb"));
        restore.setOnCheckedChangeListener((v,checked) -> updateHint());
        restore.setTextSize(16);
        restore.setTextColor(textColor);
        restore.setMinHeight(dp(48));
        add(choices, restore, 14);
        pretty = new Switch(this);
        pretty.setText(strings.get("format_json"));
        pretty.setTextSize(16);
        pretty.setTextColor(textColor);
        pretty.setChecked(format);
        pretty.setGravity(Gravity.CENTER_VERTICAL);
        pretty.setMinHeight(dp(48));
        pretty.setThumbTintList(new ColorStateList(
                new int[][]{new int[]{android.R.attr.state_checked}, new int[]{}},
                new int[]{accent, muted}));
        restore.setThumbTintList(pretty.getThumbTintList());
        add(choices, pretty, 0);
        only = new Switch(this);
        only.setText(strings.get("only_mcb"));
        only.setTextColor(textColor);
        only.setTextSize(16);
        only.setMinHeight(dp(48));
        only.setThumbTintList(pretty.getThumbTintList());
        add(choices, only, 0);
        jsonOnly = new Switch(this);
        jsonOnly.setText(strings.get("json_only"));
        jsonOnly.setTextColor(textColor);
        jsonOnly.setTextSize(16);
        jsonOnly.setMinHeight(dp(48));
        jsonOnly.setThumbTintList(pretty.getThumbTintList());
        only.setOnCheckedChangeListener((v, checked) -> { if (checked) jsonOnly.setChecked(false); });
        jsonOnly.setOnCheckedChangeListener((v, checked) -> { if (checked) only.setChecked(false); });
        add(choices, jsonOnly, 0);
        add(choices, label(strings.get("format_note"), 14, muted), 0);

        LinearLayout details = panel();
        add(page, details, 16);
        status = label(strings.get("android_ready"), 15, textColor);
        status.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        add(details, status, 0);
        progress = new ProgressBar(this, null, android.R.attr.progressBarStyleHorizontal);
        progress.setProgressTintList(ColorStateList.valueOf(accent));
        progress.setIndeterminateTintList(ColorStateList.valueOf(accent));
        add(details, progress, 12);
        progress.setVisibility(View.GONE);
        cancelButton = button(strings.get("cancel"), false);
        cancelButton.setOnClickListener(view -> {
            if (job != null) job.cancel();
            render();
        });
        add(details, cancelButton, 12);
        cancelButton.setVisibility(View.GONE);
        openZipButton = button(strings.get("open_output_zip"), false);
        openZipButton.setVisibility(View.GONE);
        openZipButton.setOnClickListener(view -> {
            if (!openWith(job.completedOutput(), "application/zip")) {
                Toast.makeText(this, strings.get("no_zip_app"), Toast.LENGTH_LONG).show();
            }
        });
        add(details, openZipButton, 12);

        TextView version = label(apkVersion(), 14, muted);
        add(page, version, 22);
        String project = strings.get("project");
        String tagLabel = strings.get("upstream", Archive.UPSTREAM_TAG);
        SpannableString upstream = new SpannableString(project + " · " + tagLabel);
        upstream.setSpan(new URLSpan(UPSTREAM_URL), 0, project.length(), Spanned.SPAN_EXCLUSIVE_EXCLUSIVE);
        upstream.setSpan(new URLSpan(UPSTREAM_URL + "/tree/" + Archive.UPSTREAM_TAG),
                upstream.length() - tagLabel.length(), upstream.length(), Spanned.SPAN_EXCLUSIVE_EXCLUSIVE);
        TextView projectLink = label("", 14, muted);
        projectLink.setText(upstream);
        projectLink.setLinkTextColor(accent);
        projectLink.setMovementMethod(LinkMovementMethod.getInstance());
        projectLink.setGravity(Gravity.CENTER_VERTICAL);
        projectLink.setMinHeight(dp(48));
        add(page, projectLink, 0);
        Button references = button(strings.get("references"), false);
        references.setOnClickListener(v -> showReferences());
        add(page, references, 8);
        add(page, actionLink(strings.get("clear_web_cache"),()->{
            new android.app.AlertDialog.Builder(this).setTitle(strings.get("clear_web_cache"))
                .setMessage(strings.get("cache_confirm")).setNegativeButton(android.R.string.cancel,null)
                .setPositiveButton(android.R.string.ok,(dialog,which)->{
                    try{
                        // This application no longer initializes WebView. Clear only its old HTTP cache.
                        java.nio.file.Path legacy=getCacheDir().toPath().resolve("org.chromium.android_webview");
                        if(java.nio.file.Files.isDirectory(legacy,java.nio.file.LinkOption.NOFOLLOW_LINKS)){
                            try(java.util.stream.Stream<java.nio.file.Path> paths=java.nio.file.Files.walk(legacy)){
                                java.nio.file.Path[] entries=paths.sorted(java.util.Comparator.reverseOrder()).toArray(java.nio.file.Path[]::new);
                                for(java.nio.file.Path item:entries)java.nio.file.Files.deleteIfExists(item);
                            }
                        }
                        Toast.makeText(this,strings.get("cache_done"),Toast.LENGTH_LONG).show();
                    }catch(Exception error){Toast.makeText(this,error.toString(),Toast.LENGTH_LONG).show();}
                }).show();
        }),4);
    }

    private void updateHint() {
        schemaHint.setText(strings.get(!restore.isChecked() ? "schema_off" :
                catalog.current==null ? "auto_hint" : catalog.current.bundled ? "schema_hint" : "schema_note"));
    }

    private void browse(String url) {
        try { startActivity(new Intent(Intent.ACTION_VIEW,Uri.parse(url))); }
        catch (ActivityNotFoundException | SecurityException e) {
            TextView address=label(url,15,textColor);
            address.setTextIsSelectable(true);
            LinearLayout content=column();add(content,address,8);
            showSheet(strings.get("copy_target"),content);
        }
    }

    private TextView actionLink(String name, Runnable action) {
        TextView link = label(name,15,accent);
        link.setMinHeight(dp(48));
        link.setGravity(Gravity.CENTER_VERTICAL);
        link.setPaintFlags(link.getPaintFlags() | android.graphics.Paint.UNDERLINE_TEXT_FLAG);
        link.setOnClickListener(v -> action.run());
        return link;
    }

    private android.app.AlertDialog showSheet(String title, LinearLayout content) {
        ScrollView scroll = new ScrollView(this);
        scroll.setBackgroundColor(panelColor);
        content.setPadding(dp(20),dp(12),dp(20),dp(16));
        scroll.addView(content);
        return new android.app.AlertDialog.Builder(this).setTitle(title).setView(scroll)
                .setPositiveButton(android.R.string.ok,null).show();
    }

    private java.io.File ruleDir(){return new java.io.File(getFilesDir(),"BDS");}

    private void askOnline(String suggested){
        if(catalog.busy || (job!=null&&!job.state.finished))return;
        LinearLayout form=column();
        form.setPadding(dp(20),dp(10),dp(20),dp(12));
        form.setBackgroundColor(panelColor);
        add(form,label(strings.get("online_prompt"),15,textColor),2);
        add(form,label(strings.get("online_examples"),14,textColor),4);
        android.widget.EditText input=new android.widget.EditText(this);
        input.setSingleLine(true);
        input.setTextColor(textColor);
        input.setHintTextColor(muted);
        input.setHint("26.51 / 27.10");
        if(suggested!=null)input.setText(suggested.replace("-preview",""));
        add(form,input,8);
        android.widget.CheckBox preview=new android.widget.CheckBox(this);
        preview.setText(strings.get("online_preview"));
        preview.setTextColor(textColor);
        preview.setChecked(suggested!=null&&suggested.endsWith("-preview"));
        add(form,preview,6);
        Button go=button(strings.get("online_open"),true);
        add(form,go,10);
        add(form,label(strings.get("online_steps"),14,textColor),8);
        Button pickZip=button(strings.get("online_import"),false);
        add(form,pickZip,8);
        TextView note=label("",14,accent);
        note.setTextIsSelectable(true);
        add(form,note,4);
        ScrollView scroll=new ScrollView(this);
        scroll.addView(form);
        android.app.AlertDialog dialog=new android.app.AlertDialog.Builder(this).setTitle(strings.get("online"))
            .setView(scroll).setNegativeButton(android.R.string.cancel,null).show();
        go.setOnClickListener(v->{
            String version=input.getText().toString();
            if(Schemas.group(version)==null){input.setError(strings.get("online_bad"));return;}
            boolean test=preview.isChecked();
            go.setEnabled(false);pickZip.setEnabled(false);input.setEnabled(false);preview.setEnabled(false);
            note.setText(strings.get("online_busy"));
            new Thread(()->{
                String page=null,error=null;
                try{page=OnlineRules.page(version,test);}
                catch(OnlineRules.Mismatch ex){error=strings.get("online_missing",ex.expected,ex.actual);}
                catch(Exception ex){error=ex.toString();}
                String target=page,message=error;
                runOnUiThread(()->{
                    if(!dialog.isShowing()||isFinishing()||isDestroyed())return;
                    go.setEnabled(true);pickZip.setEnabled(true);input.setEnabled(true);preview.setEnabled(true);
                    note.setText(target==null?message:target);
                    if(target!=null&&dialog.getWindow().getDecorView().hasWindowFocus())browse(target);
                });
            },"rule-page").start();
        });
        pickZip.setOnClickListener(v->{
            String group=Schemas.group(input.getText().toString());
            if(group==null){input.setError(strings.get("online_bad"));return;}
            pendingOnline=group+(preview.isChecked()?"-preview":"");
            dialog.dismiss();
            if(guideDialog!=null)guideDialog.dismiss();
            pick(IMPORT_ONLINE);
        });
    }

    private void loadSaved(java.io.File saved){
        Catalog state=catalog;
        state.busy=true;
        render();
        new Thread(()->{
            try {
                Schemas db=Schemas.zip(saved);
                state.label=strings.get("active_schema",db.version,db.count,saved.getName());
                state.current=db;
                state.onlineMessage=strings.get("online_saved")+" · "+state.label;
            }catch(Exception ex){state.error=ex.toString();}
            finally{state.busy=false;}
        },"saved-rules").start();
    }

    private void addRulePicker(LinearLayout content) {
        try {
            java.util.List<BdsRules> options=BdsRules.read(getAssets().open("bds.tsv"));
            String key=sourceName==null?null:Schemas.detect(sourceName,java.util.Collections.emptyList(),true);
            onlineGuess=key;
            android.widget.Spinner picker=new android.widget.Spinner(this);
            java.util.List<String> labels=new java.util.ArrayList<>();
            labels.add(strings.get("rules_pick"));
            int initial=0;
            for(BdsRules item:options){
                labels.add(item.toString());
                if(key!=null?item.key.equals(key):sourceName==null&&catalog.current!=null&&item.build.equals(catalog.current.version))
                    initial=labels.size()-1;
            }
            android.widget.ArrayAdapter<String> adapter=new android.widget.ArrayAdapter<String>(this,android.R.layout.simple_spinner_item,labels){
                @Override public View getView(int pos,View recycled,android.view.ViewGroup parent){
                    TextView text=(TextView)super.getView(pos,recycled,parent);
                    text.setTextColor(textColor);text.setMinHeight(dp(48));return text;
                }
            };
            adapter.setDropDownViewResource(android.R.layout.simple_spinner_dropdown_item);
            picker.setAdapter(adapter);
            picker.setBackgroundColor(border);
            guidePicker=picker;
            add(content,actionLink(strings.get("rules_detect"),()->pick(RULE_NAME)),2);
            add(content,picker,4);
            Button online=button(strings.get("online"),true);
            online.setEnabled(!catalog.busy&&(job==null||job.state.finished));
            online.setOnClickListener(v->{
                int selected=picker.getSelectedItemPosition();
                askOnline(selected>0?options.get(selected-1).key:onlineGuess);
            });
            add(content,online,8);
            Button use=button(strings.get("rules_use"),false);
            Button save=button(strings.get("rules_save"),false);
            Button download=button(strings.get("rules_download"),false);
            TextView note=label("",14,muted);
            add(content,use,8);add(content,save,6);add(content,download,6);add(content,note,4);
            picker.setOnItemSelectedListener(new android.widget.AdapterView.OnItemSelectedListener(){
                public void onNothingSelected(android.widget.AdapterView<?> parent){}
                public void onItemSelected(android.widget.AdapterView<?> parent,View view,int i,long id){
                    BdsRules item=i==0?null:options.get(i-1);
                    use.setEnabled(item!=null&&!catalog.busy&&(job==null||job.state.finished));
                    save.setEnabled(item!=null);
                    download.setEnabled(item!=null&&item.url!=null);
                    download.setVisibility(item!=null&&item.url==null?View.GONE:View.VISIBLE);
                    note.setText(item==null?"":"BDS  "+item.build+"  ·  bds-docs-"+item.url.substring(item.url.lastIndexOf('/')+1).substring(0,8)+"…zip");
                    use.setOnClickListener(v->{
                        guideDialog.dismiss();
                        restore.setChecked(true);
                        importSchemas(null,false,item.key);
                    });
                    save.setOnClickListener(v->{
                        pendingRules=item.key;
                        try{
                            startActivityForResult(new Intent(Intent.ACTION_CREATE_DOCUMENT)
                                .addCategory(Intent.CATEGORY_OPENABLE).setType("application/zip")
                                .putExtra(Intent.EXTRA_TITLE,item.fileName()),EXPORT_RULES);
                        }catch(RuntimeException error){Toast.makeText(MainActivity.this,strings.get("save_failed"),Toast.LENGTH_LONG).show();}
                    });
                    download.setOnClickListener(v->browse(item.url));
                }
            });
            picker.setSelection(initial);
        }catch(java.io.IOException e){add(content,label(e.getMessage(),14,muted),4);}
    }

    private void exportRules(Uri destination,String key){
        new Thread(()->{
            try{
                for(BdsRules item:BdsRules.read(getAssets().open("bds.tsv"))){
                    if(!item.key.equals(key))continue;
                    try(java.io.InputStream pack=getAssets().open("rules/"+key+".gz");
                        java.io.OutputStream out=getContentResolver().openOutputStream(destination,"wt")){
                        if(out==null)throw new java.io.IOException(strings.get("save_failed"));
                        item.export(pack,out);
                    }
                    runOnUiThread(()->Toast.makeText(this,strings.get("saved",item.fileName()),Toast.LENGTH_LONG).show());
                    return;
                }
                throw new java.io.IOException(strings.get("save_failed"));
            }catch(Exception e){
                runOnUiThread(()->Toast.makeText(this,strings.get("save_failed")+" "+e.getMessage(),Toast.LENGTH_LONG).show());
            }
        },"export-rules").start();
    }

    private void showDocument(String title, String asset) {
        LinearLayout content = column();
        if (asset == null) {
            for(int i=1;i<=4;i++) {
                TextView heading = label(i+"   "+strings.get("guide"+i),17,accent);
                heading.setTypeface(Typeface.DEFAULT,Typeface.BOLD);
                add(content,heading,i==1?0:16);
                add(content,label(strings.get("guide"+i+"_text"),15,textColor),6);
                if(i==3) addRulePicker(content);
            }
        } else {
            try(java.io.BufferedReader reader=new java.io.BufferedReader(new java.io.InputStreamReader(
                    getAssets().open(asset),java.nio.charset.StandardCharsets.UTF_8))) {
                StringBuilder body=new StringBuilder();
                for(String line;(line=reader.readLine())!=null;) body.append(line).append('\n');
                TextView license=label(body.toString(),14,textColor);
                license.setTextIsSelectable(true);
                add(content,license,0);
            } catch(java.io.IOException e) {
                Toast.makeText(this,e.getMessage(),Toast.LENGTH_LONG).show();
                return;
            }
        }
        android.app.AlertDialog dialog=showSheet(title,content);
        if(asset==null)guideDialog=dialog;
    }

    private void showReferences() {
        LinearLayout content=column();
        String[][] projects={
            {"bedrock-crustaceans/brarchive",Archive.UPSTREAM_TAG,"Apache-2.0","brarchive-Apache.txt"},
            {"LPaicen/brarchive-extractor","v0.2.5","MIT","brarchive-extractor-MIT.txt"},
            {"wisebreeze/brarchive-flutter","v2.1.0+12","Apache-2.0","flutter-Apache.txt"}
        };
        for(String[] p:projects) {
            LinearLayout row=new LinearLayout(this);
            row.setGravity(Gravity.CENTER_VERTICAL);
            LinearLayout project=column();
            add(project,actionLink(p[0],()->browse("https://github.com/"+p[0])),0);
            add(project,label(p[1],13,muted),0);
            row.addView(project,new LinearLayout.LayoutParams(0,-2,1f));
            TextView license=actionLink(p[2],()->showDocument(p[0]+" · "+p[2],p[3]));
            license.setPadding(dp(10),0,0,0);
            row.addView(license);
            add(content,row,10);
        }
        showSheet(strings.get("references"),content);
    }

    private static boolean isSingle(String name) {
        return Mcb.isFile(name) || Batch.isArchive(name) || name.toLowerCase(Locale.ROOT).endsWith(".json");
    }

    private String apkVersion() {
        try {
            return strings.get("apk_version", "v" + getPackageManager().getPackageInfo(getPackageName(), 0).versionName);
        } catch (PackageManager.NameNotFoundException error) {
            return strings.get("apk_version_unknown");
        }
    }

    private void openSelectedFolder() {
        Uri folder = DocumentsContract.buildDocumentUriUsingTree(
                source, DocumentsContract.getTreeDocumentId(source));
        if (openWith(folder, DocumentsContract.Document.MIME_TYPE_DIR)) return;
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            Intent picker = new Intent(Intent.ACTION_OPEN_DOCUMENT_TREE)
                    .putExtra(DocumentsContract.EXTRA_INITIAL_URI, folder);
            try {
                startActivity(picker);
                return;
            } catch (ActivityNotFoundException | SecurityException ignored) {
                // Some devices provide no document picker.
            }
        }
        Toast.makeText(this, strings.get("no_folder_app"), Toast.LENGTH_LONG).show();
    }

    private boolean openWith(Uri uri, String mimeType) {
        Intent view = new Intent(Intent.ACTION_VIEW)
                .setDataAndType(uri, mimeType)
                .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
        if (view.resolveActivity(getPackageManager()) != null) {
            try {
                startActivity(Intent.createChooser(view, strings.get("open_with")));
                return true;
            } catch (ActivityNotFoundException | SecurityException ignored) {
                // A compatible handler may have disappeared or rejected the document.
            }
        }
        return false;
    }

    private void manageSchemas() {
        java.util.List<String> labels = new java.util.ArrayList<>();
        labels.add(strings.get("online")+"…");
        labels.add(strings.get("builtin"));
        labels.add(strings.get("schema_zip"));
        labels.add(strings.get("schema_dir"));
        java.io.File[] downloaded=OnlineRules.cached(ruleDir());
        for(java.io.File file:downloaded)labels.add(strings.get("online_saved")+" · "+file.getName());
        int builtinsIndex=labels.size();
        java.util.Collections.addAll(labels,Schemas.VERSIONS);
        int historyIndex=labels.size();
        labels.addAll(catalog.recent.values());
        Uri[] history = catalog.recent.keySet().toArray(new Uri[0]);
        new android.app.AlertDialog.Builder(this).setTitle(strings.get("schema"))
            .setItems(labels.toArray(new String[0]), (dialog,i) -> {
                if(i==0)askOnline(sourceName==null?null:Schemas.detect(sourceName,java.util.Collections.emptyList(),true));
                else if(i==1){catalog.current=null;catalog.label=null;render();}
                else if(i==2)pick(SCHEMA_ZIP);
                else if(i==3)pick(SCHEMA_FOLDER);
                else if(i<builtinsIndex)loadSaved(downloaded[i-4]);
                else if(i<historyIndex)importSchemas(null,false,Schemas.VERSIONS[i-builtinsIndex]);
                else {
                    Uri uri = history[i-historyIndex];
                    importSchemas(uri, DocumentsContract.isTreeUri(uri));
                }
            }).setNegativeButton(android.R.string.cancel,null).show();
    }

    private void importSchemas(Uri uri, boolean folder) {
        importSchemas(uri, folder, null);
    }

    private void importSchemas(Uri uri, boolean folder, String version) {
        importSchemas(uri,folder,version,null);
    }

    private void importSchemas(Uri uri,boolean folder,String version,String onlineKey){
        Catalog state=catalog;
        state.busy=true;
        render();
        android.content.ContentResolver resolver=getContentResolver();
        java.io.File cache=getCacheDir();
        new Thread(() -> {
            try {
                if (version != null) {
                    Schemas db = Schemas.builtin(getAssets().open("rules/" + version + ".gz"));
                    state.label = strings.get("active_schema", db.version, db.count, version);
                    state.current = db;
                    return;
                }
                String name=DeviceFiles.name(resolver,uri,folder);
                Schemas db;
                if(folder) {
                    db=Schemas.load(DeviceFiles.list(resolver,uri,null,()->{}));
                } else {
                    java.io.File zip=java.io.File.createTempFile("schemas-", ".zip", cache);
                    try {
                        try(java.io.InputStream in=DeviceFiles.open(resolver,uri);
                            java.io.OutputStream out=new java.io.FileOutputStream(zip)) {
                            byte[] buffer=new byte[32768];
                            int total=0;
                            for(int n;(n=in.read(buffer))!=-1;) {
                                if((total+=n)>64*1024*1024) throw new java.io.IOException("Schema ZIP > 64 MiB");
                                out.write(buffer,0,n);
                            }
                        }
                        db=onlineKey==null?Schemas.zip(zip):OnlineRules.install(zip,ruleDir(),onlineKey);
                    } finally { zip.delete(); }
                }
                state.label=strings.get("active_schema",db.version,db.count,name);
                if(onlineKey==null)state.recent.put(uri,state.label);
                else state.onlineMessage=state.label;
                state.current=db;
            } catch(java.io.IOException | RuntimeException e) {
                state.error=e.toString();
            } finally { state.busy=false; }
        },"import-schemas").start();
    }

    private void pick(int request) {
        boolean folder = request == PICK_FOLDER || request == SCHEMA_FOLDER;
        Intent selector = new Intent(folder ? Intent.ACTION_OPEN_DOCUMENT_TREE : Intent.ACTION_OPEN_DOCUMENT);
        selector.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
        if (!folder) {
            selector.addCategory(Intent.CATEGORY_OPENABLE);
            // Providers sometimes label ZIPs and APKs as application/octet-stream.
            selector.setType("*/*");
        }
        try {
            startActivityForResult(selector, request);
        } catch (RuntimeException error) {
            status.setText(strings.get("picker_failed"));
        }
    }

    @Override protected void onActivityResult(int request, int result, Intent data) {
        super.onActivityResult(request, result, data);
        if(request==IMPORT_ONLINE){
            String key=pendingOnline; pendingOnline=null;
            if(key!=null&&result==RESULT_OK&&data!=null&&data.getData()!=null)importSchemas(data.getData(),false,null,key);
            return;
        }
        if (result != RESULT_OK || data == null || data.getData() == null) return;
        if(request==RULE_NAME){
            String name=DeviceFiles.name(getContentResolver(),data.getData(),false);
            String key=Schemas.detect(name,java.util.Collections.emptyList(),true);
            if(guideDialog==null||!guideDialog.isShowing())showDocument(strings.get("manual"),null);
            onlineGuess=key;
            if(guidePicker!=null)guidePicker.setSelection(1+java.util.Arrays.asList(Schemas.VERSIONS).indexOf(key));
            Toast.makeText(this,name+" · "+(key==null?strings.get("choose_version"):key),Toast.LENGTH_LONG).show();
            return;
        }
        if(request==EXPORT_RULES){
            exportRules(data.getData(),pendingRules);
            pendingRules=null;
            return;
        }
        if (request == SCHEMA_FOLDER || request == SCHEMA_ZIP) {
            importSchemas(data.getData(), request == SCHEMA_FOLDER);
            return;
        }
        if (request == PICK_FOLDER || request == PICK_ZIP || request == PICK_APK) {
            source = data.getData();
            sourceRequest = request;
            boolean fromFolder = request == PICK_FOLDER;
            openFolderButton.setVisibility(fromFolder && DocumentsContract.isTreeUri(source)
                    ? View.VISIBLE : View.GONE);
            sourceName = DeviceFiles.name(getContentResolver(), source, fromFolder);
            String stem = sourceName;
            int dot = stem.lastIndexOf('.');
            if (!fromFolder && dot > 0) {
                stem = stem.substring(0, dot);
            }
            Intent save = new Intent(Intent.ACTION_CREATE_DOCUMENT)
                    .addCategory(Intent.CATEGORY_OPENABLE)
                    .setType("application/zip")
                    .putExtra(Intent.EXTRA_TITLE, stem + (request == PICK_APK ? "-packs.zip" : "-unpacked.zip"))
                    .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION | Intent.FLAG_GRANT_WRITE_URI_PERMISSION);
            try {
                startActivityForResult(save, SAVE_ZIP);
            } catch (RuntimeException error) {
                status.setText(strings.get("save_failed"));
            }
        } else if (request == SAVE_ZIP && source != null) {
            Uri destination = data.getData();
            if (DeviceFiles.sameDocument(source, destination)) {
                status.setText(strings.get("choose_other_output"));
                return;
            }
            String outputName = DeviceFiles.name(getContentResolver(), destination, false);
            Job.Source type = sourceRequest == PICK_FOLDER ? Job.Source.FOLDER
                    : sourceRequest == PICK_APK ? Job.Source.APK : isSingle(sourceName) ? Job.Source.SINGLE : Job.Source.ZIP;
            job = new Job(getApplicationContext(), strings, source, destination, type, pretty.isChecked(), restore.isChecked(), only.isChecked(), jsonOnly.isChecked(), outputName, sourceName, catalog.current);
            job.start();
            render();
        }
    }

    private android.app.AlertDialog versionDialog;

    private void render() {
        handler.removeCallbacks(refresh);
        boolean locked = catalog.busy || (job != null && !job.state.finished);
        schemaButton.setEnabled(!locked);
        updateHint();
        if(catalog.onlineMessage!=null&&!catalog.busy){
            restore.setChecked(true);
            status.setText(catalog.onlineMessage);
            Toast.makeText(this,catalog.onlineMessage,Toast.LENGTH_LONG).show();
            catalog.onlineMessage=null;
        }
        schemaInfo.setText(catalog.busy ? strings.get("schema_busy") :
                catalog.current == null ? strings.get("builtin") : catalog.label);
        folderButton.setEnabled(!locked);
        zipButton.setEnabled(!locked);
        apkButton.setEnabled(!locked);
        if (catalog.busy) { handler.postDelayed(refresh,250); return; }
        if (catalog.error != null) {
            new android.app.AlertDialog.Builder(this).setTitle(strings.get("failed"))
                .setMessage(catalog.error).setPositiveButton(android.R.string.ok,null).show();
            catalog.error=null;
        }
        if (job == null) return;
        if(job.waiting && !job.isCancelling() && versionDialog==null && !isFinishing()){
            Job pending=job;
            versionDialog=new android.app.AlertDialog.Builder(this)
                .setTitle(strings.get("choose_version"))
                .setItems(Schemas.VERSIONS,(dialog,i)->pending.select(Schemas.VERSIONS[i]))
                .setNegativeButton(android.R.string.cancel,(dialog,i)->pending.cancel())
                .setOnCancelListener(dialog->pending.cancel()).create();
            versionDialog.setOnDismissListener(dialog->versionDialog=null);
            versionDialog.show();
        }
        Job.State state = job.state;
        boolean running = !state.finished;
        folderButton.setEnabled(!running);
        zipButton.setEnabled(!running);
        apkButton.setEnabled(!running);
        only.setEnabled(!running);
        jsonOnly.setEnabled(!running);
        pretty.setEnabled(!running);
        restore.setEnabled(!running);
        progress.setVisibility(running ? View.VISIBLE : View.GONE);
        cancelButton.setVisibility(running ? View.VISIBLE : View.GONE);
        openZipButton.setVisibility(job.completedOutput() != null ? View.VISIBLE : View.GONE);
        cancelButton.setEnabled(!job.isCancelling());
        cancelButton.setText(job.isCancelling() ? strings.get("cancelling") : strings.get("cancel"));
        if (state != displayedState) {
            status.setText(state.total == 0 || !running ? state.text
                    : state.text + "\n" + state.done + " / " + state.total);
            displayedState = state;
            progress.setIndeterminate(state.total == 0);
            if (state.total > 0) {
                progress.setMax(state.total);
                progress.setProgress(state.done);
            }
        }
        if (running) {
            getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
            handler.postDelayed(refresh, 250);
        } else {
            getWindow().clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        }
    }

    private LinearLayout column() {
        LinearLayout layout = new LinearLayout(this);
        layout.setOrientation(LinearLayout.VERTICAL);
        return layout;
    }

    private LinearLayout panel() {
        LinearLayout layout = column();
        layout.setBackground(shape(panelColor, border, 18));
        layout.setPadding(dp(16), dp(16), dp(16), dp(16));
        return layout;
    }

    private TextView label(String text, int size, int color) {
        TextView view = new TextView(this);
        view.setText(text);
        view.setTextSize(size);
        view.setTextColor(color);
        return view;
    }

    private Button button(String text, boolean primary) {
        Button button = new Button(this);
        button.setText(text);
        button.setAllCaps(false);
        button.setTextSize(16);
        button.setTextColor(primary ? onAccent : textColor);
        button.setMinHeight(dp(52));
        button.setBackground(new RippleDrawable(
                ColorStateList.valueOf(primary || light ? 0x30000000 : 0x25ffffff),
                shape(primary ? accent : Color.TRANSPARENT, primary ? accent : border, 12), null));
        return button;
    }

    private GradientDrawable shape(int fill, int stroke, int radius) {
        GradientDrawable shape = new GradientDrawable();
        shape.setColor(fill);
        shape.setCornerRadius(dp(radius));
        shape.setStroke(dp(1), stroke);
        return shape;
    }

    private void add(LinearLayout parent, View child, int top) {
        LinearLayout.LayoutParams params = new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT);
        params.topMargin = dp(top);
        parent.addView(child, params);
    }

    private int dp(int value) {
        return Math.round(value * getResources().getDisplayMetrics().density);
    }
}
