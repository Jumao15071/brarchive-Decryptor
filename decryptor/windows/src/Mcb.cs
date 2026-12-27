using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Web.Script.Serialization;

internal sealed class Mcb
{
    internal static readonly Mcb Schema = new Mcb(Assembly.GetExecutingAssembly().GetManifestResourceStream("mcb-schema.txt"));
    private readonly Dictionary<string, string> roots = new Dictionary<string, string>(StringComparer.Ordinal);
    private readonly Dictionary<uint, string[]> components = new Dictionary<uint, string[]>();
    private readonly Dictionary<string, string[]> records = new Dictionary<string, string[]>(StringComparer.Ordinal);



    internal Mcb(Stream schema)
    {
        using (var reader = new StreamReader(schema, Archive.Utf8))
        {
            for (string line; (line = reader.ReadLine()) != null;)
            {
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                string[] words = line.Split(' ');
                switch (words[0])
                {
                    case "root":
                        roots.Add(words[1] + " " + words[2], words[3]);
                        break;
                    case "component":
                        components.Add(Hash(words[1]), new[] { words[1], words[2] });
                        break;
                    case "record":
                        records.Add(words[1], words.Skip(2).ToArray());
                        break;
                    default:
                        throw new InvalidDataException("Invalid MCB schema");
                }
            }
        }
    }

    internal static bool HasMagic(byte[] bytes)
    {
        return bytes.Length >= 4 && bytes[0] == 0x7f
            && bytes[1] == 'M' && bytes[2] == 'C' && bytes[3] == 'B';
    }

    internal static bool IsFile(string path)
    {
        return path.EndsWith(".mcb", StringComparison.OrdinalIgnoreCase);
    }

    // Framework JavaScriptSerializer normalizes IEEE negative zero to 0.
    // Preserve the sign and enough digits to read back the original binary number.
    private static void WriteJson(System.Text.StringBuilder b, object value, JavaScriptSerializer serializer)
    {
        if (value is float || value is double)
        {
            double n = Convert.ToDouble(value, CultureInfo.InvariantCulture);
            if (n == 0 && BitConverter.DoubleToInt64Bits(n) < 0) b.Append("-0.0");
            else b.Append(((IFormattable)value).ToString("R", CultureInfo.InvariantCulture));
            return;
        }
        var map = value as IDictionary<string, object>;
        var list = value as System.Collections.IEnumerable;
        bool first = true;
        if (map != null)
        {
            b.Append('{');
            foreach (var pair in map)
            {
                if (!first) b.Append(',');
                first = false;
                b.Append(serializer.Serialize(pair.Key)).Append(':');
                WriteJson(b, pair.Value, serializer);
            }
            b.Append('}');
        }
        else if (list != null && !(value is string))
        {
            b.Append('[');
            foreach (object child in list)
            {
                if (!first) b.Append(',');
                first = false;
                WriteJson(b, child, serializer);
            }
            b.Append(']');
        }
        else b.Append(serializer.Serialize(value));
    }
    internal string Decode(byte[] source, CancellationToken token, Schemas external, bool pretty = true)
    {
        if (!HasMagic(source)) throw new InvalidDataException("Invalid MCB header");
        using (var reader = new Reader(this, source, token))
        {
            string version = string.Format(CultureInfo.InvariantCulture, "{0}.{1}.{2}",
                reader.ReadUInt16(), reader.ReadUInt16(), reader.ReadUInt16());
            string prerelease = reader.Text();
            string metadata = reader.Text();
            if (version == "9999.9999.9999" && prerelease == "beta" && metadata == "") version="beta";
            else if (prerelease.Length != 0) version += "-" + prerelease;
            string layoutVersion = version;
            if (metadata.Length != 0) version += "+" + metadata;
            string key = reader.Text();
            if (external == null) throw new InvalidOperationException(Strings.Get("choose_version"));
            var output = new Dictionary<string, object>(StringComparer.Ordinal);
            if (key != "tiers") output.Add("format_version", version);
            output.Add(key, external.decode(reader,key,layoutVersion));
            if (reader.Remaining != 0) throw reader.Error("Trailing bytes: "+key+" "+version);
            var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var buffer = new System.Text.StringBuilder();
            WriteJson(buffer, output, serializer);
            string json = buffer.ToString();
            return pretty ? JsonLayout.Format(json, token) : json;
        }
    }

    internal static uint Hash(string key)
    {
        uint value = 0x811c9dc5;
        foreach (byte b in Archive.Utf8.GetBytes(key)) value = unchecked((value ^ b) * 0x01000193);
        return value;
    }

    internal sealed class Reader : BinaryReader
    {
        private readonly Mcb schema;
        private readonly CancellationToken token;

        internal Reader(Mcb schema, byte[] source, CancellationToken token)
            : base(new MemoryStream(source, false), Archive.Utf8)
        {
            BaseStream.Position = 4;
            this.schema = schema;
            this.token = token;
        }

        internal long Remaining { get { return BaseStream.Length - BaseStream.Position; } }

