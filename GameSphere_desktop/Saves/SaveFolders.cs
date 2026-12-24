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
            AddSteam(found, appId);
        }

        // The folder of a shortcut can be one with many other things.
        var install = !game.IsProgram && Directory.Exists(game.Path) ? Real(game.Path) : null;
        if (install is not null && !HoldsFoldersOfPerson(install))
        {
            found.Add(new SaveFolder(install, true));
        }

        AddShared(found, game, install);
        // Exclusive ones come first, so they stay when a folder is found twice.
        return [.. found.DistinctBy(folder => folder.Path, RealPath.Comparer)];
    }

    private void AddSteam(List<SaveFolder> found, int appId)
    {
        SearchPlace[] all = [.. places.Current(), .. chosenFolders().Select(folder => new SearchPlace(folder, PlaceKind.Folder))];
        var (libraries, accounts) = new SteamSource(log).SaveRoots(all, CancellationToken.None);
        var folders = libraries.Select(library => library.Folder($"steamapps/compatdata/{appId}/pfx/drive_c/users/steamuser"))
            .Concat(accounts.Select(account => account.Folder($"{appId}/remote")));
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

    private void AddShared(List<SaveFolder> found, LocalGame game, string? install)
    {
        var names = new[] { game.Title, install is null ? null : Path.GetFileName(install) }
            .OfType<string>()
            .Select(GameTitle.Simplify)
            .Where(name => name.Length >= ShortestName)
            .ToHashSet();
        if (names.Count == 0)
        {
            return;
        }

        bool IsNamed(string folder) => names.Contains(GameTitle.Simplify(Path.GetFileName(folder)));
        foreach (var root in user.Shared.Select(Real).OfType<string>())
        {
            foreach (var child in Folders(root))
            {
                found.AddRange((IsNamed(child) ? [child] : Folders(child).Where(IsNamed)).Select(path => new SaveFolder(path, false)));
            }
        }

        if (user.Home is not null && Real(user.Home) is { } home)
        {
            found.AddRange(Folders(home)
                .Where(folder => Path.GetFileName(folder).StartsWith('.') && IsNamed(folder))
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
