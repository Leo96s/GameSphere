using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using GameSphere_desktop.Saves;

namespace GameSphere_desktop.Copies;

/// <summary>What the comment of a zip says of the copy, so that it can be listed again without the index.</summary>
internal sealed record CopyManifest(
    int Version, Guid Id, string Subject, CopyKind Kind, Guid Game, string Name, string? From, DateTimeOffset TakenAt);

/// <summary>The disk has no room for the copy.</summary>
internal sealed class NoSpaceException() : IOException("Not enough space for the copy.");

/// <summary>Writes a folder or a file into a zip that is verified before it counts. Never writes in what it copies.</summary>
internal static class CopyArchive
{
    public const long SpareBytes = 500L * 1024 * 1024;
    private const int BufferSize = 128 * 1024;
    private static readonly JsonSerializerOptions Format = new(JsonSerializerDefaults.Web);

    /// <param name="source">The folder of a world, or one file.</param>
    /// <param name="target">A file that does not exist yet.</param>
    /// <param name="freeSpace">What is free in the disk of the target.</param>
    /// <param name="progress">From 0 to 100.</param>
    /// <exception cref="IOException">A link, a file that changed, or a failure of the disk. The target is deleted.</exception>
    public static void Write(
        string source, string target, CopyManifest manifest, long freeSpace, Action<int> progress, CancellationToken cancellationToken)
    {
        var before = List(source);
        var total = before.Sum(item => item.Value.Length);
        if (freeSpace < total + SpareBytes)
        {
            throw new NoSpaceException();
        }

        var done = 0L;
        void Advance(long read)
        {
            done += read;
            // Once to write and once to read back.
            progress(total == 0 ? 99 : (int)Math.Min(99, done * 50 / total));
        }

        var isWhole = false;
        try
        {
            var hashes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            using (var file = new FileStream(target, options))
            {
                using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
                {
                    zip.Comment = JsonSerializer.Serialize(manifest, Format);
                    foreach (var (name, item) in before.OrderBy(item => item.Key, StringComparer.Ordinal))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var entry = zip.CreateEntry(name, CompressionLevel.Fastest);
                        if (item.Path is null)
                        {
                            continue;
                        }

                        if (item.ChangedAt.Year is >= 1980 and < 2100)
                        {
                            // A zip keeps the local time, which is what whoever extracts it reads.
                            entry.LastWriteTime = new DateTimeOffset(item.ChangedAt).ToLocalTime();
                        }

                        using var into = entry.Open();
                        // An empty one is not opened: it may be a pipe, which would never answer.
                        hashes[name] = item.Length == 0 ? SHA256.HashData([]) : Copy(item.Path, into, Advance, cancellationToken);
                    }
                }

                file.Flush(flushToDisk: true);
            }

            Verify(target, before.Count, hashes, Advance, cancellationToken);
            var after = List(source);
            if (after.Count != before.Count || before.Any(item => !after.TryGetValue(item.Key, out var now) || now != item.Value))
            {
                throw new IOException("The files changed while they were copied.");
            }

            isWhole = true;
        }
        finally
        {
            if (!isWhole)
            {
                File.Delete(target);
            }
        }
    }

    /// <summary>Null when the file is not a copy made by the app.</summary>
    public static CopyManifest? ReadManifest(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        if (string.IsNullOrEmpty(zip.Comment))
        {
            return null;
        }

        var manifest = JsonSerializer.Deserialize<CopyManifest>(zip.Comment, Format);
        return manifest is { Version: 1, Subject: not null, Name: not null } && manifest.Id != Guid.Empty ? manifest : null;
    }

    private static byte[] Copy(string path, Stream into, Action<long> advance, CancellationToken cancellationToken)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Pump(file, into, advance, cancellationToken);
    }

    private static byte[] Pump(Stream from, Stream into, Action<long> advance, CancellationToken cancellationToken)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[BufferSize];
        for (var read = from.Read(buffer); read > 0; read = from.Read(buffer))
        {
            cancellationToken.ThrowIfCancellationRequested();
            hash.AppendData(buffer, 0, read);
            into.Write(buffer, 0, read);
            advance(read);
        }

        return hash.GetHashAndReset();
    }

    private static void Verify(
        string target, int entries, Dictionary<string, byte[]> hashes, Action<long> advance, CancellationToken cancellationToken)
    {
        using var zip = ZipFile.OpenRead(target);
        if (zip.Entries.Count != entries)
        {
            throw new IOException("The copy does not have every file.");
        }

        foreach (var entry in zip.Entries.Where(entry => !entry.FullName.EndsWith('/')))
        {
            using var content = entry.Open();
            if (!hashes.TryGetValue(entry.FullName, out var hash)
                || !Pump(content, Stream.Null, advance, cancellationToken).AsSpan().SequenceEqual(hash))
            {
                throw new IOException("The copy is not equal to the files.");
            }
        }
    }

    /// <summary>
    /// The files, by their name in the zip, inside one folder with the name of the source; and the empty folders, whose name
    /// ends with a slash.
    /// </summary>
    private static Dictionary<string, Item> List(string source)
    {
        if (!SaveRules.IsWithoutLinks(source))
        {
            throw new IOException("A link is not copied.");
        }

        var items = new Dictionary<string, Item>(StringComparer.Ordinal);
        if (File.Exists(source))
        {
            var file = new FileInfo(source);
            items[file.Name] = new Item(source, file.Length, file.LastWriteTimeUtc);
            return items;
        }

        var everything = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false };
        var folders = new Stack<(DirectoryInfo Folder, string Name)>([(new DirectoryInfo(source), Path.GetFileName(source) + "/")]);
        while (folders.TryPop(out var next))
        {
            var isEmpty = true;
            foreach (var entry in next.Folder.EnumerateFileSystemInfos("*", everything))
            {
                isEmpty = false;
                // A link could bring in anything of the PC.
                if (entry.LinkTarget is not null)
                {
                    throw new IOException("A link is not copied.");
                }

                if (entry is DirectoryInfo folder)
                {
                    folders.Push((folder, next.Name + folder.Name + "/"));
                }
                else
                {
                    var file = (FileInfo)entry;
                    file.Refresh();
                    items[next.Name + file.Name] = new Item(file.FullName, file.Length, file.LastWriteTimeUtc);
                }
            }

            if (isEmpty)
            {
                items[next.Name] = new Item(null, 0, default);
            }
        }

        return items;
    }

    private sealed record Item(string? Path, long Length, DateTime ChangedAt);
}
