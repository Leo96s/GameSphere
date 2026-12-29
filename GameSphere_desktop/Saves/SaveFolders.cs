using System.Globalization;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Saves;

/// <param name="IsExclusive">The folder is only of this game.</param>
public sealed record SaveFolder(string Path, bool IsExclusive);

public interface ISaveFolders
{
    /// <summary>Where the game can keep its saves. The paths are real ones.</summary>
    IReadOnlyList<SaveFolder> Of(LocalGame game);
}

/// <summary>The folders of the person that games share.</summary>
/// <param name="Shared">Documents and the folders of data of programs.</param>
/// <param name="Home">On Linux, where games keep folders starting with a dot. Null on Windows.</param>
public sealed record UserFolders(IReadOnlyList<string> Shared, string? Home)
{
    public static UserFolders Current()
    {
        var home = Folder(Environment.SpecialFolder.UserProfile);
        var documents = Folder(Environment.SpecialFolder.MyDocuments);
        var isWindows = OperatingSystem.IsWindows();
        string[] shared =
        [
            documents,
            documents.Length > 0 ? Path.Combine(documents, "My Games") : "",
            home.Length > 0 ? Path.Combine(home, "Saved Games") : "",
            Folder(Environment.SpecialFolder.LocalApplicationData),
            isWindows && home.Length > 0 ? Path.Combine(home, "AppData", "LocalLow") : "",
            Folder(Environment.SpecialFolder.ApplicationData),
        ];
        return new UserFolders([.. shared.Where(folder => folder.Length > 0)], isWindows || home.Length == 0 ? null : home);
    }

    private static string Folder(Environment.SpecialFolder folder)
        => Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify);
}

