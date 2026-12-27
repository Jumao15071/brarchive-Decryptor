package org.bedrockarchive.mobile;

import java.io.BufferedReader;
import java.io.IOException;
import java.io.InputStream;
import java.io.InputStreamReader;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.HashMap;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;

final class Mcb {
    private final Map<String, String> roots = new HashMap<>();
    private final Map<Integer, String[]> components = new HashMap<>();
    private final Map<String, String[]> records = new HashMap<>();

    private Schemas external;

    Mcb(InputStream schema, Schemas external) throws IOException {
        this(schema);
        this.external = external;
    }

    Mcb(InputStream schema) throws IOException {
        try (BufferedReader reader = new BufferedReader(new InputStreamReader(schema, StandardCharsets.UTF_8))) {
            for (String line; (line = reader.readLine()) != null;) {
                if (line.isEmpty() || line.startsWith("#")) continue;
                String[] words = line.split(" ");
                switch (words[0]) {
                    case "root":
                        roots.put(words[1] + " " + words[2], words[3]);
                        break;
                    case "component":
                        if (components.put(hash(words[1]), new String[]{words[1], words[2]}) != null) {
                            throw new IOException("MCB schema component hash collision");
                        }
                        break;
                    case "record":
                        records.put(words[1], Arrays.copyOfRange(words, 2, words.length));
                        break;
                    default:
                        throw new IOException("Invalid MCB schema");
                }
            }
        }
    }

    static boolean hasMagic(byte[] bytes) {
        return bytes.length >= 4 && bytes[0] == 0x7f
                && bytes[1] == 'M' && bytes[2] == 'C' && bytes[3] == 'B';
    }

    static boolean isFile(String path) {
        return path.toLowerCase(Locale.ROOT).endsWith(".mcb");
    }

    String decode(byte[] source, Runnable check) throws IOException {
        return decode(source, check, true);
    }

    String decode(byte[] source, Runnable check, boolean pretty) throws IOException {
        Schemas rules = external;
        if (!hasMagic(source)) throw new IOException("Invalid MCB header");
        Reader reader = new Reader(source, check);
        String version = reader.u16() + "." + reader.u16() + "." + reader.u16();
        String prerelease = reader.string();
        String metadata = reader.string();
        if (version.equals("9999.9999.9999") && prerelease.equals("beta") && metadata.isEmpty()) version="beta";
        else if (!prerelease.isEmpty()) version += "-" + prerelease;
        String layoutVersion = version;
        if (!metadata.isEmpty()) version += "+" + metadata;
        String key = reader.string();
        String root = roots.get(key + " " + layoutVersion);
        if (rules == null && root == null) throw new IOException("Unsupported MCB document or version: " + key + " " + version);
        Map<String, Object> output = new LinkedHashMap<>();
        if (!key.equals("tiers")) output.put("format_version", version);
        output.put(key, rules == null ? reader.value(root) : rules.decode(reader,key,layoutVersion));
        if (reader.bytes.hasRemaining()) throw reader.error("Trailing bytes: "+key+" "+version);
        StringBuilder json = new StringBuilder();
        writeJson(json, output);
        return pretty ? JsonLayout.format(json.toString(), check) : json.toString();
    }

    static int hash(String key) {
        int value = 0x811c9dc5;
        for (byte b : key.getBytes(StandardCharsets.UTF_8)) value = (value ^ (b & 0xff)) * 0x01000193;
        return value;
    }

    final class Reader {
        final ByteBuffer bytes;
        final Runnable check;

        Reader(byte[] source, Runnable check) {
            bytes = ByteBuffer.wrap(source).order(ByteOrder.LITTLE_ENDIAN);
            bytes.position(4);
            this.check = check;
        }

        IOException error(String reason) {
            return new IOException(reason + " (MCB byte " + bytes.position() + ")");
        }

        void require(int size) throws IOException {
            if (size > bytes.remaining()) throw error("Unexpected end of MCB");
        }

        int u8() throws IOException {
            require(1);
            return bytes.get() & 0xff;
        }

        int u16() throws IOException {
            require(2);
            return bytes.getShort() & 0xffff;
        }

        int i32() throws IOException {
            require(4);
            return bytes.getInt();
        }

        void checkNow() { check.run(); }

        String mapKey(String kind) throws IOException {
            if(kind.equals("float")) {
                String s=numeric(kind).toString();
                return s.endsWith(".0")?s.substring(0,s.length()-2):s;
            }
            if(!kind.equals("int32")) throw error("Unknown key type "+kind);
            return Integer.toString(i32());
        }

        Object numeric(String kind) throws IOException {
            switch(kind) {
                case "uint8": return u8();
                case "int8": return (byte)u8();
                case "uint16": return u16();
                case "int16": return (short)u16();
                case "uint32": return Integer.toUnsignedLong(i32());
                case "int32": return i32();
                case "float": return value("f32");
                case "double":
                    require(8);
                    double d=bytes.getDouble();
                    if(!Double.isFinite(d)) throw error("Invalid double");
                    return d;
                case "uint64":
                case "int64":
                    require(8);
                    long n=bytes.getLong();
                    if((kind.equals("uint64") && n<0) || n>9007199254740991L || n< -9007199254740991L)
                        return kind.equals("uint64")?Long.toUnsignedString(n):Long.toString(n);
                    return n;
                default: throw error("Unknown x-underlying-type "+kind);
            }
        }

