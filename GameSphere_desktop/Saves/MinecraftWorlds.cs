using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GameSphere_desktop.Discovery;

namespace GameSphere_desktop.Saves;

/// <summary>The statistics of one player in one world.</summary>
/// <param name="Id">The name of the file, which tells the player.</param>
public sealed record PlayerStats(string Id, string Path, DateTimeOffset ChangedAt);

/// <param name="Key">The same while it is the same world: from its path and, when readable, its seed.</param>
/// <param name="Path">The folder of the world, a real path.</param>
/// <param name="From">The game folder that holds it.</param>
public sealed record MinecraftWorld(
    string Key, string Name, string Path, MinecraftFolder From, DateTimeOffset ChangedAt, IReadOnlyList<PlayerStats> Players)
{
    /// <summary>The <see cref="Key"/> has the seed of the world, which could be read.</summary>
    public bool HasSeed { get; init; }

    /// <summary>The game wrote the world or some statistics since then.</summary>
    public bool ChangedSince(DateTimeOffset since) => ChangedAt >= since || Players.Any(player => player.ChangedAt >= since);
}

/// <summary>The worlds in the game folders of Minecraft. Only reads.</summary>
public sealed class MinecraftWorlds(IMinecraftFolders folders, IErrorLog log)
{
    private const string Level = "level.dat";
    private const int MaxFiles = 200_000;
    private const int MaxPlayers = 100;
    private const double TicksPerHour = 20 * 60 * 60;
    // The new place, since Minecraft 26.1, and the old one.
    private static readonly string[] StatsFolders = ["players/stats", "stats"];

    public IReadOnlyList<MinecraftWorld> Find(CancellationToken cancellationToken = default)
    {
        var found = new List<MinecraftWorld>();
        foreach (var folder in folders.Current())
        {
            foreach (var world in WorldFolders(folder))
            {
                cancellationToken.ThrowIfCancellationRequested();
                Attempt(() =>
                {
                    if (world.File(Level) is { } level)
                    {
                        found.Add(Read(folder, world, level));
                    }
                });
            }
        }

        return [.. found.DistinctBy(world => world.Path, RealPath.Comparer)];
    }

    /// <summary>The files of every world, to tell when the game stopped writing them.</summary>
    internal FolderSnapshot Snapshot(CancellationToken cancellationToken = default)
    {
        var snapshot = new FolderSnapshot();
        foreach (var world in folders.Current().SelectMany(WorldFolders))
        {
            Attempt(() =>
            {
                var everything = new EnumerationOptions
                {
                    AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true, RecurseSubdirectories = true,
                };
                foreach (var file in new DirectoryInfo(world.Path).EnumerateFiles("*", everything))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (snapshot.Files.Count >= MaxFiles)
                    {
                        snapshot.IsTooBig = true;
                        break;
                    }

                    file.Refresh();
                    if (file.Exists)
                    {
                        snapshot.Files[file.FullName] = new(file.Length, file.LastWriteTimeUtc, true, true);
                    }
                }
            });
        }

