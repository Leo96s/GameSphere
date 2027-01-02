using GameSphere_desktop.Discovery;
using GameSphere_desktop.Saves;

namespace GameSphere_desktop.Sync;

public enum LocalGameStatus
{
    /// <summary>Still to be sent.</summary>
    Waiting,
    InLibrary,
    ToConfirm,
    /// <summary>The person does not want it in the library.</summary>
    Skipped,
    /// <summary>
    /// Found outside the stores, and the person did not say yet that it is a game. Nothing of it leaves the PC.
    /// </summary>
    ToValidate,
}

/// <param name="Program">Next to which the file with the number was found.</param>
public sealed record RecordNumber(int AppId, string Program);

public sealed record LastSession(DateTimeOffset StartedAt, int Minutes)
{
    /// <summary>The <see cref="PendingSession.Key"/>, so that what it won is not given to another.</summary>
    public Guid Key { get; init; }

    /// <summary>How many achievements it won, and their XP.</summary>
    public int Achievements { get; init; }

    public int Xp { get; init; }

    /// <summary>The chosen save did not change while it was open.</summary>
    public bool IsSaveUnchanged { get; init; }
}

/// <param name="Id">The name of the statistics file, which tells the player.</param>
/// <param name="File">The statistics file of this player in the world.</param>
/// <param name="Name">From <c>usercache.json</c>. Null when nobody knows it.</param>
/// <param name="Hours">Played in this world, or null when the file does not say.</param>
public sealed record PlayerCandidate(string Id, string File, string? Name, DateTimeOffset ChangedAt, double? Hours);

/// <summary>Which of these players is the person, in a world that several changed.</summary>
/// <param name="World">The key of the world.</param>
public sealed record WorldQuestion(string World, string Name, IReadOnlyList<PlayerCandidate> Candidates)
{
    /// <summary>The <see cref="World"/> key has the seed of the world.</summary>
    public bool HasSeed { get; init; }
}

