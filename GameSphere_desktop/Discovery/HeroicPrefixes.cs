using System.Text.Json;
using GameSphere_desktop.Storage;

namespace GameSphere_desktop.Discovery;

/// <summary>A folder that stands for the Windows disk of a game of Heroic.</summary>
/// <param name="Folder">The real path, with its <c>drive_c</c> below, directly or in <c>pfx</c>.</param>
/// <param name="IsOwn">No other game uses it.</param>
internal sealed record HeroicPrefix(string Folder, bool IsOwn);

/// <summary>Reads in the configuration of Heroic which prefix each game has. Nothing there is ever changed.</summary>
/// <param name="home">The home folder of the person.</param>
internal sealed class HeroicPrefixes(string home, IErrorLog log)
{
    private const int MaxConfigurations = 2000;

    /// <summary>Null when the configuration does not say, or says a folder that does not exist.</summary>
    public HeroicPrefix? Of(HeroicGame game)
    {
        // The name goes into the name of a file.
        var app = game.AppName;
        if (app.Length == 0 || app.AsSpan().IndexOfAny('/', '\\', '\0') >= 0 || DiskFolder.Open(home, log) is not { } root)
        {
            return null;
        }

        var installs = HeroicSource.Installs.Select(root.Folder).OfType<DiskFolder>().ToList();
        var configs = installs.Select(install => install.File("config.json")).OfType<string>()
            .Select(file => Text(file, "defaultSettings", "winePrefix", out _))
            .ToList();
        // A general configuration that does not say its prefix can use this one.
        var isDoubtful = configs.Exists(string.IsNullOrEmpty);
        var defaults = configs.OfType<string>().Where(folder => folder.Length > 0).ToList();
        var own = installs.Select(install => install.File($"GamesConfig/{app}.json")).OfType<string>().ToList();
        var named = own.Select(file => Text(file, app, "winePrefix", out _)).OfType<string>().FirstOrDefault();
        var isUnreadable = false;
        // A game whose file says nothing uses the general one.
        if (named is null && own.TrueForAll(file => IsReadable(file)))
        {
            named = defaults.FirstOrDefault();
        }

        if (named is null || Real(named) is not { } prefix)
        {
            return null;
        }

        var disks = Disks(prefix);
        var isDefault = defaults.Append(Path.Combine(home, ".wine")).Select(Real).Any(other => Overlaps(other, prefix, disks));
        var others = installs
            .SelectMany(install => install.Folder("GamesConfig")?.Files() ?? [])
            .Where(file => file.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                && !Path.GetFileNameWithoutExtension(file).Equals(app, StringComparison.Ordinal))
            .Take(MaxConfigurations);
        var isShared = others.Any(file =>
        {
            var other = Text(file, Path.GetFileNameWithoutExtension(file), "winePrefix", out var failed);
            isUnreadable |= failed;
            return other is not null && Overlaps(Real(other), prefix, disks);
        });
        return new HeroicPrefix(prefix, !isDoubtful && !isDefault && !isShared && !isUnreadable);
    }

    private bool Overlaps(string? other, string prefix, IReadOnlyList<string> disks) =>
        other is not null && (RealPath.Comparer.Equals(other, prefix) || Disks(other).Intersect(disks, RealPath.Comparer).Any());

    /// <summary>The Windows disks that a prefix reaches.</summary>
    private List<string> Disks(string prefix) =>
        [.. new[] { Path.Combine(prefix, "pfx", "drive_c"), Path.Combine(prefix, "drive_c") }.Select(Real).OfType<string>()];

    private bool IsReadable(string file)
    {
        Text(file, string.Empty, string.Empty, out var failed);
        return !failed;
    }

    /// <summary>The text in <c>{ section: { name: text } }</c>, or null when it is not there.</summary>
    private string? Text(string? file, string section, string name, out bool failed)
    {
        failed = false;
        if (file is null)
        {
            return null;
        }

        try
        {
            var json = StoreFile.ReadJson(file);
            if (json.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException("Not a configuration.");
            }

            return json.Get(section)?.Get(name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;
        }
        catch (Exception exception)
        {
            failed = true;
            log.Write("Saves.Heroic", exception);
            return null;
        }
    }

    private string? Real(string folder)
    {
        try
        {
            return Path.IsPathFullyQualified(folder) && Directory.Exists(folder)
                ? Path.TrimEndingDirectorySeparator(RealPath.Of(folder))
                : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            log.Write("Saves.Heroic", exception);
            return null;
        }
    }
}
