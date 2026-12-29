using System.IO.Compression;
using System.Text;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Tests.Sync;

namespace GameSphere_desktop.Tests.Discovery;

/// <summary>A home folder of its own, with made-up launchers and worlds.</summary>
internal sealed class MinecraftFiles : IDisposable
{
    private readonly TemporaryData _data = new();

    // The temporary folder of the system can be behind a link, and the app gives real paths.
    public MinecraftFiles() => Home = new DirectoryInfo(_data.Folder.Path).ResolveLinkTarget(true)?.FullName ?? _data.Folder.Path;

    public string Home { get; }

    public MemoryLog Log { get; } = new();

    public MinecraftFolders Folders => new(Home, Path.Combine(Home, "AppData", "Roaming"), isWindows: false, Log);

    // With the separators of the system, as the app gives them.
    public string At(string relative) => Path.GetFullPath(Path.Combine(Home, relative));

    public string Write(string relative, string content)
    {
        var path = At(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    /// <summary>A world with its <c>level.dat</c>, written at a date.</summary>
    public string World(string gameFolder, string folder, string? name, long? seed = null, DateTime? writtenAt = null)
    {
        var world = At($"{gameFolder}/saves/{folder}");
        Directory.CreateDirectory(world);
        var level = Path.Combine(world, "level.dat");
        File.WriteAllBytes(level, Level(name, seed));
        File.SetLastWriteTimeUtc(level, writtenAt ?? Before);
        return world;
    }

    /// <summary>Statistics of one player in a world.</summary>
    public string Stats(string world, string player, DateTime? writtenAt = null, int ticks = 72_000, string folder = "stats")
    {
        var path = Path.GetFullPath(Path.Combine(world, folder, player + ".json"));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var content = """{"DataVersion":4000,"stats":{"minecraft:custom":{"minecraft:play_time":TICKS}},"world":LENGTH}""";
        File.WriteAllText(path, content.Replace("TICKS", ticks.ToString()).Replace("LENGTH", world.Length.ToString()));
        File.SetLastWriteTimeUtc(path, writtenAt ?? Before);
        return path;
    }

    public static DateTime Before => new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public static byte[] Level(string? name, long? seed)
    {
        var data = new MemoryStream();
        void Text(string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            data.Write([(byte)(bytes.Length >> 8), (byte)bytes.Length]);
            data.Write(bytes);
        }

        void Tag(byte type, string tag)
        {
            data.WriteByte(type);
            Text(tag);
        }

        Tag(10, "");
        Tag(10, "Data");
        if (name is not null)
        {
            Tag(8, "LevelName");
            Text(name);
        }

        if (seed is { } value)
        {
            Tag(10, "WorldGenSettings");
            Tag(4, "seed");
            var bytes = BitConverter.GetBytes(value);
            Array.Reverse(bytes);
            data.Write(bytes);
            data.WriteByte(0);
        }

        data.Write([0, 0]);
        var zipped = new MemoryStream();
        using (var gzip = new GZipStream(zipped, CompressionMode.Compress, leaveOpen: true))
        {
            gzip.Write(data.ToArray());
        }

        return zipped.ToArray();
    }

    public void Dispose() => _data.Dispose();
}
