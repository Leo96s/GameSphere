using System.Text.Json;
using System.Text.Json.Serialization;
using GameSphere_desktop.Storage;

namespace GameSphere_desktop.Copies;

/// <summary>
/// The copies and what still waits to be copied, in <c>copies.json</c>. Not safe to use from two threads at once.
/// </summary>
internal sealed class CopyIndex
{
    private const int Version = 1;
    private static readonly JsonSerializerOptions Format = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        RespectNullableAnnotations = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    private readonly string _path;
    private readonly IErrorLog _log;

    /// <summary>A corrupted file is set aside as <c>copies.json.bad</c>; the copies are found again in their folder.</summary>
    public CopyIndex(DataFolder folder, IErrorLog log)
    {
        (_path, _log) = (folder.FilePath("copies.json"), log);
        if (!File.Exists(_path))
        {
            return;
        }

        try
        {
            var saved = JsonSerializer.Deserialize<IndexFile>(File.ReadAllBytes(_path), Format);
            if (saved is not { Version: Version, Copies: { } copies, Waiting: { } waiting }
                || copies.Any(copy => copy is not { Subject: not null, Name: not null, Folder: not null, FileName: { Length: > 0 } name }
                    // Only a name, so that a file edited by hand cannot make another one be deleted.
                    || Path.GetFileName(name) != name)
                || waiting.Any(found => found is not { Request: { Subject: not null, Name: not null, Source: not null } }))
            {
                throw new JsonException("The index has missing values.");
            }

            Copies.AddRange(copies);
            Waiting.AddRange(waiting);
        }
        catch (JsonException exception)
        {
            log.Write("Copies.Index", exception);
            File.Move(_path, _path + ".bad", overwrite: true);
        }
    }

    public List<CopyEntry> Copies { get; } = [];

    public List<WaitingCopy> Waiting { get; } = [];

    public void Save()
    {
        try
        {
            AtomicFile.Write(_path, JsonSerializer.SerializeToUtf8Bytes(new IndexFile(Version, Copies, Waiting), Format));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // It stays in memory, and the copies are found again in their folder.
            _log.Write("Copies.Save", exception);
        }
    }

    private sealed record IndexFile(int Version, List<CopyEntry>? Copies, List<WaitingCopy>? Waiting);
}
