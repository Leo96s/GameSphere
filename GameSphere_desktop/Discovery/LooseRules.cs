namespace GameSphere_desktop.Discovery;

/// <summary>What keeps a folder out of the search for games that no store knows, and what says that one is a game.</summary>
internal static class LooseRules
{
    // Only at the root of a disk: a game can have a folder with one of these names.
    private static readonly HashSet<string> SystemFolders = Names(
        "windows", "windows.old", "system volume information", "recovery", "perflogs", "msocache", "config.msi", "programdata", "boot", "efi",
        "intel", "amd", "nvidia", "drivers", "lost+found", "users", "documents and settings", "home", "root", "proc", "sys", "dev", "run",
        "hp", "system.sav", "swsetup", "tmp", "temp", "usr", "etc", "var", "snap", "nix", "bin", "sbin", "lib", "lib32", "lib64");

    private static readonly HashSet<string> StoreNames = Names(
        "steam", "steamlibrary", "steamapps", "epic games", "gog galaxy", "gog games", "riot games", "heroic", "ea", "ea games",
        "electronic arts", "origin", "origin games", "ubisoft", "ubisoft game launcher", "rockstar games", "xboxgames", "windowsapps",
        "wpsystem", "wudownloadcache", "modifiablewindowsapps");

    /// <summary>Folders that hold the programs of a game and do not name it.</summary>
    private static readonly HashSet<string> GenericNames = Names(
        "bin", "bin32", "bin64", "binaries", "lib", "lib32", "lib64", "x64", "x86", "win32", "win64", "linux", "linux64", "windows",
        "release", "shipping", "retail", "build", "system", "system32", "engine", "redist", "_redist", "_commonredist", "commonredist",
        "redistributables", "directx", "support", "tools", "launcher", "app");

    private static readonly HashSet<string> EngineFiles = Names("unityplayer.dll", "unityplayer.so", "steam_api.dll", "steam_api64.dll", "libsteam_api.so");

    public static IReadOnlyList<string> ProgramFolders { get; } = ["Program Files", "Program Files (x86)"];

    public static bool IsGeneric(DiskFolder folder) => GenericNames.Contains(folder.Name);

    /// <summary>Hidden folders, such as .git or the recycle bin, and the ones of stores, which their sources know.</summary>
    public static bool IsLeftOut(DiskFolder folder) => folder.Name.StartsWith('.') || folder.Name.StartsWith('$')
        || StoreNames.Contains(folder.Name) || IsLibrary(folder) || IsLink(folder) || MinecraftFolders.IsOfLauncher(folder)
        || GogSource.IsGame(folder) || XboxSource.IsGame(folder) || EaSource.IsGame(folder);

    /// <summary>A library of a store. Some old games have the folders of a Steam library with nothing in them.</summary>
    public static bool IsLibrary(DiskFolder folder) => StoreLibraries.IsLibrary(folder) && !IsGameWithEmptySteam(folder);

    public static bool IsLeftOutAtRoot(DiskFolder folder) => SystemFolders.Contains(folder.Name)
        || ProgramFolders.Contains(folder.Name, StringComparer.OrdinalIgnoreCase) || IsLeftOut(folder);

    /// <summary>A file that only a game engine, or a game of Steam, brings with it.</summary>
    public static bool IsEngineFile(string file) => EngineFiles.Contains(Path.GetFileName(file));

    /// <summary>The Godot package, which goes beside its program.</summary>
    public static bool IsPackage(string file) => Path.GetExtension(file).Equals(".pck", StringComparison.OrdinalIgnoreCase);

    public static bool IsUnrealEngine(DiskFolder folder) => folder.Name.Equals("Engine", StringComparison.OrdinalIgnoreCase)
        && folder.Folder("Binaries") is not null;

    public static bool HasUnrealPackages(DiskFolder folder) => folder.Name.Equals("Paks", StringComparison.OrdinalIgnoreCase)
        && Path.GetFileName(Path.GetDirectoryName(folder.Path))?.Equals("Content", StringComparison.OrdinalIgnoreCase) == true
        && folder.Files().Any(file => Path.GetExtension(file).Equals(".pak", StringComparison.OrdinalIgnoreCase));

    private static bool IsGameWithEmptySteam(DiskFolder folder) => folder.Folder("steamapps") is { } apps && apps.Folder("common") is null
        && !apps.Files().Any(file => Path.GetExtension(file).Equals(".acf", StringComparison.OrdinalIgnoreCase))
        && folder.Files().Any(file => Path.GetExtension(file).Equals(".exe", StringComparison.OrdinalIgnoreCase));

    // What it points to is found by its own name. Windows has such links for Program Files in other languages.
    private static bool IsLink(DiskFolder folder) => new DirectoryInfo(folder.Path).Attributes.HasFlag(FileAttributes.ReparsePoint);

    private static HashSet<string> Names(params string[] names) => new(names, StringComparer.OrdinalIgnoreCase);
}
