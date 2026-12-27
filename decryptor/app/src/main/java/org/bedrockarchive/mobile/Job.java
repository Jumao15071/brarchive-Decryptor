package org.bedrockarchive.mobile;

import android.content.ContentResolver;
import android.content.Context;
import android.net.Uri;
import android.provider.DocumentsContract;

import java.io.BufferedOutputStream;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.util.ArrayList;
import java.util.List;
import java.util.concurrent.CancellationException;
import java.util.zip.ZipFile;

final class Job {
    enum Source { FOLDER, ZIP, APK, SINGLE }

    private final Context context;
    private final ContentResolver resolver;
    private final Strings strings;
    private final File cache;
    private final Uri source;
    private final Uri destination;
    private final Source type;
    private Schemas schemas;
    private final java.util.concurrent.CountDownLatch choice=new java.util.concurrent.CountDownLatch(1);
    volatile boolean waiting;
    private volatile String selected;
    private String apkVersion="";

    void select(String version) {
        selected=version;
        waiting=false;
        choice.countDown();
    }

    private String choose() {
        state=new State(strings.get("choose_version"),0,0,false);
        waiting=true;
        try { choice.await(); }
        catch(InterruptedException e){ Thread.currentThread().interrupt(); throw new CancellationException(); }
        check();
        if(selected==null) throw new CancellationException();
        return selected;
    }
    private final boolean pretty, restore, only, jsonOnly;
    private volatile boolean cancelled;
    volatile State state;
    final String outputName;
    private final String sourceName;

    Job(Context context, Strings strings, Uri source, Uri destination, Source type, boolean pretty, boolean restore, boolean only, boolean jsonOnly, String outputName, String sourceName, Schemas schemas) {
        this.schemas = schemas;
        this.context = context;
        this.resolver = context.getContentResolver();
        this.strings = strings;
        this.cache = context.getCacheDir();
        this.source = source;
        this.destination = destination;
        this.type = type;
        this.pretty = pretty;
        this.restore = restore;
        this.only = only;
        this.jsonOnly = jsonOnly;
        this.outputName = outputName;
        this.sourceName = sourceName;
        this.state = new State(strings.get("preparing"), 0, 0, false);
    }

    void start() {
        new Thread(this::run, "bedrock-unpack").start();
    }

    void cancel() {
        cancelled = true;
        choice.countDown();
    }

    boolean isCancelling() {
        return cancelled;
    }

    Uri completedOutput() {
        State current = state;
        return current.finished && current.done > 0 ? destination : null;
    }

    private void check() {
        if (cancelled) throw new CancellationException();
    }

    private void run() {
        try {
            Batch.Result result;
            switch (type) {
                case FOLDER:
                    result = unpackFolder();
                    break;
                case SINGLE:
                    List<Batch.Item> items = new ArrayList<>();
                    items.add(new Batch.Item(Batch.safePath(sourceName), () -> DeviceFiles.open(resolver, source)));
                    result = unpack(items);
                    break;
                default:
                    result = unpackZip();
            }
            String summary = String.join("\n",
                    strings.get(result.failed + result.mcbSkipped == 0 ? "done" : "partial"),
                    strings.get("saved", outputName),
                    strings.get("summary_archives", result.archives - result.failed, result.archives),
                    strings.get("summary_files", result.extracted, result.copied),
                    strings.get("summary_format", result.formatted, result.formatSkipped));
            if (result.mcbFound > 0) summary += "\n" + strings.get("summary_mcb", result.mcbDecoded, result.mcbFound - result.mcbDecoded);
            if (result.mcbFound > result.mcbDecoded) summary += "\n" + strings.get("format_note");
            if (schemas != null) summary += "\nSchema " + schemas.version + " · " + schemas.count;
            if (result.conflicts > 0) summary += "\n" + strings.get("summary_conflicts", result.conflicts);
            if (!result.problems.isEmpty()) summary += "\n\n" + String.join("\n", result.problems);
            state = new State(summary, 1, 1, true);
        } catch (CancellationException error) {
            state = new State(strings.get("cancelled") + removeIncomplete(), 0, 0, true);
        } catch (IOException | RuntimeException error) {
            state = new State(strings.get("failed") + "\n" + strings.describe(error) + removeIncomplete(), 0, 0, true);
        }
    }

    private String removeIncomplete() {
        try {
            if (DocumentsContract.deleteDocument(resolver, destination)) return "";
        } catch (IOException | RuntimeException ignored) {
            // The provider may not permit deletion of the incomplete document.
        }
        return "\n" + strings.get("incomplete", outputName);
    }

    private Batch.Result unpackFolder() throws IOException {
        state = new State(strings.get("scanning_folder"), 0, 0, false);
        return unpack(DeviceFiles.list(resolver, source, destination, this::check));
    }

    private Batch.Result unpackZip() throws IOException {
        String format = type == Source.APK ? "APK" : "ZIP";
        state = new State(strings.get("staging", format), 0, 0, false);
        File staged = File.createTempFile("source-", ".zip", cache);
        try {
            try (InputStream input = DeviceFiles.open(resolver, source);
                 OutputStream output = new FileOutputStream(staged)) {
                byte[] buffer = new byte[128 * 1024];
                for (int count; (count = input.read(buffer)) != -1;) {
                    check();
                    output.write(buffer, 0, count);
                }
            }
            state = new State(strings.get("scanning_archive", format), 0, 0, false);
            if(type==Source.APK && restore && schemas==null){
                android.content.pm.PackageInfo info=context.getPackageManager().getPackageArchiveInfo(staged.getPath(),0);
                if(info!=null && info.versionName!=null && ("com.mojang.minecraftpe".equals(info.packageName)
                        || "com.mojang.minecraftpreview".equals(info.packageName))) apkVersion=" "+info.versionName;
            }
            try (ZipFile zip = new ZipFile(staged)) {
                return unpack(Batch.zipItems(zip, type == Source.APK, this::check));
            }
        } finally {
            staged.delete();
        }
    }

    private Batch.Result unpack(List<Batch.Item> items) throws IOException {
        check();
        if (restore && schemas==null) {
            String key=Schemas.detect(sourceName+apkVersion,items,true);
            if(key!=null&&!java.util.Arrays.asList(Schemas.VERSIONS).contains(key)){
                File file=OnlineRules.find(new File(context.getFilesDir(),"BDS"),key);
                if(file!=null)schemas=Schemas.zip(file);
                else key=null;
            }
            if(key==null)key=choose();
            if(schemas==null)schemas=Schemas.builtin(context.getAssets().open("rules/"+key+".gz"));
            check();
        }
        OutputStream stream = resolver.openOutputStream(destination, "wt");
        if (stream == null) throw new Strings.Problem("cannot_write");
        try (BufferedOutputStream output = new BufferedOutputStream(stream, 128 * 1024)) {
            String processing = strings.get("processing");
            Mcb decoder = new Mcb(context.getAssets().open("mcb-schema.txt"), schemas);
            Batch batch = new Batch(cache, strings, decoder, pretty, restore, only, jsonOnly, this::check,
                    (done, total, path) -> state = new State(processing + "\n" + path, done, total, false));
            return batch.run(items, output, type == Source.APK);
        }
    }

    static final class State {
        final String text;
        final int done;
        final int total;
        final boolean finished;

        State(String text, int done, int total, boolean finished) {
            this.text = text;
            this.done = done;
            this.total = total;
            this.finished = finished;
        }
    }
}
