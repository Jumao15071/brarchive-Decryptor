package org.bedrockarchive.mobile;

import java.util.regex.Matcher;
import java.util.regex.Pattern;

/** Formats JSON and JSONC while retaining the spelling and order of source tokens. */
final class JsonLayout {
    private static final String NUM = "-?(?:0|[1-9][0-9]*)(?:\\.[0-9]+)?(?:[eE][+-]?[0-9]+)?";
    private static final Pattern NUMBER = Pattern.compile(NUM);
    private static final Pattern NUMBERS = Pattern.compile(
            "\\[\\s*(" + NUM + "(?:\\s*,\\s*" + NUM + ")*)\\s*\\]");
    private final String source;
    private final StringBuilder output = new StringBuilder();
    private final Runnable check;
    private int index;
    private int column;

    private JsonLayout(String source, Runnable check) {
        this.source = source;
        this.check = check;
        if (source.startsWith("\uFEFF")) index++;
    }

    static String format(String source, Runnable check) {
        JsonLayout formatter = new JsonLayout(source, check);
        formatter.comments(0);
        formatter.value(0);
        formatter.comments(0);
        if (formatter.index != source.length()) throw new IllegalArgumentException("JSON 尾部有多余内容");
        formatter.newline();
        return formatter.output.toString();
    }

    private void value(int depth) {
        check.run();
        if (depth > 128) throw new IllegalArgumentException("JSON 嵌套过深");
        switch (peek()) {
            case '{':
                container(depth, true);
                break;
            case '[':
                if (!inlineNumbers()) container(depth, false);
                break;
            case '"':
                string();
                break;
            case 't':
                literal("true");
                break;
            case 'f':
                literal("false");
                break;
            case 'n':
                literal("null");
                break;
            default:
                token(NUMBER);
        }
    }

    private void container(int depth, boolean object) {
        char close = object ? '}' : ']';
        append(source.substring(index, ++index));
        skipSpace();
        if (peek() != close) {
            newline();
            comments(depth + 1);
            while (peek() != close) {
                indent(depth + 1);
                if (object) {
                    string();
                    comments(depth + 1);
                    indent(depth + 1);
                    expect(':');
                    append(":");
                    comments(depth + 1);
                    if (column == 0) indent(depth + 1);
                    else append(" ");
                }
                value(depth + 1);
                comments(depth + 1);
                if (peek() != ',') break;
                index++;
                indent(depth + 1);
                append(",");
                newline();
                comments(depth + 1);
            }
            newline();
            indent(depth);
        }
        expect(close);
        append(String.valueOf(close));
    }

    private boolean inlineNumbers() {
        int remaining = 100 - column;
        if (remaining < 3) return false;
        Matcher match = NUMBERS.matcher(source);
        // Bound lookahead even when an input array has unusually long whitespace.
        match.region(index, index + Math.min(source.length() - index, 400));
        if (!match.lookingAt()) return false;
        String inline = "[" + String.join(", ", match.group(1).split("\\s*,\\s*")) + "]";
        if (inline.length() > remaining) return false;
        append(inline);
        index = match.end();
        return true;
    }

    private void comments(int depth) {
        skipSpace();
        while (source.startsWith("//", index) || source.startsWith("/*", index)) {
            check.run();
            int start = index;
            if (source.startsWith("//", index)) {
                index += 2;
                while (index < source.length() && peek() != '\r' && peek() != '\n') index++;
            } else {
                int end = source.indexOf("*/", index + 2);
                if (end < 0) throw new IllegalArgumentException("JSONC 注释未结束");
                index = end + 2;
            }
            newline();
            indent(depth);
            append(source.substring(start, index));
            newline();
            skipSpace();
        }
    }

    private void token(Pattern pattern) {
        Matcher match = pattern.matcher(source).region(index, source.length());
        if (!match.lookingAt()) throw new IllegalArgumentException("JSON 字面量无效");
        append(match.group());
        index = match.end();
    }

    private void string() {
        int start = index;
        expect('"');
        while (index < source.length()) {
            char character = source.charAt(index++);
            if (character == '"') {
                append(source.substring(start, index));
                return;
            }
            if (character < 0x20) break;
            if (character != '\\') continue;
            char escape = peek();
            if (escape == 'u') {
                index++;
                for (int digit = 0; digit < 4; digit++) {
                    if ("0123456789abcdefABCDEF".indexOf(peek()) < 0) {
                        throw new IllegalArgumentException("JSON Unicode 转义无效");
                    }
                    index++;
                }
            } else {
                if ("\"\\/bfnrt".indexOf(escape) < 0) break;
                index++;
            }
        }
        throw new IllegalArgumentException("JSON 字符串无效");
    }

    private void literal(String value) {
        if (!source.startsWith(value, index)) throw new IllegalArgumentException("JSON 字面量无效");
        index += value.length();
        append(value);
    }

    private void expect(char value) {
        if (peek() != value) throw new IllegalArgumentException("JSON 缺少 " + value);
        index++;
    }

    private char peek() {
        return index < source.length() ? source.charAt(index) : '\0';
    }

    private void skipSpace() {
        while (peek() == ' ' || peek() == '\n' || peek() == '\r' || peek() == '\t') index++;
    }

    private void indent(int depth) {
        if (column != 0) return;
        for (int step = 0; step < depth; step++) append("  ");
    }

    private void newline() {
        if (column != 0) append("\n");
    }

    private void append(String value) {
        if (output.length() + value.length() > 16 * 1024 * 1024) {
            throw new IllegalArgumentException("格式化后的 JSON 过大");
        }
        output.append(value);
        int lastBreak = value.lastIndexOf('\n');
        column = lastBreak < 0 ? column + value.length() : value.length() - lastBreak - 1;
    }
}
