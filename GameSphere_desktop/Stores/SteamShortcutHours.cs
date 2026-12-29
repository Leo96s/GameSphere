using GameSphere_desktop.Discovery;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Stores;

/// <summary>What Steam counted for a game of the library that was added to it from outside.</summary>
/// <param name="Own">Under the shortcut itself. 0 when nothing.</param>
/// <param name="SteamAppId">The number of the official game that the program says it is, when it has hours under it.</param>
/// <param name="Official">The minutes under that number. 0 without one.</param>
public sealed record ShortcutTime(int GameId, int Own, int? SteamAppId, int Official);

/// <summary>Reads from Steam in this PC the time of the games added to it from outside.</summary>
/// <param name="places">Where to look for Steam.</param>
/// <param name="chosenFolders">The folders that the person added to the search.</param>
/// <param name="log">Where the failures are noted.</param>
public sealed class SteamShortcutHours(IPlaces places, Func<IReadOnlyList<string>> chosenFolders, IErrorLog log)
{
    /// <param name="games">All the games of this PC.</param>
    /// <returns>Each game of the library with a shortcut that Steam counted something for.</returns>
    public IReadOnlyList<ShortcutTime> Read(IReadOnlyList<LocalGame> games, CancellationToken cancellationToken)
    {
        var wanted = games.Where(game => game is { Status: LocalGameStatus.InLibrary, GameId: not null, Shortcut: not null }).ToList();
        if (wanted.Count == 0)
        {
            return [];
        }

        var current = places.Current();
        SearchPlace[] all = [.. current, .. chosenFolders().Select(folder => new SearchPlace(folder, PlaceKind.Folder))];
        var accounts = new SteamSource(log).AccountTimes(all, cancellationToken);
        var roots = current.Where(place => place.Kind is PlaceKind.Disk or PlaceKind.System)
            .Select(place => Real(place.Root))
            .OfType<string>()
            .ToList();
        var times = new List<ShortcutTime>();
        foreach (var game in wanted)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var shortcut = game.Shortcut!;
            var id = shortcut.Id;
            // Only of the accounts that have this shortcut now, with this program, so that the time of another person or of
            // another game is never used.
            var own = accounts.Where(account => account.Shortcuts.Any(shortcut.IsSame)).ToList();
            // A number that two games hold says nothing of either.
            if (own.Count == 0 || games.Any(other => other.Id != game.Id && other.Shortcut?.Id == id))
            {
                continue;
            }

            var number = SteamAppIdFile.Read(
                shortcut.Program, game.IsProgram ? null : Real(game.Path), roots, log);
            // One of another game of this PC would give this one its hours.
            if (number is { } found && games.Any(other => other.Id != game.Id && other.SteamAppId == found))
            {
                number = null;
            }

            var official = number is { } appId ? own.Max(account => account.Minutes.GetValueOrDefault(appId)) : 0;
            var shortcutTime = own.Max(account => account.OwnTime(id));
            if (shortcutTime > 0 || official > 0)
            {
                times.Add(new ShortcutTime(game.GameId!.Value, shortcutTime, official > 0 ? number : null, official));
            }
        }

        return times;
    }

    private string? Real(string folder)
    {
        try
        {
            return RealPath.Of(folder);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            log.Write("Stores.Shortcuts", exception);
            return null;
        }
    }
}
