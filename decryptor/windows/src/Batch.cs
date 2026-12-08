using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

internal sealed class Batch
{
    private const int JsonLimit = 4 * 1024 * 1024;
    private readonly CancellationToken token;
    private readonly bool format;
    private readonly Action<int, int, string> progress;
    private readonly Stopwatch progressClock = Stopwatch.StartNew();
    private readonly byte[] buffer = new byte[64 * 1024];
    private readonly Dictionary<string, byte[]> files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly Result result = new Result();
    private string conflictRoot = "_conflicts";

    internal sealed class Result
    {
        internal int Archives, Failed, Extracted, Copied, Formatted, FormatSkipped, Conflicts;
        internal readonly List<string> Problems = new List<string>();

        internal string Summary()
        {
            return string.Join("\n",
                Strings.Get("summary_archives", Archives - Failed, Archives),
                Strings.Get("summary_files", Extracted, Copied),
                Strings.Get("summary_format", Formatted, FormatSkipped),
                Strings.Get("summary_conflicts", Conflicts));
        }
    }

    private sealed class Item
    {
        internal string Path;
        internal Func<Stream> Open;
    }

    internal Batch(bool format, CancellationToken token, Action<int, int, string> progress)
    {
        this.format = format;
        this.token = token;
        this.progress = progress;
    }

    internal Result Run(string source, string destination)
    {
        source = Path.GetFullPath(source);
        destination = Path.GetFullPath(destination);
        if (!destination.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            throw new IOException(Strings.Get("zip_extension"));
        if (File.Exists(destination) || Directory.Exists(destination))
            throw new IOException(Strings.Get("output_exists"));

        if (Directory.Exists(source))
        {
            string root = source.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (destination.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new IOException(Strings.Get("output_inside_source"));
            return Write(ReadFolder(root), destination);
        }
        if (!source.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || !File.Exists(source))
            throw new IOException(Strings.Get("invalid_source"));
        using (var input = File.OpenRead(source))
        using (var zip = new ZipArchive(input, ZipArchiveMode.Read))
            return Write(ReadZip(zip), destination);
    }

    private List<Item> ReadFolder(string root)
    {
        var items = new List<Item>();
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            foreach (string full in Directory.EnumerateFileSystemEntries(pending.Pop()))
            {
                token.ThrowIfCancellationRequested();
                FileAttributes attributes = File.GetAttributes(full);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException(Strings.Get("source_link", full));
                string path = Paths.Validate(full.Substring(root.Length).Replace(Path.DirectorySeparatorChar, '/'));
                bool directory = (attributes & FileAttributes.Directory) != 0;
                if (directory) pending.Push(full);
                items.Add(new Item { Path = path, Open = directory ? (Func<Stream>)null : () => File.OpenRead(full) });
            }
        }
        return items;
    }

    private List<Item> ReadZip(ZipArchive zip)
    {
        var items = new List<Item>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            token.ThrowIfCancellationRequested();
            string name = entry.FullName;
            bool directory = name.EndsWith("/", StringComparison.Ordinal);
            string path = Paths.Validate(directory ? name.Substring(0, name.Length - 1) : name);
            if (!seen.Add(path)) throw new InvalidDataException(Strings.Get("duplicate_zip", path));
            items.Add(new Item { Path = path, Open = directory ? (Func<Stream>)null : entry.Open });
        }
        return items;
    }

