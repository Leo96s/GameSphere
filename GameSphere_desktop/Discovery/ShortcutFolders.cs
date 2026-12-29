namespace GameSphere_desktop.Discovery;

/// <summary>Which game folder holds the program of a shortcut of Steam, so that the same game is counted once.</summary>
internal static class ShortcutFolders
{
    /// <summary>The most specific of the folders that holds the program. Null for a program that is of no game in particular.</summary>
    /// <param name="program">The real path of the program.</param>
    /// <param name="folders">The games that are not programs, each with the real path of its folder.</param>
    public static T? Holder<T>(string program, IEnumerable<(T Game, string Folder)> folders)
        where T : class
        => Executables.IsShared(program) || Executables.IsLauncher(program)
            ? null
            : folders.Where(found => Holds(found.Folder, program)).OrderByDescending(found => found.Folder.Length)
                .Select(found => found.Game).FirstOrDefault();

    public static bool Holds(string realFolder, string program)
        => !RealPath.Comparer.Equals(realFolder, program) && RealPath.IsInside(program, realFolder);
}
