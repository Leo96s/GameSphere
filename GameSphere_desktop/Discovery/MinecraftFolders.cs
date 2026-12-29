using System.Text.Json;

namespace GameSphere_desktop.Discovery;

public enum MinecraftLauncher
{
    Official,
    Modrinth,
    Prism,
    CurseForge,
}

/// <summary>A folder in which Minecraft keeps the worlds of one launcher or instance.</summary>
/// <param name="Instance">The name the launcher gives it, or that of the folder.</param>
/// <param name="Path">A real path.</param>
public sealed record MinecraftFolder(MinecraftLauncher Launcher, string Instance, string Path);

public interface IMinecraftFolders
{
    /// <summary>The game folders of this user at this moment.</summary>
    IReadOnlyList<MinecraftFolder> Current();
}

/// <summary>
/// Reads where the launchers keep Minecraft: the official one, Modrinth, Prism and CurseForge. Only folder names and the
/// few values that say where a game folder is are read, never an account. What cannot be read leaves out only itself.
/// </summary>
/// <param name="home">The folder of the person.</param>
/// <param name="appData"><c>%APPDATA%</c>, only used on Windows.</param>
public sealed class MinecraftFolders(string home, string appData, bool isWindows, IErrorLog log) : IMinecraftFolders
{
    private const int MaxFolders = 500;