/// <summary>The real ones, of this PC.</summary>
/// <param name="chosenFolders">The folders that the person added to the search.</param>
public sealed class SystemSaveFolders(IPlaces places, Func<IReadOnlyList<string>> chosenFolders, UserFolders user, IErrorLog log)
    : ISaveFolders
{
    private const int ShortestName = 4;

    public IReadOnlyList<SaveFolder> Of(LocalGame game)
    {
        var found = new List<SaveFolder>();
        if (game.SteamAppId is { } appId)
        {
            AddSteam(found, appId.ToString(CultureInfo.InvariantCulture), withCloud: true);
        }

        // On Windows the saves of a program added to Steam are in the folders of the person, which are searched already.
        if (game.Shortcut is { } shortcut && user.Home is not null
            && !Executables.IsShared(shortcut.Program) && !Executables.IsLauncher(shortcut.Program))
        {
            AddSteam(found, shortcut.Id.ToString(CultureInfo.InvariantCulture), withCloud: false);
        }

        // The folder of a shortcut can be one with many other things.
        var install = !game.IsProgram && Directory.Exists(game.Path) ? Real(game.Path) : null;
        if (install is not null && !HoldsFoldersOfPerson(install))
        {
            found.Add(new SaveFolder(install, true));
        }

        var names = Names(game, install);
        // Only on Linux does Heroic give each game a folder that stands for Windows.
        if (game.Heroic is { } heroic && user.Home is not null)
        {
            AddPrefix(found, heroic, user.Home, names);
        }

        AddShared(found, names);
        // Exclusive ones come first, so they stay when a folder is found twice.
        return [.. found.DistinctBy(folder => folder.Path, RealPath.Comparer)];
    }

    /// <summary>The prefix that Proton gives to a number of Steam and, for its games, the folder of Steam Cloud.</summary>
    private void AddSteam(List<SaveFolder> found, string number, bool withCloud)
    {
        SearchPlace[] all = [.. places.Current(), .. chosenFolders().Select(folder => new SearchPlace(folder, PlaceKind.Folder))];
        var (libraries, accounts) = new SteamSource(log).SaveRoots(all, CancellationToken.None);
        var folders = libraries.Select(library => library.Folder($"steamapps/compatdata/{number}/pfx/drive_c/users/steamuser"))
            .Concat(withCloud ? accounts.Select(account => account.Folder($"{number}/remote")) : []);
        foreach (var folder in folders.OfType<DiskFolder>())
        {
            if (Real(folder.Path) is { } real)
            {
                found.Add(new SaveFolder(real, true));
            }
        }
    }

    private bool HoldsFoldersOfPerson(string folder)
        => folder == Path.GetPathRoot(folder)
            || user.Shared.Append(user.Home).OfType<string>().Any(own => Real(own) is { } real && RealPath.IsInside(real, folder));

    /// <summary>The names that a folder of the game can have, simplified.</summary>
    private static HashSet<string> Names(LocalGame game, string? install) =>
        new[] { game.Title, install is null ? null : Path.GetFileName(install) }
            .OfType<string>()
            .Select(GameTitle.Simplify)
            .Where(name => name.Length >= ShortestName)
            .ToHashSet();

    private void AddPrefix(List<SaveFolder> found, HeroicGame game, string home, HashSet<string> names)
    {
        if (new HeroicPrefixes(home, log).Of(game) is not { } prefix || HoldsFoldersOfPerson(prefix.Folder))
        {
            return;
        }

        foreach (var drive in new[] { Path.Combine(prefix.Folder, "pfx", "drive_c"), Path.Combine(prefix.Folder, "drive_c") })
        {
            var users = Path.Combine(drive, "users");
            // Links are never followed, also the ones on the way there.
            if (!IsItself(users))
            {
                continue;
            }

            foreach (var person in Folders(users).Where(path => !Path.GetFileName(path).Equals("Public", StringComparison.OrdinalIgnoreCase)))
            {
                if (prefix.IsOwn)
                {
                    found.Add(new SaveFolder(person, true));
                    continue;
                }

                var local = Path.Combine(person, "AppData", "Local");
                string[] usual =
                [
                    Path.Combine(person, "Documents"), Path.Combine(person, "Documents", "My Games"), Path.Combine(person, "Saved Games"),
                    local, Path.Combine(person, "AppData", "LocalLow"), Path.Combine(person, "AppData", "Roaming"),
                ];
                AddNamed(found, usual.Where(IsItself), names);
            }
        }
    }

    private bool IsItself(string folder) => Real(folder) is { } real && RealPath.Comparer.Equals(real, folder);

    private void AddNamed(List<SaveFolder> found, IEnumerable<string> roots, HashSet<string> names)
    {
        if (names.Count == 0)
        {
            return;
        }

        foreach (var root in roots)
        {
            foreach (var child in Folders(root))
            {
                found.AddRange((IsNamed(child, names) ? [child] : Folders(child).Where(folder => IsNamed(folder, names)))
                    .Select(path => new SaveFolder(path, false)));
            }
        }
    }

    private static bool IsNamed(string folder, HashSet<string> names) => names.Contains(GameTitle.Simplify(Path.GetFileName(folder)));

    private void AddShared(List<SaveFolder> found, HashSet<string> names)
    {
        if (names.Count == 0)
        {
            return;
        }

        AddNamed(found, user.Shared.Select(Real).OfType<string>(), names);
        if (user.Home is not null && Real(user.Home) is { } home)
        {
            found.AddRange(Folders(home)
                .Where(folder => Path.GetFileName(folder).StartsWith('.') && IsNamed(folder, names))
                .Select(path => new SaveFolder(path, false)));
        }
    }

    /// <summary>The folders right inside, without links.</summary>
    private string[] Folders(string folder)
    {
        try
        {
            return !Directory.Exists(folder) ? [] :
            [
                .. new DirectoryInfo(folder).EnumerateDirectories("*", new EnumerationOptions { AttributesToSkip = 0 })
                    .Where(child => child.LinkTarget is null)
                    .Select(child => child.FullName),
            ];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Write("Saves.Folders", exception);
            return [];
        }
    }

    private string? Real(string folder)
    {
        try
        {
            return Directory.Exists(folder) ? RealPath.Of(folder) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Write("Saves.Folders", exception);
            return null;
        }
    }
}
