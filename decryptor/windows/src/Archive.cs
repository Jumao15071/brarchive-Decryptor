using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

// Bedrock Archive v1, based on the brarchive v0.5.0 specification.
internal static class Archive
{
    internal const string UpstreamVersion = "v0.5.0";
    internal const string UpstreamUrl = "https://github.com/bedrock-crustaceans/brarchive";
    internal const string Extension = ".brarchive";
    internal const string Marker = "__brarchive";
    internal static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

    internal struct Entry
    {
        internal long Offset;
        internal long Length;
    }

    internal static Dictionary<string, Entry> Read(Stream stream, CancellationToken token)
    {
        using (var reader = new BinaryReader(stream, Utf8, true))
        {
            long first = stream.Position;
            if (stream.Length - first < 16 || reader.ReadUInt64() != 0x267052A0B125277DUL)
                throw new InvalidDataException(Strings.Get("bad_archive_header"));
            uint count = reader.ReadUInt32();
            if (reader.ReadUInt32() != 1)
                throw new InvalidDataException(Strings.Get("bad_archive_header"));
            long content = first + 16 + 256L * count;
            if (content > stream.Length)
                throw new InvalidDataException(Strings.Get("bad_archive_table"));

            var entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
            byte[] name = new byte[247];
            for (uint i = 0; i < count; i++)
            {
                token.ThrowIfCancellationRequested();
                int length = reader.ReadByte();
                if (length > name.Length || reader.Read(name, 0, name.Length) != name.Length)
                    throw new InvalidDataException(Strings.Get("bad_archive_name"));
                string path = Utf8.GetString(name, 0, length);
                Paths.Validate(path);
                long offset = content + reader.ReadUInt32();
                long size = reader.ReadUInt32();
                if (offset > stream.Length - size)
                    throw new InvalidDataException(Strings.Get("bad_archive_range"));
                entries[path] = new Entry { Offset = offset, Length = size };
            }
            return entries;
        }
    }

    internal static bool IsArchive(string path)
    {
        return path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);
    }

    internal static string Prefix(string path)
    {
        string stem = path.Substring(0, path.Length - Extension.Length);
        string[] parts = stem.Split('/');
        int marker = Array.FindLastIndex(parts, p => p.Equals(Marker, StringComparison.OrdinalIgnoreCase));
        if (marker < 0 || marker == parts.Length - 1) return Paths.Validate(stem);
        if (marker == parts.Length - 2 && parts[marker + 1] == "__root__")
            return string.Join("/", parts, 0, marker);
        string pack = string.Join("/", parts, 0, marker);
        string relative = string.Join("/", parts, marker + 1, parts.Length - marker - 1);
        return Paths.Validate(pack.Length == 0 ? relative : pack + "/" + relative);
    }
}

internal static class Paths
{
    private static readonly char[] Invalid = Path.GetInvalidFileNameChars();
    private static readonly HashSet<string> Devices = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        "COM¹", "COM²", "COM³", "LPT¹", "LPT²", "LPT³"
    };

    internal static string Validate(string path)
    {
        foreach (string part in path.Split('/'))
        {
            if (part.Length == 0 || part.Length > 255 || part.IndexOfAny(Invalid) >= 0 ||
                part.EndsWith(".", StringComparison.Ordinal) || part.EndsWith(" ", StringComparison.Ordinal) ||
                Devices.Contains(part.Split('.')[0].TrimEnd(' ')))
                throw new InvalidDataException(Strings.Get("bad_path", path));
        }
        return path;
    }
}