        return snapshot;
    }

    /// <summary>The name of a player in the game folder of a world, or null.</summary>
    internal string? PlayerName(MinecraftFolder folder, string id)
    {
        string? name = null;
        Attempt(() =>
        {
            if (DiskFolder.Open(folder.Path, log)?.File("usercache.json") is { } file)
            {
                name = GameTitle.Clean(((JsonElement?)StoreFile.ReadJson(file)).Items()
                    .Where(entry => Same(entry.Text("uuid"), id))
                    .Select(entry => entry.Text("name"))
                    .FirstOrDefault());
            }
        });
        return name;
    }

    /// <summary>The hours of a player in a world, or null when the file does not say.</summary>
    internal double? Hours(string stats)
    {
        double? hours = null;
        Attempt(() =>
        {
            var custom = StoreFile.ReadJson(stats).Get("stats")?.Get("minecraft:custom");
            // Renamed in Minecraft 1.17. Both count ticks.
            if ((custom?.Get("minecraft:play_time") ?? custom?.Get("minecraft:play_one_minute")) is { ValueKind: JsonValueKind.Number } ticks)
            {
                hours = ticks.GetDouble() / TicksPerHour;
            }
        });
        return hours;
    }

    /// <summary>The path is in the folder of a world, or below one.</summary>
    internal static bool IsInsideWorld(string path)
    {
        for (var folder = System.IO.Path.GetDirectoryName(path); folder is not null; folder = System.IO.Path.GetDirectoryName(folder))
        {
            if (File.Exists(System.IO.Path.Combine(folder, Level)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Same(string? uuid, string id)
        => uuid is not null && uuid.Replace("-", "").Equals(id.Replace("-", ""), StringComparison.OrdinalIgnoreCase);

    private IReadOnlyList<DiskFolder> WorldFolders(MinecraftFolder folder)
        => DiskFolder.Open(folder.Path, log)?.Folder("saves")?.Folders() ?? [];

    private MinecraftWorld Read(MinecraftFolder folder, DiskFolder world, string level)
    {
        var path = RealPath.Of(world.Path);
        var (name, seed) = ReadLevel(level);
        seed ??= SeparateSeed(world);
        var players = StatsFolders
            .SelectMany(stats => world.Folder(stats)?.Files() ?? [])
            .Where(file => System.IO.Path.GetExtension(file).Equals(".json", StringComparison.OrdinalIgnoreCase))
            .Select(file => new PlayerStats(System.IO.Path.GetFileNameWithoutExtension(file), file, Written(file)))
            .GroupBy(player => player.Id, StringComparer.OrdinalIgnoreCase)
            .Select(same => same.MaxBy(player => player.ChangedAt)!)
            // Who played now is never left out.
            .OrderByDescending(player => player.ChangedAt)
            .Take(MaxPlayers);
        return new MinecraftWorld(
            KeyOf(path, seed), GameTitle.Clean(name) ?? GameTitle.Clean(world.Name) ?? "world", path, folder, Written(level),
            [.. players])
        {
            HasSeed = seed is not null,
        };
    }

    /// <summary>The key of the world that is in a folder now, and whether its seed could be read.</summary>
    internal (string Key, bool HasSeed) Identify(string path)
    {
        long? seed = null;
        Attempt(() =>
        {
            if (DiskFolder.Open(path, log) is { } world)
            {
                seed = (world.File(Level) is { } level ? ReadLevel(level).Item2 : null) ?? SeparateSeed(world);
            }
        });
        return (KeyOf(path, seed), seed is not null);
    }

    private static string KeyOf(string path, long? seed) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{path}\n{seed}")))[..32];

    // Since 26.1 the seed is kept apart.
    private long? SeparateSeed(DiskFolder world)
    {
        long? seed = null;
        if (world.File("data/minecraft/world_gen_settings.dat") is { } settings)
        {
            Attempt(() => seed = Nbt.Read(settings, "data/seed").GetValueOrDefault("data/seed") as long?);
        }

        return seed;
    }

    private (string?, long?) ReadLevel(string level)
    {
        (string?, long?) read = (null, null);
        Attempt(() =>
        {
            var values = Nbt.Read(level, "Data/LevelName", "Data/WorldGenSettings/seed", "Data/RandomSeed");
            read = (values.GetValueOrDefault("Data/LevelName") as string,
                (values.GetValueOrDefault("Data/WorldGenSettings/seed") ?? values.GetValueOrDefault("Data/RandomSeed")) as long?);
        });
        return read;
    }

    private static DateTimeOffset Written(string file) => new(File.GetLastWriteTimeUtc(file), TimeSpan.Zero);

    private void Attempt(Action step)
    {
        try
        {
            step();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException
            or ArgumentException or InvalidOperationException)
        {
            // Never the path or the name of the world.
            log.Write("Saves.Minecraft", error);
        }
    }
}
