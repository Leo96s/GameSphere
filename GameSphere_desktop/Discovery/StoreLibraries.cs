namespace GameSphere_desktop.Discovery;

/// <summary>How to tell a store's library folder from any other folder.</summary>
internal static class StoreLibraries
{
    public const string Gog = "GOG Games";
    public const string GogGalaxy = "GOG Galaxy/Games";
    public const string Xbox = "XboxGames";
    public const string Ea = "EA Games";
    public const string Ubisoft = "Ubisoft Game Launcher/games";
    public const string Rockstar = "Rockstar Games";

    private static readonly string[] Names = [Gog, GogGalaxy, Xbox, Ea, Ubisoft, Rockstar];

    public static bool IsLibrary(DiskFolder folder)
        => SteamLibrary(folder) is not null || Names.Any(name => Within(folder, name) is not null);

    /// <summary>The library, when the folder is it or is the one of the store that has it, as "GOG Galaxy" has "Games".</summary>
    public static DiskFolder? Within(DiskFolder folder, string library)
        => IsNamed(folder, library) ? folder
            : library.Split('/') is [var store, var games] && IsNamed(folder, store) ? folder.Folder(games)
            : null;

    /// <summary>The path of the Steam library this folder is, even when it is the steamapps or common folder inside it.</summary>
    public static string? SteamLibrary(DiskFolder folder)
        => folder.Folder("steamapps") is not null ? folder.Path
            : IsNamed(folder, "steamapps") ? Path.GetDirectoryName(folder.Path)
            : IsNamed(folder, "steamapps/common") ? Path.GetDirectoryName(Path.GetDirectoryName(folder.Path))
            : null;

    private static bool IsNamed(DiskFolder folder, string library)
        => ("/" + folder.Path.Replace('\\', '/')).EndsWith("/" + library, StringComparison.OrdinalIgnoreCase);
}
