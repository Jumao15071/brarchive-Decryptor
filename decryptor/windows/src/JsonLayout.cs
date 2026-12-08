using System;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

// Based on the Android formatter. Tokens are copied verbatim, including duplicate keys.
internal sealed class JsonLayout
{
    private const string Number = @"-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?";
    private static readonly Regex NumberToken = new Regex(@"\G" + Number, RegexOptions.CultureInvariant);
    private static readonly Regex NumberArray = new Regex(@"\G\[[ \t\r\n]*(" + Number
        + @"(?:[ \t\r\n]*,[ \t\r\n]*" + Number + @")*)[ \t\r\n]*\]", RegexOptions.CultureInvariant);
    private static readonly Regex Comma = new Regex(@"[ \t\r\n]*,[ \t\r\n]*", RegexOptions.CultureInvariant);
    private readonly string source;
    private readonly StringBuilder output = new StringBuilder();
    private readonly CancellationToken token;
    private int index;
    private int column;

    private JsonLayout(string source, CancellationToken token)
    {
        this.source = source;
        this.token = token;
        if (Peek == '\uFEFF')
        {
            output.Append(Peek);
            index++;
        }
    }

    internal static string Format(string source, CancellationToken token)
    {
        var layout = new JsonLayout(source, token);
        layout.Comments(0);
        layout.Value(0);
        layout.Comments(0);
        if (layout.index != source.Length) throw new FormatException("JSON 尾部有多余内容。");
        layout.NewLine();
        return layout.output.ToString();
    }

    private char Peek { get { return index < source.Length ? source[index] : '\0'; } }

    private void Value(int depth)
    {
        token.ThrowIfCancellationRequested();
        if (depth > 128) throw new FormatException("JSON 嵌套过深。");
        switch (Peek)
        {
            case '{': Container(depth, true); break;
            case '[': if (!InlineNumbers()) Container(depth, false); break;
            case '"': CopyString(); break;
            case 't': Literal("true"); break;
            case 'f': Literal("false"); break;
            case 'n': Literal("null"); break;
            default:
                Match match = NumberToken.Match(source, index);
                if (!match.Success) throw new FormatException("JSON 字面量无效。");
                Append(match.Value);
                index += match.Length;
                break;
        }
    }

    private void Container(int depth, bool isObject)
    {
        char close = isObject ? '}' : ']';
        Append(source[index++].ToString());
        SkipSpace();
        if (Peek != close)
        {
            NewLine();
            Comments(depth + 1);
            while (Peek != close)
            {
                Indent(depth + 1);
                if (isObject)
                {
                    CopyString();
                    Comments(depth + 1);
                    Indent(depth + 1);
                    Expect(':');
                    Append(":");
                    Comments(depth + 1);
                    if (column == 0) Indent(depth + 1);
                    else Append(" ");
                }
                Value(depth + 1);
                Comments(depth + 1);
                if (Peek != ',') break;
                index++;
                Indent(depth + 1);
                Append(",");
                NewLine();
                Comments(depth + 1);
            }
            NewLine();
            Indent(depth);
        }
        Expect(close);
        Append(close.ToString());
    }

    private bool InlineNumbers()
    {
        int remaining = 100 - column;
        if (remaining < 3) return false;
        Match match = NumberArray.Match(source, index, Math.Min(source.Length - index, 400));
        if (!match.Success) return false;
        string inline = "[" + Comma.Replace(match.Groups[1].Value, ", ") + "]";
        if (inline.Length > remaining) return false;
        Append(inline);
        index += match.Length;
        return true;
    }

    private void Comments(int depth)
    {
        SkipSpace();
        while (StartsWith("//") || StartsWith("/*"))
        {
            token.ThrowIfCancellationRequested();
            int start = index;
            if (StartsWith("//"))
            {
                index += 2;
                while (index < source.Length && Peek != '\r' && Peek != '\n') index++;
            }
            else
            {
                int end = source.IndexOf("*/", index + 2, StringComparison.Ordinal);
                if (end < 0) throw new FormatException("JSONC 注释未结束。");
                index = end + 2;
            }
            NewLine();
            Indent(depth);
            Append(source.Substring(start, index - start));
            NewLine();
            SkipSpace();
        }
    }

    private void CopyString()
    {
        int start = index;
        Expect('"');
        while (index < source.Length)
        {
            char character = source[index++];
            if (character == '"')
            {
                Append(source.Substring(start, index - start));
                return;
            }
            if (character < 0x20) break;
            if (character != '\\') continue;
            char escape = Peek;
            if (escape == 'u')
            {
                index++;
                for (int digit = 0; digit < 4; digit++)
                {
                    if ("0123456789abcdefABCDEF".IndexOf(Peek) < 0)
                        throw new FormatException("JSON Unicode 转义无效。");
                    index++;
                }
            }
            else
            {
                if ("\"\\/bfnrt".IndexOf(escape) < 0) break;
                index++;
            }
        }
        throw new FormatException("JSON 字符串无效。");
    }

    private bool StartsWith(string value)
    {
        return index <= source.Length - value.Length &&
            string.CompareOrdinal(source, index, value, 0, value.Length) == 0;
    }

    private void Literal(string value)
    {
        if (!StartsWith(value)) throw new FormatException("JSON 字面量无效。");
        Append(value);
        index += value.Length;
    }

    private void Expect(char expected)
    {
        if (Peek != expected) throw new FormatException("JSON 缺少 " + expected);
        index++;
    }

    private void SkipSpace()
    {
        while (Peek == ' ' || Peek == '\n' || Peek == '\r' || Peek == '\t') index++;
    }

    private void Indent(int depth)
    {
        if (column == 0 && depth > 0) Append(new string(' ', depth * 2));
    }

    private void NewLine()
    {
        if (column != 0) Append("\n");
    }

    private void Append(string value)
    {
        if (output.Length + value.Length > 16 * 1024 * 1024)
            throw new FormatException("格式化后的 JSON 过大。");
        output.Append(value);
        int lastBreak = value.LastIndexOf('\n');
        column = lastBreak < 0 ? column + value.Length : value.Length - lastBreak - 1;
    }
}
