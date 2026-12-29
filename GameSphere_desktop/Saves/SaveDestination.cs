using GameSphere_desktop.Discovery;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Saves;

/// <summary>Where a downloaded save may not be written.</summary>
internal static class SaveDestination
{
    /// <summary>
    /// The file is a save that the app follows, or is in the folder of a save or of the game. True also when that cannot
    /// be told.
    /// </summary>
    public static bool IsOfTheGame(string destination, IReadOnlyList<LocalGame> games, int gameId, string title)
    {
        try
        {
            var full = Path.GetFullPath(destination);
            var folder = Path.GetDirectoryName(full);
            var real = folder is null ? full : Path.Combine(RealPath.Of(folder), Path.GetFileName(full));
            string[] written = [real, RealPath.Of(full)];
            // Also a world that the app never saw.
            if (written.Any(MinecraftWorlds.IsInsideWorld))
            {
                return true;
            }

            var followed = games.Select(game => game.SaveChoice?.Path).OfType<string>().Select(RealPath.Of);
            if (followed.Any(save => written.Contains(save, RealPath.Comparer)))
            {
                return true;
            }

            // An entry that waits for its game of the library, with the same title, can be it.
            var titles = games.Where(game => game.GameId == gameId).Select(game => GameTitle.Key(game.Title, game.IsProgram))
                .Append(GameTitle.Key(title, false)).OfType<string>().ToHashSet();
            var folders = games.Where(game => game.GameId == gameId
                    || game.GameId is null && GameTitle.Key(game.Title, game.IsProgram) is { } key && titles.Contains(key))
                .SelectMany(Folders).Select(RealPath.Of).ToList();
            return folders.Any(root => written.Any(file => RealPath.IsInside(file, root)));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return true;
        }
    }

    private static IEnumerable<string> Folders(LocalGame game)
    {
        var saves = (game.SaveQuestion?.Select(found => found.Path) ?? []).Append(game.SaveChoice?.Path);
        // A shortcut or a single program is in a folder of its own.
        var own = game.IsProgram || File.Exists(game.Path) ? Path.GetDirectoryName(game.Path) : game.Path;
        return saves.Select(Path.GetDirectoryName).Append(own).Where(found => !string.IsNullOrEmpty(found)).Select(found => found!);
    }
}
