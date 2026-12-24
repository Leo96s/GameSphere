using System.Text.Json;
using GameSphere_desktop.Storage;

namespace GameSphere_desktop.Sync;

/// <summary>
/// What was last read of the account, kept in the folder of the app for when there is no connection. <see cref="Clear"/>
/// deletes it, and what was being written for the account of before is then dropped.
/// </summary>
public sealed class LibraryCache(DataFolder data, IErrorLog log)
{
    private const int Version = 1;
    private const int MaxFileBytes = 128 * 1024 * 1024;
    private const string LibraryFile = "library.json";
    private readonly Lock _gate = new();
    private int _generation;

    /// <summary>Changes with each <see cref="Clear"/>. Taken before reading the site, and given when saving.</summary>
    // Without the lock, which is held while the disk is written: the window asks for this.
    public int Generation => Volatile.Read(ref _generation);

    private string Root => data.FilePath("library-cache");

    public LibrarySnapshot? Load() => Read<LibrarySnapshot>(LibraryFile, SiteDataRules.Clean);

    /// <summary>Only for a game whose page was already opened.</summary>
    public GameSnapshot? LoadGame(int gameId) =>
        Read<GameSnapshot>(GameFile(gameId), kept => SiteDataRules.Clean(kept) is { } found && found.Game.Id == gameId ? found : null);

    public void Save(LibrarySnapshot library, int generation) => Write(generation, root =>
    {
        WriteFile(root, LibraryFile, library);
        Prune(root, library.Games);
    });

    public void SaveGame(GameSnapshot game, int generation) => Write(generation, root => WriteFile(root, GameFile(game.Game.Id), game));

    public string? CoverPath(string key)
    {
        var path = Path.Combine(Root, "covers", key);
        return File.Exists(path) ? path : null;
    }

    public string? SaveCover(string key, byte[] image, int generation)
    {
        string? path = null;
        Write(generation, root =>
        {
            var covers = new DataFolder(Path.Combine(root.Path, "covers"));
            AtomicFile.Write(covers.FilePath(key), image);
            path = covers.FilePath(key);
        });
        return path;
    }

    /// <returns>False when something could not be deleted.</returns>
    public bool Clear()
    {
        lock (_gate)
        {
            Interlocked.Increment(ref _generation);
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (DirectoryNotFoundException)
            {
                // Nothing was kept.
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                log.Write("LibraryCache.Clear", exception);
                return false;
            }

            return true;
        }
    }

    private static string GameFile(int gameId) => $"game-{gameId}.json";

    private static void WriteFile<T>(DataFolder root, string name, T value) =>
        AtomicFile.Write(root.FilePath(name), JsonSerializer.SerializeToUtf8Bytes(new Kept<T>(Version, value), JsonSerializerOptions.Web));

    private void Write(int generation, Action<DataFolder> write)
    {
        lock (_gate)
        {
            if (generation != _generation)
            {
                return;
            }

            try
            {
                write(new DataFolder(Root));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Without it, only what is shown without a connection is older.
                log.Write("LibraryCache.Write", exception);
            }
        }
    }

    // The games that left the library take what was kept of them.
    private static void Prune(DataFolder root, IReadOnlyList<SiteGame> games)
    {
        var pages = games.Select(game => GameFile(game.Id)).ToHashSet();
        foreach (var file in Directory.EnumerateFiles(root.Path, "game-*.json").Where(file => !pages.Contains(Path.GetFileName(file))))
        {
            File.Delete(file);
        }

        var covers = games.Select(game => SiteDataRules.OwnCoverKey(game.CoverUrl)).ToHashSet();
        var folder = root.FilePath("covers");
        if (Directory.Exists(folder))
        {
            foreach (var file in Directory.EnumerateFiles(folder).Where(file => !covers.Contains(Path.GetFileName(file))))
            {
                File.Delete(file);
            }
        }
    }

    private T? Read<T>(string name, Func<T?, T?> clean)
        where T : class
    {
        lock (_gate)
        {
            var path = Path.Combine(Root, name);
            try
            {
                var file = new FileInfo(path);
                if (!file.Exists)
                {
                    return null;
                }

                if (file.Length <= MaxFileBytes
                    && JsonSerializer.Deserialize<Kept<T>>(File.ReadAllBytes(path), JsonSerializerOptions.Web) is { Version: Version } kept
                    && clean(kept.Value) is { } value)
                {
                    return value;
                }

                log.Write("LibraryCache.Read", new InvalidDataException($"{name} cannot be used."));
                File.Move(path, $"{path}.bad", overwrite: true);
            }
            catch (JsonException exception)
            {
                log.Write("LibraryCache.Read", exception);
                SetAside(path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                log.Write("LibraryCache.Read", exception);
            }

            return null;
        }
    }

    private void SetAside(string path)
    {
        try
        {
            File.Move(path, $"{path}.bad", overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Write("LibraryCache.Read", exception);
        }
    }

    private sealed record Kept<T>(int Version, T Value);
}