    private static readonly HashSet<string> LauncherNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ".minecraft", "PrismLauncher", "Prism Launcher", "ModrinthApp", "Modrinth App", "com.modrinth.theseus", "curseforge",
    };

    private static readonly string[] LauncherFiles = ["launcher_profiles.json", "prismlauncher.cfg", "minecraftinstance.json"];

    public static MinecraftFolders ForThisPc(IErrorLog log) => new(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        OperatingSystem.IsWindows(), log);

    /// <summary>A folder of a launcher or of an instance, which is never a game found by itself.</summary>
    internal static bool IsOfLauncher(DiskFolder folder)
    {
        // The exact name only, because this is asked of every folder that the search looks at.
        bool Has(string file) => File.Exists(Path.Combine(folder.Path, file));
        return LauncherNames.Contains(folder.Name) || LauncherFiles.Any(Has)
            // An instance of Prism: a game could have a file with the first name only.
            || (Has("instance.cfg") && Has("mmc-pack.json"));
    }

    public IReadOnlyList<MinecraftFolder> Current()
    {
        var found = new List<MinecraftFolder>();
        if (home.Length == 0)
        {
            return found;
        }

        Attempt(() => Official(found));
        foreach (var root in Modrinth())
        {
            Attempt(() => Instances(found, root, MinecraftLauncher.Modrinth, (folder, _) => (folder.Name, folder)));
        }

        foreach (var root in Prism())
        {
            Attempt(() => PrismInstances(found, root));
        }

        string[] curseForge = isWindows
            ? [Path.Combine(home, "curseforge")]
            : [Path.Combine(home, "curseforge"), Path.Combine(home, "Documents", "curseforge")];
        foreach (var root in curseForge)
        {
            Attempt(() => Instances(found, Path.Combine(root, "minecraft", "Instances"), MinecraftLauncher.CurseForge,
                (folder, name) => (JsonName(folder, "minecraftinstance.json") ?? name, folder)));
        }

        return [.. found.DistinctBy(folder => folder.Path, RealPath.Comparer).Take(MaxFolders)];
    }

    private void Official(List<MinecraftFolder> found)
    {
        var path = Path.Combine(isWindows ? appData : home, ".minecraft");
        if (DiskFolder.Open(path, log) is not { } folder)
        {
            return;
        }

        Add(found, MinecraftLauncher.Official, folder.Name, folder.Path);
        if (folder.File("launcher_profiles.json") is not { } file
            || Attempt(() => StoreFile.ReadJson(file).Get("profiles")) is not { ValueKind: JsonValueKind.Object } profiles)
        {
            return;
        }

        foreach (var profile in profiles.EnumerateObject())
        {
            Attempt(() =>
            {
                if (profile.Value.Text("gameDir") is { } gameDir && Path.IsPathFullyQualified(gameDir) && Directory.Exists(gameDir))
                {
                    Add(found, MinecraftLauncher.Official, profile.Value.Text("name") ?? Path.GetFileName(gameDir), gameDir);
                }
            });
        }
    }

    private IEnumerable<string> Modrinth()
    {
        string[] data = isWindows
            ? [appData]
            : [Path.Combine(home, ".local", "share"), Path.Combine(home, ".var", "app", "com.modrinth.ModrinthApp", "data")];
        return data.SelectMany(folder => new[] { "ModrinthApp", "com.modrinth.theseus" }
            .Select(name => Path.Combine(folder, name, "profiles")));
    }

    private string[] Prism() => isWindows
        ? [Path.Combine(appData, "PrismLauncher")]
        :
        [
            Path.Combine(home, ".local", "share", "PrismLauncher"),
            Path.Combine(home, ".var", "app", "org.prismlauncher.PrismLauncher", "data", "PrismLauncher"),
        ];

    private void PrismInstances(List<MinecraftFolder> found, string root)
    {
        if (DiskFolder.Open(root, log) is not { } launcher)
        {
            return;
        }

        var chosen = launcher.File("prismlauncher.cfg") is { } settings ? Attempt(() => IniValue(settings, "InstanceDir")) : null;
        // The default one is inside the launcher, and a link there cannot lead out of it.
        var instances = chosen is null ? launcher.Folder("instances")?.Path : Path.Combine(launcher.Path, chosen);
        if (instances is not null)
        {
            Instances(found, instances, MinecraftLauncher.Prism, (instance, name) =>
                (instance.Folder("minecraft") ?? instance.Folder(".minecraft")) is { } game
                    ? ((instance.File("instance.cfg") is { } file ? Attempt(() => IniValue(file, "name")) : null) ?? name, game)
                    : null);
        }
    }

    private void Instances(
        List<MinecraftFolder> found, string root, MinecraftLauncher launcher, Func<DiskFolder, string, (string, DiskFolder)?> read)
    {
        foreach (var instance in DiskFolder.Open(root, log)?.Folders() ?? [])
        {
            // Such as the folder where a launcher prepares a new instance.
            if (instance.Name.StartsWith('.') || instance.Name.StartsWith('_') || found.Count >= MaxFolders)
            {
                continue;
            }

            Attempt(() =>
            {
                if (read(instance, instance.Name) is var (name, game))
                {
                    Add(found, launcher, name, game.Path);
                }
            });
        }
    }

    private string? JsonName(DiskFolder folder, string file)
        => folder.File(file) is { } path ? Attempt(() => StoreFile.ReadJson(path).Text("name")) : null;

    // The files of Qt: one "key=value" in each line.
    private static string? IniValue(string file, string key)
    {
        var line = StoreFile.ReadText(file).Split('\n')
            .Select(found => found.TrimEnd('\r'))
            .FirstOrDefault(found => found.StartsWith(key + "=", StringComparison.Ordinal));
        var value = line?[(key.Length + 1)..].Trim();
        if (value is ['"', .., '"'])
        {
            value = value[1..^1].Replace("\\\"", "\"").Replace("\\\\", "\\");
        }

        return string.IsNullOrEmpty(value) ? null : value;
    }

    private void Add(List<MinecraftFolder> found, MinecraftLauncher launcher, string name, string path)
    {
        var real = RealPath.Of(path);
        found.Add(new MinecraftFolder(launcher, GameTitle.Clean(name) ?? Path.GetFileName(real), real));
    }

    private void Attempt(Action step) => Attempt<object>(() =>
    {
        step();
        return null;
    });

    private T? Attempt<T>(Func<T?> step)
    {
        try
        {
            return step();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException
            or JsonException or ArgumentException or InvalidOperationException)
        {
            // Never the path: it has the name of the person in it.
            log.Write("Discovery Minecraft", error);
            return default;
        }
    }
}
