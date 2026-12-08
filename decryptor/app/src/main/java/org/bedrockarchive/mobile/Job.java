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
import java.util.List;
import java.util.concurrent.CancellationException;
import java.util.zip.ZipFile;

final class Job {
    enum Source { FOLDER, ZIP, APK }

    private final ContentResolver resolver;
    private final Strings strings;
    private final File cache;
    private final Uri source;
    private final Uri destination;
    private final Source type;
    private final boolean pretty;
    private volatile boolean cancelled;
    volatile State state;
    final String outputName;

    Job(Context context, Strings strings, Uri source, Uri destination, Source type, boolean pretty, String outputName) {
        this.resolver = context.getContentResolver();
        this.strings = strings;
        this.cache = context.getCacheDir();
        this.source = source;
        this.destination = destination;
        this.type = type;
        this.pretty = pretty;
        this.outputName = outputName;
        this.state = new State(strings.get("preparing"), 0, 0, false);
    }

    void start() {
        new Thread(this::run, "bedrock-unpack").start();
    }

    void cancel() {
        cancelled = true;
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
            Batch.Result result = type == Source.FOLDER ? unpackFolder() : unpackZip();
            String summary = String.join("\n",
                    strings.get(result.failed == 0 ? "done" : "partial"),
                    strings.get("saved", outputName),
                    strings.get("summary_archives", result.archives - result.failed, result.archives),
                    strings.get("summary_files", result.extracted, result.copied),
                    strings.get("summary_format", result.formatted, result.formatSkipped));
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
            try (ZipFile zip = new ZipFile(staged)) {
                return unpack(Batch.zipItems(zip, type == Source.APK, this::check));
            }
        } finally {
            staged.delete();
        }
    }

    private Batch.Result unpack(List<Batch.Item> items) throws IOException {
        check();
        OutputStream stream = resolver.openOutputStream(destination, "wt");
        if (stream == null) throw new Strings.Problem("cannot_write");
        try (BufferedOutputStream output = new BufferedOutputStream(stream, 128 * 1024)) {
            String processing = strings.get("processing");
            Batch batch = new Batch(cache, strings, pretty, this::check,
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