        internal InvalidDataException Error(string reason)
        {
            return new InvalidDataException(reason + " (MCB byte " + BaseStream.Position + ")");
        }

        internal void checkNow() { token.ThrowIfCancellationRequested(); }

        internal string mapKey(string kind) {
            if(kind=="float") return ((float)numeric(kind)).ToString("R",CultureInfo.InvariantCulture);
            if(kind!="int32") throw Error("Unknown key type "+kind);
            return ReadInt32().ToString(CultureInfo.InvariantCulture);
        }

        internal object numeric(string kind) {
            switch(kind) {
                case "int8": return ReadSByte();
                case "uint8": return ReadByte();
                case "int16": return ReadInt16();
                case "uint16": return ReadUInt16();
                case "int32": return ReadInt32();
                case "uint32": return ReadUInt32();
                case "float": return Value("f32");
                case "double":
                    double d=ReadDouble();
                    if(double.IsNaN(d) || double.IsInfinity(d)) throw Error("Invalid double");
                    return d;
                case "int64":
                    long n=ReadInt64();
                    if(n>9007199254740991L || n< -9007199254740991L) return n.ToString(CultureInfo.InvariantCulture);
                    return n;
                case "uint64":
                    ulong u=ReadUInt64();
                    if(u>9007199254740991UL) return u.ToString(CultureInfo.InvariantCulture);
                    return u;
                default: throw Error("Unknown x-underlying-type "+kind);
            }
        }

        internal bool Bool()
        {
            byte value = ReadByte();
            if (value > 1) throw Error("Invalid boolean");
            return value == 1;
        }

        internal int Length()
        {
            long value = 0;
            for (int shift = 0; shift < 35; shift += 7)
            {
                byte next = ReadByte();
                value |= (long)(next & 127) << shift;
                if ((next & 128) == 0)
                {
                    if (value > Remaining) throw Error("MCB length exceeds remaining bytes");
                    return (int)value;
                }
            }
            throw Error("Invalid MCB length");
        }

        internal string Text()
        {
            return Archive.Utf8.GetString(ReadBytes(Length()));
        }

        private List<object> Array(string type, int count)
        {
            if (count > 100000) throw Error("MCB array too large");
            var values = new List<object>();
            for (int i = 0; i < count; i++) values.Add(Value(type));
            return values;
        }

        internal object Value(string type)
        {
            token.ThrowIfCancellationRequested();
            if (type.StartsWith("*", StringComparison.Ordinal)) return Array(type.Substring(1), Length());
            if (type.StartsWith("?", StringComparison.Ordinal)) return Bool() ? Value(type.Substring(1)) : null;
            if (type.StartsWith("hex", StringComparison.Ordinal))
            {
                for (int i = 3; i < type.Length; i += 2)
                {
                    if (ReadByte() != byte.Parse(type.Substring(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture))
                        throw Error("Unsupported MCB field encoding");
                }
                return null;
            }
            switch (type)
            {
                case "string": return Text();
                case "nonempty":
                    string text = Text();
                    return text.Length == 0 ? null : text;
                case "bool": return Bool();
                case "u8": return ReadByte();
                case "i16": return ReadInt16();
                case "i32": return ReadInt32();
                case "u32": return ReadUInt32();
                case "f32":
                    float number = ReadSingle();
                    if (float.IsNaN(number) || float.IsInfinity(number)) throw Error("Non-finite MCB number");
                    return number;
                case "vec3": return Array("f32", 3);
                case "strings": return Map(false);
                case "components": return Map(true);
                case "choice":
                    List<object> choices = Array("TradeItem", Length());
                    if (choices.Count == 1) return choices[0];
                    return new Dictionary<string, object> { { "choice", choices } };
                default:
                    string[] fields;
                    if (!schema.records.TryGetValue(type, out fields)) throw Error("Unknown MCB schema type");
                    var result = new Dictionary<string, object>(StringComparer.Ordinal);
                    foreach (string field in fields)
                    {
                        int separator = field.IndexOf('=');
                        string name = field.Substring(0, separator);
                        object value = Value(field.Substring(separator + 1));
                        if (value != null && name != "-") result.Add(name, value);
                    }
                    return result;
            }
        }

        private Dictionary<string, object> Map(bool hashed)
        {
            var result = new Dictionary<string, object>(StringComparer.Ordinal);
            int count = hashed ? ReadInt32() : Length();
            if (count < 0 || count > 100000 || count > Remaining / (hashed ? 4 : 2))
                throw Error("Invalid MCB map size");
            for (int i = 0; i < count; i++)
            {
                string name;
                string type;
                if (hashed)
                {
                    uint id = ReadUInt32();
                    string[] component;
                    if (!schema.components.TryGetValue(id, out component))
                        throw Error("Unknown item component 0x" + id.ToString("x", CultureInfo.InvariantCulture));
                    name = component[0];
                    type = component[1];
                }
                else
                {
                    name = Text();
                    type = "string";
                }
                if (result.ContainsKey(name)) throw Error("Duplicate MCB key");
                result.Add(name, Value(type));
            }
            return result;
        }
    }
}
