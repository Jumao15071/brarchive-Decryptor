package org.bedrockarchive.mobile;

import java.io.IOException;
import java.io.InputStream;
import java.io.RandomAccessFile;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.nio.charset.StandardCharsets;
import java.util.LinkedHashMap;
import java.util.Map;

/** Bedrock Archive v1 reader based on the pinned upstream format and range checks. */
final class Archive {
    static final String UPSTREAM_TAG = "v0.5.0";
    private static final long MAGIC = 0x267052A0B125277DL;
    private static final int HEADER_SIZE = 16;
    private static final int RECORD_SIZE = 256;

    static Map<String, Range> read(RandomAccessFile file, Runnable check) throws IOException {
        if (file.length() < HEADER_SIZE) throw new Strings.Problem("bad_archive_header");
        byte[] record = new byte[RECORD_SIZE];
        file.readFully(record, 0, HEADER_SIZE);
        ByteBuffer fields = ByteBuffer.wrap(record).order(ByteOrder.LITTLE_ENDIAN);
        if (fields.getLong(0) != MAGIC || fields.getInt(12) != 1) {
            throw new Strings.Problem("bad_archive_header");
        }
        long count = Integer.toUnsignedLong(fields.getInt(8));
        long contentBase = HEADER_SIZE + count * RECORD_SIZE;
        long size = file.length();
        if (contentBase > size) throw new Strings.Problem("bad_archive_table");

        Map<String, Range> entries = new LinkedHashMap<>();
        for (long index = 0; index < count; index++) {
            check.run();
            file.readFully(record);
            int nameSize = Byte.toUnsignedInt(record[0]);
            if (nameSize > 247) throw new Strings.Problem("bad_archive_name");
            String name = StandardCharsets.UTF_8.newDecoder()
                    .decode(ByteBuffer.wrap(record, 1, nameSize)).toString();
            long start = contentBase + Integer.toUnsignedLong(fields.getInt(248));
            long length = Integer.toUnsignedLong(fields.getInt(252));
            if (start + length > size) throw new Strings.Problem("bad_archive_range");
            entries.put(Batch.safePath(name), new Range(start, length));
        }
        return entries;
    }

    static final class Range {
        final long start;
        final long length;

        Range(long start, long length) {
            this.start = start;
            this.length = length;
        }

        InputStream open(RandomAccessFile file) throws IOException {
            file.seek(start);
            return new RangeInputStream(file, length);
        }
    }

    private static final class RangeInputStream extends InputStream {
        private final RandomAccessFile file;
        private final byte[] one = new byte[1];
        private long remaining;

        RangeInputStream(RandomAccessFile file, long length) {
            this.file = file;
            remaining = length;
        }

        @Override public int read() throws IOException {
            return read(one, 0, 1) < 0 ? -1 : Byte.toUnsignedInt(one[0]);
        }

        @Override public int read(byte[] buffer, int offset, int count) throws IOException {
            if (count == 0) return 0;
            if (remaining == 0) return -1;
            int read = file.read(buffer, offset, (int) Math.min(count, remaining));
            if (read < 0) throw new Strings.Problem("archive_truncated");
            remaining -= read;
            return read;
        }
    }
}
