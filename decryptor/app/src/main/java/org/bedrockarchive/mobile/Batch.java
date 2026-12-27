package org.bedrockarchive.mobile;

import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.io.RandomAccessFile;
import java.nio.ByteBuffer;
import java.nio.charset.StandardCharsets;
import java.security.DigestInputStream;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.ArrayList;
import java.util.Enumeration;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Set;
import java.util.zip.Deflater;
import java.util.zip.ZipEntry;
import java.util.zip.ZipFile;
import java.util.zip.ZipOutputStream;

final class Batch {
    private static final String EXTENSION = ".brarchive";
    private static final String PACK_DIR = "__brarchive";
    private static final int JSON_LIMIT = 4 * 1024 * 1024;
    private final File cache;
    private final Strings strings;
    private final Mcb mcb;
    private final Set<String> inputPaths = new HashSet<>();
    private final boolean pretty, restore, only, jsonOnly;
    private final Runnable check;
    private final Progress progress;
    private final byte[] buffer = new byte[64 * 1024];
    private final Set<String> directories = new HashSet<>();
    private final Map<String, byte[]> files = new HashMap<>();
    private final Result result = new Result();
    private String conflictRoot = "_conflicts";

    Batch(File cache, Strings strings, Mcb mcb, boolean pretty, boolean restore, boolean only, Runnable check, Progress progress) {
        this(cache, strings, mcb, pretty, restore, only, false, check, progress);
    }

    Batch(File cache, Strings strings, Mcb mcb, boolean pretty, boolean restore, boolean only,
          boolean jsonOnly, Runnable check, Progress progress) {
        this.jsonOnly = jsonOnly;
        this.cache = cache;
        this.strings = strings;
        this.mcb = mcb;
        this.pretty = pretty;
        this.restore = restore;
        this.only = only;
        this.check = check;
        this.progress = progress;
    }

    interface Open {
        InputStream open() throws IOException;
    }

    interface Progress {
        void update(int done, int total, String path);
    }

    static final class Item {
        final String path;
        final Open open;

        Item(String path, Open open) {
            this.path = path;
            this.open = open;
        }
    }

    static final class Result {
        int archives;
        int failed;
        int extracted;
        int copied;
        int formatted;
        int formatSkipped;
        int conflicts;
        int mcbFound, mcbDecoded, mcbSkipped;
        final List<String> problems = new ArrayList<>();

        void problem(String message) {
            if (problems.size() < 30) problems.add(message);
        }
    }

    static String safePath(String path) throws IOException {
        if (path.isEmpty() || path.indexOf('\\') >= 0 || path.indexOf(':') >= 0
                || path.indexOf('\0') >= 0) {
            throw new Strings.Problem("bad_path", path);
        }
        for (String part : path.split("/", -1)) {
            if (part.isEmpty() || part.equals(".") || part.equals("..")) {
                throw new Strings.Problem("bad_path", path);
            }
        }
        return path;
    }

    static List<Item> zipItems(ZipFile zip, boolean apk, Runnable check) throws IOException {
        List<Item> items = new ArrayList<>();
        Set<String> seen = new HashSet<>();
        Enumeration<? extends ZipEntry> entries = zip.entries();
        while (entries.hasMoreElements()) {
            check.run();
            ZipEntry entry = entries.nextElement();
            String name = entry.getName();
            String path = entry.isDirectory() ? name.substring(0, name.length() - 1) : name;
            if (apk) {
                int packStart = apkPackStart(path);
                if (packStart < 0) continue;
                safePath(path);
                path = path.substring(packStart);
                if (!entry.isDirectory() && path.indexOf('/') < 0) continue;
            }
            safePath(path);
            if (!seen.add(path)) throw new Strings.Problem("duplicate_zip", path);
            items.add(new Item(path, entry.isDirectory() ? null : () -> zip.getInputStream(entry)));
        }
        return items;
    }

    private static int apkPackStart(String path) {
        if (!path.startsWith("assets/")) return -1;
        int start = "assets/".length();
        while (start < path.length()) {
            int slash = path.indexOf('/', start);
            int end = slash < 0 ? path.length() : slash;
            String segment = path.substring(start, end);
            if (segment.equals("behavior_packs") || segment.equals("resource_packs")) return start;
            // Some APKs duplicate the pack tree here with only directory indexes.
            if (slash < 0 || segment.equals("subdirs")) return -1;
            start = slash + 1;
        }
        return -1;
    }

    static boolean isArchive(String path) {
        return path.toLowerCase(Locale.ROOT).endsWith(EXTENSION);
    }