/// <summary>A game found in this PC and what was decided about it.</summary>
public sealed record LocalGame(
    Guid Id, string Title, GameStore Store, string Path, int? SteamAppId, int? Minutes, bool NeedsConfirmation, LocalGameStatus Status)
{
    /// <summary>The person said that this game, found outside the stores, is one.</summary>
    public bool IsValidated { get; init; }

    /// <summary>
    /// The person removed it from the library, so nothing adds it again by itself. Always <see cref="LocalGameStatus.Skipped"/>.
    /// </summary>
    public bool IsRemoved { get; init; }

    /// <summary>As in <see cref="FoundGame.IsProgram"/>.</summary>
    public bool IsProgram { get; init; }

    /// <summary>How Heroic knows it. Null when Heroic never installed it.</summary>
    public HeroicGame? Heroic { get; init; }

    /// <summary>How Steam knows it, when the person added it there from outside. Null otherwise.</summary>
    public SteamShortcut? Shortcut { get; init; }

    /// <summary>The number that was found next to a program further in the folder, while the game was open.</summary>
    public RecordNumber? RecordNumber { get; set; }

    /// <summary>The game of the library. Null while it is not there.</summary>
    public int? GameId { get; init; }

    /// <summary>If this app added it. Null while it is not in the library.</summary>
    public bool? IsNew { get; init; }

    public string? CoverUrl { get; init; }

    /// <summary>What it can be, the best one first.</summary>
    public IReadOnlyList<CatalogMatch> Candidates { get; init => field = value ?? []; } = [];

    /// <summary>The person already chose, so it is sent without asking again.</summary>
    public bool IsDecided { get; init; }

    /// <summary>The candidate that the person chose. Null with <see cref="IsDecided"/> means only the name.</summary>
    public int? CatalogId { get; init; }

    /// <summary>Which file is the save. Null while nobody knows.</summary>
    public SaveChoice? SaveChoice { get; init; }

    /// <summary>The SHA-256 of the last save that the server accepted.</summary>
    public string? SaveHash { get; init; }

    /// <summary>When the save that the server accepted last was taken.</summary>
    public DateTimeOffset? SaveSentAt { get; init; }

    /// <summary>The files to choose from, while the question has no answer.</summary>
    public IReadOnlyList<SaveCandidate>? SaveQuestion { get; init; }

    public LastSession? LastSession { get; init; }

    /// <summary>The SHA-256 of the statistics that the server accepted last, for each world of Minecraft.</summary>
    public IReadOnlyDictionary<string, string>? WorldHashes { get; init; }

    /// <summary>The worlds of Minecraft that wait to know who the person is, the oldest first.</summary>
    public IReadOnlyList<WorldQuestion>? PlayerQuestions { get; init; }

    /// <summary>The players of Minecraft that the person said to be. They never leave this PC.</summary>
    public IReadOnlyList<string>? Players { get; init; }

    /// <summary>
    /// Of Minecraft: since when its worlds still have to be looked at. Written when it opens, so that the end of a session is
    /// not lost when the app closes first.
    /// </summary>
    public DateTimeOffset? WorldsSince { get; init; }

    /// <summary>Why the chosen save changed in the last session and was not sent.</summary>
    public SaveFlaw SaveProblem { get; init; }

    /// <summary>The code with which the server refused a session, until one is accepted.</summary>
    public string? SessionRefusal { get; init; }

    /// <summary>The code with which the server refused a save, until one is accepted.</summary>
    public string? SaveRefusal { get; init; }

    /// <summary>The person removed its game from the library. The chosen save stays.</summary>
    internal LocalGame Removed() => this with
    {
        Status = LocalGameStatus.Skipped, IsRemoved = true, GameId = null, IsNew = null, SaveHash = null, SaveSentAt = null,
        SaveQuestion = null, SessionRefusal = null, SaveRefusal = null, WorldHashes = null, PlayerQuestions = null,
        WorldsSince = null, RecordNumber = null,
    };

    internal static LocalGame From(FoundGame found) => new(
        Guid.NewGuid(), found.Title, found.Store, found.Path, found.SteamAppId, found.Minutes, found.NeedsConfirmation,
        found.Store == GameStore.Folder ? LocalGameStatus.ToValidate : LocalGameStatus.Waiting)
    {
        IsProgram = found.IsProgram,
        Heroic = found.Heroic,
        Shortcut = found.Shortcut,
    };

    /// <summary>Adds what a new search knows, without losing what was decided.</summary>
    /// <param name="found">What was found.</param>
    /// <param name="isSameSearch">This search already found the game once, so the most hours stay.</param>
    internal LocalGame With(FoundGame found, bool isSameSearch)
    {
        // A folder that the person never said anything about, also one left out in an earlier version.
        var isUnanswered = Status == LocalGameStatus.ToValidate
            || (Status == LocalGameStatus.Skipped && Store == GameStore.Folder && !IsValidated && !IsDecided);
        // A store knows it, so there is nothing to ask.
        if (isUnanswered && !IsRemoved && found.Store != GameStore.Folder)
        {
            return From(found) with { Id = Id, LastSession = LastSession, Shortcut = found.Shortcut ?? Shortcut };
        }

        var isBetter = SteamAppId is null && found.SteamAppId is not null;
        var isClearer = isBetter || (NeedsConfirmation && !found.NeedsConfirmation);
        // In the same store, another path means that the game was moved.
        var isMoved = isBetter || Store == found.Store;
        var game = isBetter ? this with { Title = found.Title, Store = found.Store, SteamAppId = found.SteamAppId } : this;
        return game with
        {
            Path = isMoved ? found.Path : Path,
            Heroic = found.Heroic ?? Heroic,
            Shortcut = found.Shortcut ?? Shortcut,
            IsProgram = isMoved ? found.IsProgram : IsProgram,
            // Not the most ever seen, which could be of another Steam account.
            Minutes = isSameSearch && !(Minutes is null || found.Minutes > Minutes) ? Minutes : found.Minutes,
            NeedsConfirmation = NeedsConfirmation && found.NeedsConfirmation,
            // What nobody could recognise before may be recognised now.
            Status = Status == LocalGameStatus.ToConfirm && isClearer ? LocalGameStatus.Waiting : Status,
        };
    }

    /// <summary>What an earlier version of the app left without the person saying that it is a game.</summary>
    internal LocalGame Migrated() =>
        Store != GameStore.Folder || IsValidated ? this
        : IsDecided || Status == LocalGameStatus.InLibrary ? this with { IsValidated = true }
        : Status is LocalGameStatus.Waiting or LocalGameStatus.ToConfirm
            // The candidates came from the name, which was not to be sent.
            ? this with { Status = LocalGameStatus.ToValidate, Candidates = [], CoverUrl = null, SaveQuestion = null }
            : this;
}