    private Result Write(List<Item> items, string destination)
    {
        items.Sort((left, right) => StringComparer.Ordinal.Compare(left.Path, right.Path));
        var archives = new List<Item>();
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Item item in items)
        {
            token.ThrowIfCancellationRequested();
            roots.Add(item.Path.Split('/')[0]);
            if (item.Open != null && Archive.IsArchive(item.Path))
            {
                archives.Add(item);
                // Reserve the first output segment, even when the archive later fails.
                string top = item.Path.Split('/')[0];
                if (Archive.IsArchive(top)) roots.Add(top.Substring(0, top.Length - Archive.Extension.Length));
            }
        }
        if (archives.Count == 0) throw new InvalidDataException(Strings.Get("no_archives"));
        for (int suffix = 2; roots.Contains(conflictRoot); suffix++) conflictRoot = "_conflicts_" + suffix;
        result.Archives = archives.Count;
        string temporary = Path.Combine(Path.GetDirectoryName(destination), ".brarchive-" + Guid.NewGuid().ToString("N") + ".tmp");
        bool created = false;
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                using (var zip = new ZipArchive(output, ZipArchiveMode.Create))
                {
                    int done = 0;
                    foreach (Item item in items)
                    {
                        token.ThrowIfCancellationRequested();
                        if (item.Open == null)
                        {
                            if (!item.Path.Split('/').Contains(Archive.Marker, StringComparer.OrdinalIgnoreCase))
                                AddDirectory(zip, item.Path);
                        }
                        else if (!Archive.IsArchive(item.Path))
                        {
                            using (Stream input = item.Open())
                                WriteFile(zip, item.Path, input, -1, format);
                            result.Copied++;
                        }
                        else continue;
                        Report(++done, items.Count, item.Path);
                    }
                    foreach (Item item in archives)
                    {
                        token.ThrowIfCancellationRequested();
                        Unpack(zip, item);
                        Report(++done, items.Count, item.Path);
                    }
                    if (result.Failed == result.Archives)
                        throw new InvalidDataException(Strings.Get("all_failed") + "\n" + string.Join("\n", result.Problems));
                }
            }
            token.ThrowIfCancellationRequested();
            File.Move(temporary, destination);
            created = false;
            return result;
        }
        finally
        {
            if (created) File.Delete(temporary);
        }
    }

    private void Report(int done, int total, string path)
    {
        if (progress != null && (done == total || progressClock.ElapsedMilliseconds >= 100))
        {
            progress(done, total, path);
            progressClock.Restart();
        }
    }

    private void Unpack(ZipArchive zip, Item item)
    {
        Stream input = null;
        Stream staged = null;
        try
        {
            string prefix;
            Dictionary<string, Archive.Entry> entries;
            try
            {
                prefix = Archive.Prefix(item.Path);
                input = item.Open();
                if (!input.CanSeek)
                {
                    string temp = Path.Combine(Path.GetTempPath(), "brarchive-" + Guid.NewGuid().ToString("N") + ".tmp");
                    staged = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None,
                        buffer.Length, FileOptions.DeleteOnClose);
                    Transfer(input, staged, -1);
                    staged.Position = 0;
                }
                entries = Archive.Read(staged ?? input, token);
            }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is InvalidDataException || ex is System.Text.DecoderFallbackException)) throw;
                result.Failed++;
                if (result.Problems.Count < 30) result.Problems.Add(item.Path + " · " + ex.Message);
                return;
            }
            Stream archive = staged ?? input;
            foreach (var pair in entries)
            {
                token.ThrowIfCancellationRequested();
                string path = prefix.Length == 0 ? pair.Key : prefix + "/" + pair.Key;
                Archive.Entry entry = pair.Value;
                byte[] existing;
                archive.Position = entry.Offset;
                if (files.TryGetValue(path, out existing) &&
                    (entry.Length == 0 || existing.SequenceEqual(Transfer(archive, null, entry.Length)))) continue;
                bool conflict = existing != null || IsBlocked(path);
                if (conflict)
                {
                    path = ConflictPath(path);
                    result.Conflicts++;
                }
                archive.Position = entry.Offset;
                WriteFile(zip, path, archive, entry.Length, format && !conflict);
                result.Extracted++;
            }
        }
        finally
        {
            if (staged != null) staged.Dispose();
            if (input != null) input.Dispose();
        }
    }

    private string ConflictPath(string path)
    {
        if (files.ContainsKey(conflictRoot))
        {
            for (int suffix = 2; ; suffix++)
            {
                string root = "_conflicts_" + suffix;
                if (files.ContainsKey(root) || directories.Contains(root)) continue;
                conflictRoot = root;
                break;
            }
        }
        string candidate = conflictRoot + "/" + path;
        if (!files.ContainsKey(candidate) && !IsBlocked(candidate)) return candidate;
        string name = path.Substring(path.LastIndexOf('/') + 1);
        for (int number = result.Conflicts + 1; ; number++)
        {
            string prefix = number + "-";
            int length = Math.Min(name.Length, 255 - prefix.Length);
            if (char.IsHighSurrogate(name[length - 1])) length--;
            candidate = conflictRoot + "/" + prefix + name.Substring(0, length).TrimEnd('.', ' ');
            if (!files.ContainsKey(candidate) && !IsBlocked(candidate)) return candidate;
        }
    }

    private static IEnumerable<string> Parents(string path)
    {
        for (int slash = path.LastIndexOf('/'); slash >= 0; slash = path.LastIndexOf('/', slash - 1))
            yield return path.Substring(0, slash);
    }

    private bool IsBlocked(string path)
    {
        return directories.Contains(path) || Parents(path).Any(files.ContainsKey);
    }

    private void AddDirectory(ZipArchive zip, string path)
    {
        if (files.ContainsKey(path) || Parents(path).Any(files.ContainsKey))
            throw new InvalidDataException(Strings.Get("directory_conflict", path));
        if (directories.Add(path)) zip.CreateEntry(path + "/");
        directories.UnionWith(Parents(path));
    }

    private void WriteFile(ZipArchive zip, string path, Stream input, long length, bool pretty)
    {
        if (files.ContainsKey(path) || IsBlocked(path))
            throw new InvalidDataException(Strings.Get("output_conflict", path));
        directories.UnionWith(Parents(path));
        using (Stream output = zip.CreateEntry(path, CompressionLevel.Fastest).Open())
        {
            bool json = path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".jsonc", StringComparison.OrdinalIgnoreCase);
            if (pretty && json && length <= JsonLimit)
                files.Add(path, FormatJson(input, output, length));
            else
            {
                if (pretty && json) result.FormatSkipped++;
                files.Add(path, Transfer(input, output, length));
            }
        }
    }

    private byte[] FormatJson(Stream input, Stream output, long length)
    {
        using (var memory = new MemoryStream())
        using (var hash = SHA256.Create())
        {
            long limit = length >= 0 ? length : JsonLimit + 1L;
            while (memory.Length < limit)
            {
                token.ThrowIfCancellationRequested();
                int read = input.Read(buffer, 0, (int)Math.Min(buffer.Length, limit - memory.Length));
                if (read == 0)
                {
                    if (length >= 0) throw new EndOfStreamException();
                    break;
                }
                memory.Write(buffer, 0, read);
            }
            byte[] bytes = memory.ToArray();
            if (bytes.Length > JsonLimit)
            {
                hash.TransformBlock(bytes, 0, bytes.Length, null, 0);
                output.Write(bytes, 0, bytes.Length);
                result.FormatSkipped++;
                return Transfer(input, output, -1, hash);
            }
            byte[] formatted = bytes;
            bool mcb = bytes.Length >= 4 && bytes[0] == 0x7f && bytes[1] == 'M' && bytes[2] == 'C' && bytes[3] == 'B';
            if (bytes.Length > 0 && !mcb)
            {
                try
                {
                    formatted = Archive.Utf8.GetBytes(JsonLayout.Format(Archive.Utf8.GetString(bytes), token));
                    result.Formatted++;
                }
                catch (ArgumentException) { result.FormatSkipped++; }
                catch (FormatException) { result.FormatSkipped++; }
            }
            output.Write(formatted, 0, formatted.Length);
            return hash.ComputeHash(bytes);
        }
    }

    private byte[] Transfer(Stream input, Stream output, long length)
    {
        using (var hash = SHA256.Create()) return Transfer(input, output, length, hash);
    }

    private byte[] Transfer(Stream input, Stream output, long length, HashAlgorithm hash)
    {
        long remaining = length;
        while (remaining != 0)
        {
            token.ThrowIfCancellationRequested();
            int count = remaining < 0 ? buffer.Length : (int)Math.Min(buffer.Length, remaining);
            int read = input.Read(buffer, 0, count);
            if (read == 0)
            {
                if (remaining > 0) throw new EndOfStreamException();
                break;
            }
            if (output != null) output.Write(buffer, 0, read);
            hash.TransformBlock(buffer, 0, read, null, 0);
            if (remaining > 0) remaining -= read;
        }
        hash.TransformFinalBlock(buffer, 0, 0);
        return hash.Hash;
    }
}