    Result run(List<Item> items, OutputStream output, boolean allowLoosePacks) throws IOException {
        items.sort((left, right) -> left.path.compareTo(right.path));
        Set<String> roots = new HashSet<>();
        List<Item> archives = new ArrayList<>();
        for (Item item : items) {
            check.run();
            String path = safePath(item.path);
            inputPaths.add(path);
            int slash = path.indexOf('/');
            roots.add(slash < 0 ? path : path.substring(0, slash));
            if (item.open != null && isArchive(path)) {
                archives.add(item);
                String prefix = archivePrefix(path);
                int firstSlash = prefix.indexOf('/');
                roots.add(firstSlash < 0 ? prefix : prefix.substring(0, firstSlash));
            }
        }
        if (allowLoosePacks && items.stream().noneMatch(item -> item.open != null)) {
            throw new Strings.Problem("no_apk_packs");
        }
        for (int suffix = 2; roots.contains(conflictRoot); suffix++) conflictRoot = "_conflicts_" + suffix;
        result.archives = archives.size();
        int total = items.size();
        int done = 0;
        try (ZipOutputStream zip = new ZipOutputStream(output)) {
            zip.setLevel(Deflater.BEST_SPEED);
            for (Item item : items) {
                check.run();
                if (item.open == null) {
                    if (!only && !jsonOnly && !insideArchiveTree(item.path) && !item.path.equals(PACK_DIR)
                            && !item.path.endsWith("/" + PACK_DIR)) addDirectory(zip, item.path);
                } else if (!isArchive(item.path)) {
                    try (InputStream input = item.open.open()) {
                        if (write(zip, item.path, input, false)) result.copied++;
                    }
                } else {
                    continue;
                }
                progress.update(++done, total, item.path);
            }
            if (!archives.isEmpty()) {
                File staged = File.createTempFile("entry-", EXTENSION, cache);
                try {
                    for (Item item : archives) {
                        check.run();
                        unpack(zip, item, staged);
                        progress.update(++done, total, item.path);
                    }
                } finally {
                    staged.delete();
                }
                if (result.failed == result.archives && result.mcbFound == 0) {
                    throw new IOException(strings.get("all_failed") + "\n" + String.join("\n", result.problems));
                }
            }
            if (only && result.mcbFound == 0) throw new Strings.Problem("no_mcb");
            if (archives.isEmpty() && result.mcbFound == 0 && !allowLoosePacks && !(jsonOnly && result.copied > 0)) {
                throw new Strings.Problem("no_archives");
            }
        }
        return result;
    }

    private static boolean insideArchiveTree(String path) {
        return ("/" + path).contains("/" + PACK_DIR + "/");
    }

    private static String archivePrefix(String path) throws IOException {
        String stem = path.substring(0, path.length() - EXTENSION.length());
        int marker = ("/" + path).lastIndexOf("/" + PACK_DIR + "/");
        if (marker >= 0) {
            String pack = stem.substring(0, marker);
            String relative = stem.substring(marker + PACK_DIR.length() + 1);
            if (relative.equals("__root__")) return pack.isEmpty() ? "" : pack.substring(0, pack.length() - 1);
            return safePath(pack + relative);
        }
        return safePath(stem);
    }

    private void unpack(ZipOutputStream zip, Item item, File staged) throws IOException {
        try (RandomAccessFile file = new RandomAccessFile(staged, "rw")) {
            String prefix;
            Map<String, Archive.Range> entries;
            try {
                file.setLength(0);
                try (InputStream input = item.open.open()) {
                    for (int read; (read = input.read(buffer)) != -1;) {
                        check.run();
                        file.write(buffer, 0, read);
                    }
                }
                file.seek(0);
                entries = Archive.read(file, check);
                prefix = archivePrefix(item.path);
            } catch (IOException error) {
                result.failed++;
                result.problem(item.path + " · " + strings.describe(error));
                return;
            }
            for (Map.Entry<String, Archive.Range> entry : entries.entrySet()) {
                check.run();
                String path = prefix.isEmpty() ? entry.getKey() : prefix + "/" + entry.getKey();
                Archive.Range range = entry.getValue();
                byte[] existing = files.get(path);
                if (existing != null && (range.length == 0
                        || MessageDigest.isEqual(existing, digest(range.open(file))))) continue;
                boolean conflict = existing != null || blocked(path);
                if (conflict) {
                    path = conflictPath(path, item.path);
                    result.conflicts++;
                }
                if (write(zip, path, range.open(file), conflict)) result.extracted++;
                else if (conflict) result.conflicts--;
            }
        }
    }

    private String conflictPath(String path, String archive) {
        String base = conflictRoot;
        for (int suffix = 2; files.containsKey(conflictRoot); suffix++) conflictRoot = base + "_" + suffix;
        String proposed = conflictRoot + "/" + path;
        if (!files.containsKey(proposed) && !blocked(proposed)) return proposed;
        // A numbered, flat prefix also handles clashes between a file and directory.
        String name = path.substring(path.lastIndexOf('/') + 1);
        String alternative = conflictRoot + "/" + (result.conflicts + 1) + "-" + name;
        while (files.containsKey(alternative) || blocked(alternative)) {
            alternative = conflictRoot + "/_" + alternative.substring(conflictRoot.length() + 1);
        }
        result.problem(archive + " → " + alternative);
        return alternative;
    }

