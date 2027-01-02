using GameSphere_desktop.Copies;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Records;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Startup;
using GameSphere_desktop.Stores;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tracking;
using GameSphere_desktop.Updates;

namespace GameSphere_desktop.ViewModels;

public delegate Task<SearchResult> FindGames(
    IReadOnlyList<SearchPlace> places, IProgress<SearchProgress>? progress, CancellationToken cancellationToken);

/// <summary>What <see cref="AppSession"/> needs from outside, so that it never reaches for the real PC by itself.</summary>
public sealed class AppParts
{
    public required LocalState State { get; init; }

    public required IPlaces Places { get; init; }

    public required FindGames Find { get; init; }

    public required Outbox Outbox { get; init; }

    public required IRunningPrograms Programs { get; init; }

    /// <summary>What Heroic keeps in this PC.</summary>
    public required HeroicSession Heroic { get; init; }

    /// <summary>Where the copies of the files of games that the app changes are kept.</summary>
    public string RocketLeagueBackups { get; init; } = Path.Combine(Path.GetTempPath(), "gamesphere-rocket-league");

    public required EpicPlayTimeClient Epic { get; init; }

    public required ISaveFolders SaveFolders { get; init; }

    /// <summary>The game folders of Minecraft. Null when nothing of it is followed.</summary>
    public IMinecraftFolders? Minecraft { get; init; }

    /// <summary>The full copies of worlds and of big saves.</summary>
    public required CopyService Copies { get; init; }

    /// <summary>Makes the connection to an address. The function opens the browser.</summary>
    public required Func<ServerAddress, Func<Uri, Task>, IServerLink> Connect { get; init; }

    public required Func<Uri, Task> OpenBrowser { get; init; }

    /// <summary>The file of a cover, or null when there is none.</summary>
    public required Func<string, CancellationToken, Task<string?>> GetCover { get; init; }

    /// <summary>The file of the icon of a Steam achievement, or null when there is none.</summary>
    public required Func<string, CancellationToken, Task<string?>> GetIcon { get; init; }

    /// <summary>Deletes the covers and the icons kept in this PC. False when something stayed.</summary>
    public required Func<bool> ClearImages { get; init; }

    /// <summary>What was last read of the account.</summary>
    public required LibraryCache Cache { get; init; }

    /// <summary>The new versions of the app.</summary>
    public required IUpdater Updater { get; init; }

    /// <summary>Opening with the system.</summary>
    public required IAutostart Autostart { get; init; }

    /// <summary>What the app is opened with again after an update, besides the tray.</summary>
    public IReadOnlyList<string> RestartArguments { get; init; } = [];

    /// <summary>Where the records of games are looked for. Nowhere when not said.</summary>
    public RecordFolders Records { get; init; } = new(null, null, null);

    /// <summary>Whether the server is waking up. Null when nothing follows it.</summary>
    public ServerWake? Wake { get; init; }

    public required TimeProvider Clock { get; init; }

    public required IErrorLog Log { get; init; }

    /// <summary>Runs something in the thread of the window.</summary>
    public required Action<Action> OnUi { get; init; }
}
