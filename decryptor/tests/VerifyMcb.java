package org.bedrockarchive.mobile;

import java.io.*;
import java.util.zip.ZipFile;

// JVM entry point for the Android extraction core. Strings is a test-only Android resource stub.
public final class VerifyMcb {
    private static Schemas load(File source) throws Exception {
        if(!source.isDirectory()) return Schemas.zip(source);
        java.util.List<Batch.Item> files=new java.util.ArrayList<>();
        java.nio.file.Path root=source.toPath();
        try(java.util.stream.Stream<java.nio.file.Path> paths=java.nio.file.Files.walk(root)) {
            paths.filter(java.nio.file.Files::isRegularFile).forEach(path ->
                files.add(new Batch.Item(root.relativize(path).toString().replace(File.separatorChar,'/'),
                    () -> java.nio.file.Files.newInputStream(path))));
        }
        return Schemas.load(files);
    }

    public static void main(String[] args) throws Exception {
        File cache = new File(args[0]);
        try (ZipFile source = new ZipFile(args[1]);
             InputStream schema = new FileInputStream(args[2]);
             OutputStream output = new FileOutputStream(new File(cache, "java.zip"))) {
            java.util.List<Batch.Item> items=Batch.zipItems(source,false,()->{});
            String version=args.length>3 ? args[3] : "auto";
            if(version.equals("auto")){
                String key=Schemas.detect(new File(args[1]).getName(),items);
                if(key==null) throw new IOException("manual selection required");
                version="builtin:"+key;
            }
            Schemas db = version.startsWith("builtin:")
                    ? Schemas.builtin(new FileInputStream(new File(new File(args[2]).getParentFile(), "rules/" + version.substring(8) + ".gz")))
                    : load(new File(version));
            System.out.printf("Schema %s (%d)%n", db.version, db.count);
            Mcb decoder = new Mcb(schema,db);
            boolean jsonOnly = args.length>4 && args[4].equals("--json-only");
            boolean full = args.length>4 && args[4].equals("--full");
            Batch batch = new Batch(cache, new Strings(), decoder, full, true, !jsonOnly && !full, jsonOnly,
                    () -> {}, (done, total, path) -> {});
            Batch.Result result = batch.run(items, output, false);
            System.out.printf("Archives %d, MCB %d, decoded %d, skipped %d%n",
                    result.archives, result.mcbFound, result.mcbDecoded, result.mcbSkipped);
            for (String message : result.problems) System.err.println(message);
            if (args.length>4 && args[4].equals("--expect-preserved")) {
                if(result.failed==0 && result.mcbSkipped==1 && result.mcbDecoded==0) return;
                throw new IOException("Expected one preserved MCB");
            }
            if (result.failed != 0 || result.mcbSkipped != 0 || (!full && result.mcbDecoded == 0 && !args[3].equals("auto")))
                throw new IOException("Incomplete MCB extraction");
        }
    }
}