    private boolean blocked(String path) {
        return directories.contains(path) || blockedByFile(path);
    }

    private void markParents(String path) {
        for (int slash = path.lastIndexOf('/'); slash >= 0; slash = path.lastIndexOf('/', slash - 1)) {
            directories.add(path.substring(0, slash));
        }
    }

    private void addDirectory(ZipOutputStream zip, String path) throws IOException {
        if (files.containsKey(path) || blockedByFile(path)) throw new Strings.Problem("directory_conflict", path);
        if (directories.add(path)) {
            markParents(path);
            zip.putNextEntry(new ZipEntry(path + "/"));
            zip.closeEntry();
        }
    }

    private boolean blockedByFile(String path) {
        for (int slash = path.lastIndexOf('/'); slash >= 0; slash = path.lastIndexOf('/', slash - 1)) {
            if (files.containsKey(path.substring(0, slash))) return true;
        }
        return false;
    }

    private boolean write(ZipOutputStream zip, String path, InputStream input, boolean conflict) throws IOException {
        if (files.containsKey(path) || blocked(path)) throw new Strings.Problem("output_conflict", path);
        MessageDigest digest = sha256();
        DigestInputStream content = new DigestInputStream(input, digest);
        ByteArrayOutputStream bytes = new ByteArrayOutputStream();
        readUpTo(content, bytes, 4);
        boolean binary = Mcb.hasMagic(bytes.toByteArray()) || Mcb.isFile(path);
        if (!binary && (only || (jsonOnly && !isJson(path)))) return false;
        if (binary) result.mcbFound++;
        boolean formatJson = !conflict && pretty && isJson(path) && !binary;
        byte[] replacement = null;
        if ((restore && binary) || formatJson) {
            readUpTo(content, bytes, JSON_LIMIT + 1);
            if (binary) {
                try {
                    if (bytes.size() > JSON_LIMIT) throw new IOException("MCB exceeds 4 MiB");
                    String target = Mcb.isFile(path) ? path.substring(0, path.length() - 4) + ".json" : path;
                    if (!target.equals(path) && (inputPaths.contains(target) || files.containsKey(target) || blocked(target))) {
                        throw new Strings.Problem("output_conflict", target);
                    }
                    replacement = mcb.decode(bytes.toByteArray(), check, pretty).getBytes(StandardCharsets.UTF_8);
                    path = target;
                    result.mcbDecoded++;
                } catch (IOException | IllegalArgumentException error) {
                    result.mcbSkipped++;
                    result.problem(strings.get("mcb_preserved", path, strings.describe(error)));
                }
            } else if (bytes.size() > 0) {
                replacement = formatJson(bytes.toByteArray());
            }
        }
        markParents(path);
        zip.putNextEntry(new ZipEntry(path));
        if (replacement != null) {
            zip.write(replacement);
        } else {
            bytes.writeTo(zip);
            drain(content, zip);
        }
        zip.closeEntry();
        files.put(path, digest.digest());
        return true;
    }

    private void readUpTo(InputStream input, ByteArrayOutputStream bytes, int limit) throws IOException {
        while (bytes.size() < limit) {
            check.run();
            int count = input.read(buffer, 0, Math.min(buffer.length, limit - bytes.size()));
            if (count < 0) return;
            bytes.write(buffer, 0, count);
        }
    }

    private static boolean isJson(String path) {
        String lower = path.toLowerCase(Locale.ROOT);
        return lower.endsWith(".json") || lower.endsWith(".jsonc");
    }

    private byte[] formatJson(byte[] source) {
        if (source.length <= JSON_LIMIT) {
            try {
                String text = StandardCharsets.UTF_8.newDecoder().decode(ByteBuffer.wrap(source)).toString();
                byte[] formatted = JsonLayout.format(text, check).getBytes(StandardCharsets.UTF_8);
                result.formatted++;
                return formatted;
            } catch (IllegalArgumentException | java.nio.charset.CharacterCodingException ignored) {
                // Preserve data that cannot be formatted.
            }
        }
        result.formatSkipped++;
        return null;
    }

    private byte[] digest(InputStream input) throws IOException {
        MessageDigest digest = sha256();
        drain(new DigestInputStream(input, digest), null);
        return digest.digest();
    }

    private static MessageDigest sha256() {
        try {
            return MessageDigest.getInstance("SHA-256");
        } catch (NoSuchAlgorithmException error) {
            throw new AssertionError(error);
        }
    }

    private void drain(InputStream input, OutputStream output) throws IOException {
        for (int read; (read = input.read(buffer)) != -1;) {
            check.run();
            if (output != null) output.write(buffer, 0, read);
        }
    }
}