        boolean bool() throws IOException {
            int value = u8();
            if (value > 1) throw error("Invalid boolean");
            return value == 1;
        }

        int length() throws IOException {
            long value = 0;
            for (int shift = 0; shift < 35; shift += 7) {
                int next = u8();
                value |= (long) (next & 127) << shift;
                if ((next & 128) == 0) {
                    if (value > bytes.remaining()) throw error("MCB length exceeds remaining bytes");
                    return (int) value;
                }
            }
            throw error("Invalid MCB length");
        }

        String string() throws IOException {
            int length = length();
            ByteBuffer slice = bytes.slice();
            slice.limit(length);
            String value = StandardCharsets.UTF_8.newDecoder().decode(slice).toString();
            bytes.position(bytes.position() + length);
            return value;
        }

        List<Object> array(String type, int count) throws IOException {
            if (count > 100_000) throw error("MCB array too large");
            List<Object> values = new ArrayList<>();
            for (int i = 0; i < count; i++) values.add(value(type));
            return values;
        }

        Object value(String type) throws IOException {
            check.run();
            if (type.startsWith("*")) return array(type.substring(1), length());
            if (type.startsWith("?")) return bool() ? value(type.substring(1)) : null;
            if (type.startsWith("hex")) {
                for (int i = 3; i < type.length(); i += 2) {
                    if (u8() != Integer.parseInt(type.substring(i, i + 2), 16)) {
                        throw error("Unsupported MCB field encoding");
                    }
                }
                return null;
            }
            switch (type) {
                case "string": return string();
                case "nonempty":
                    String text = string();
                    return text.isEmpty() ? null : text;
                case "bool": return bool();
                case "u8": return u8();
                case "i16": return (short) u16();
                case "i32": return i32();
                case "u32": return Integer.toUnsignedLong(i32());
                case "f32":
                    float number = Float.intBitsToFloat(i32());
                    if (!Float.isFinite(number)) throw error("Non-finite MCB number");
                    return number;
                case "vec3": return array("f32", 3);
                case "strings": return map(false);
                case "components": return map(true);
                case "choice":
                    List<Object> choices = array("TradeItem", length());
                    if (choices.size() == 1) return choices.get(0);
                    Map<String, Object> choice = new LinkedHashMap<>();
                    choice.put("choice", choices);
                    return choice;
                default:
                    String[] fields = records.get(type);
                    if (fields == null) throw error("Unknown MCB schema type");
                    Map<String, Object> result = new LinkedHashMap<>();
                    for (String field : fields) {
                        int separator = field.indexOf('=');
                        String name = field.substring(0, separator);
                        Object value = value(field.substring(separator + 1));
                        if (value != null && !name.equals("-")) result.put(name, value);
                    }
                    return result;
            }
        }

        Map<String, Object> map(boolean hashed) throws IOException {
            Map<String, Object> result = new LinkedHashMap<>();
            int count = hashed ? i32() : length();
            if (count < 0 || count > 100_000 || count > bytes.remaining() / (hashed ? 4 : 2)) {
                throw error("Invalid MCB map size");
            }
            for (int i = 0; i < count; i++) {
                String name;
                String type;
                if (hashed) {
                    int id = i32();
                    String[] component = components.get(id);
                    if (component == null) throw error("Unknown item component 0x" + Integer.toHexString(id));
                    name = component[0];
                    type = component[1];
                } else {
                    name = string();
                    type = "string";
                }
                if (result.containsKey(name)) throw error("Duplicate MCB key");
                result.put(name, value(type));
            }
            return result;
        }
    }

    private static void writeJson(StringBuilder json, Object value) {
        if (value instanceof Map) {
            json.append('{');
            boolean first = true;
            for (Map.Entry<?, ?> field : ((Map<?, ?>) value).entrySet()) {
                if (!first) json.append(',');
                first = false;
                writeJson(json, field.getKey());
                json.append(':');
                writeJson(json, field.getValue());
            }
            json.append('}');
        } else if (value instanceof List) {
            json.append('[');
            boolean first = true;
            for (Object item : (List<?>) value) {
                if (!first) json.append(',');
                first = false;
                writeJson(json, item);
            }
            json.append(']');
        } else if (value instanceof String) {
            json.append('"');
            String string = (String) value;
            for (int i = 0; i < string.length(); i++) {
                char c = string.charAt(i);
                if (c == '"' || c == '\\') json.append('\\').append(c);
                else if (c < 32) json.append(String.format(Locale.ROOT, "\\u%04x", (int) c));
                else json.append(c);
            }
            json.append('"');
        } else {
            json.append(value);
        }
    }
}
