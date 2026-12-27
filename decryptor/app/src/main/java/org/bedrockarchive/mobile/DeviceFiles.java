package org.bedrockarchive.mobile;

import android.content.ContentResolver;
import android.database.Cursor;
import android.net.Uri;
import android.provider.DocumentsContract;
import android.provider.DocumentsContract.Document;
import android.provider.OpenableColumns;

import java.io.IOException;
import java.io.InputStream;
import java.util.ArrayDeque;
import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Objects;
import java.util.Set;

final class DeviceFiles {
    private static final String[] CHILD_FIELDS = {
        Document.COLUMN_DOCUMENT_ID, Document.COLUMN_DISPLAY_NAME, Document.COLUMN_MIME_TYPE
    };

    static List<Batch.Item> list(ContentResolver resolver, Uri tree, Uri output,
                                 Runnable check) throws IOException {
        List<Batch.Item> items = new ArrayList<>();
        ArrayDeque<Folder> pending = new ArrayDeque<>();
        Set<String> visited = new HashSet<>();
        String rootId = DocumentsContract.getTreeDocumentId(tree);
        pending.push(new Folder(rootId, ""));
        while (!pending.isEmpty()) {
            check.run();
            Folder folder = pending.pop();
            if (!visited.add(folder.id)) throw new Strings.Problem("repeated_folder", folder.prefix);
            Uri children = DocumentsContract.buildChildDocumentsUriUsingTree(tree, folder.id);
            try (Cursor cursor = resolver.query(children, CHILD_FIELDS, null, null, null)) {
                if (cursor == null) throw new Strings.Problem("folder_unreadable", folder.prefix);
                while (cursor.moveToNext()) {
                    check.run();
                    String id = cursor.getString(0);
                    Uri document = DocumentsContract.buildDocumentUriUsingTree(tree, id);
                    if (output != null && sameDocument(document, output)) continue;
                    String name = cursor.getString(1);
                    if (name == null || name.indexOf('/') >= 0) throw new Strings.Problem("bad_filename");
                    String path = folder.prefix + Batch.safePath(name);
                    if (Document.MIME_TYPE_DIR.equals(cursor.getString(2))) {
                        items.add(new Batch.Item(path, null));
                        pending.push(new Folder(id, path + "/"));
                    } else {
                        items.add(new Batch.Item(path, () -> open(resolver, document)));
                    }
                }
            }
        }
        return items;
    }

    static boolean sameDocument(Uri first, Uri second) {
        if (first.equals(second)) return true;
        if (!Objects.equals(first.getAuthority(), second.getAuthority())) return false;
        try {
            return DocumentsContract.getDocumentId(first).equals(DocumentsContract.getDocumentId(second));
        } catch (IllegalArgumentException error) {
            return false;
        }
    }

    static InputStream open(ContentResolver resolver, Uri uri) throws IOException {
        InputStream input = resolver.openInputStream(uri);
        if (input == null) throw new Strings.Problem("cannot_read");
        return input;
    }

    static String name(ContentResolver resolver, Uri uri, boolean folder) {
        Uri document = folder ? DocumentsContract.buildDocumentUriUsingTree(
                uri, DocumentsContract.getTreeDocumentId(uri)) : uri;
        try (Cursor cursor = resolver.query(document,
                new String[]{OpenableColumns.DISPLAY_NAME}, null, null, null)) {
            if (cursor != null && cursor.moveToFirst() && cursor.getString(0) != null) {
                return cursor.getString(0);
            }
        } catch (RuntimeException ignored) {
            // Some document providers grant stream access before metadata access.
        }
        return folder ? "Bedrock" : "Bedrock.zip";
    }

    private static final class Folder {
        final String id;
        final String prefix;

        Folder(String id, String prefix) {
            this.id = id;
            this.prefix = prefix;
        }
    }
}
