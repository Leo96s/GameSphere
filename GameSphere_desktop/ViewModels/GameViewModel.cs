using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>What the background work knows of a game. <see cref="None"/> leaves what the import knows.</summary>
public enum GameActivity
{
    None,
    Playing,
    /// <summary>Closed, and its save is still being looked for.</summary>
    Checking,
    ToChoose,
    Queued,
    Refused,
    UpToDate,
}

/// <summary>A game as a memory card and as a line of the list.</summary>
public sealed class GameViewModel : ObservableObject
{
    internal const int CardColours = 8;
    private readonly Texts _texts;
    private readonly GameStore _store;
    private readonly int? _minutes;

    public GameViewModel(AppSession session, Texts texts, LocalGame game)
        : this(session, texts, game.Title, game.Store, game.Path, game.Minutes, game.CoverUrl)
    {
        Game = game;
    }

    /// <summary>A game that the search has just found.</summary>
    public GameViewModel(AppSession session, Texts texts, FoundGame game)
        : this(session, texts, game.Title, game.Store, game.Path, game.Minutes, null)
    {
    }

    private GameViewModel(AppSession session, Texts texts, string title, GameStore store, string path, int? minutes, string? coverUrl)
    {
        (_texts, _store, _minutes) = (texts, store, minutes);
        (Title, Path) = (title, path);
        Cover = new CoverViewModel(session, coverUrl);
        ColourNumber = NumberOf(title);
    }

    /// <summary>Null while the search is running.</summary>
    public LocalGame? Game { get; }

    public string Title { get; }

    public string Path { get; }

    public CoverViewModel Cover { get; }

    /// <summary>Which of the card colours it has. Always the same for the same title.</summary>
    public int ColourNumber { get; }

    public string Store => _texts.Store(_store);

    public bool WasAlreadyThere => Game is { Status: LocalGameStatus.InLibrary, IsNew: false };

    public bool IsInLibrary => Game?.Status == LocalGameStatus.InLibrary;

    public bool IsToConfirm => Game?.Status == LocalGameStatus.ToConfirm;

    public bool IsWaiting => Game?.Status == LocalGameStatus.Waiting;

    /// <summary>The time played, as the card shows it.</summary>
    public string Hours => WasAlreadyThere ? _texts[TextKey.AlreadyThere]
        : _minutes is { } minutes ? _texts.Hours(minutes)
        : _texts[TextKey.HoursUnknown];

    public string HoursFound => _minutes is { } minutes ? _texts.Hours(minutes) : _texts[TextKey.HoursNotHere];

    /// <summary>Only the list of the library sets it.</summary>
    public GameActivity Activity { get; private set; }

    public string State => _texts[Activity switch
    {
        GameActivity.Playing => TextKey.StatePlaying,
        GameActivity.Checking => TextKey.StateChecking,
        GameActivity.ToChoose => TextKey.StateToChoose,
        GameActivity.Queued => TextKey.StateQueued,
        GameActivity.Refused => Game is { SaveRefusal: null, SessionRefusal: GameDetailViewModel.SessionInvalid }
            ? TextKey.StateHoursRefused
            : TextKey.StateRefused,
        GameActivity.UpToDate => TextKey.StateUpToDate,
        _ => Game?.Status switch
        {
            LocalGameStatus.InLibrary => TextKey.InLibrary,
            LocalGameStatus.ToConfirm or LocalGameStatus.ToValidate => TextKey.ToConfirm,
            LocalGameStatus.Skipped => TextKey.NotAdded,
            _ => TextKey.Waiting,
        },
    }];

    public bool ShowsCheck => Activity == GameActivity.UpToDate || (Activity == GameActivity.None && IsInLibrary);

    public bool ShowsInfo => Activity == GameActivity.ToChoose || (Activity == GameActivity.None && IsToConfirm);

    public bool ShowsClock => Activity is GameActivity.Checking or GameActivity.Queued || (Activity == GameActivity.None && IsWaiting);

    public bool ShowsPlay => Activity == GameActivity.Playing;

    public bool ShowsWarn => Activity == GameActivity.Refused;

    /// <summary>What a screen reader says of the card.</summary>
    public string Description => $"{Title}, {Store}, {Hours}";

    /// <summary>What a screen reader says of the line.</summary>
    public string DescriptionWithState => $"{Title}, {State}";

    public void RefreshTexts() => RaiseAll();

    public void Show(GameActivity activity)
    {
        if (Activity != activity)
        {
            Activity = activity;
            RaiseAll();
        }
    }

    internal static int NumberOf(string title)
    {
        // The hash of .NET changes each time the app opens.
        var sum = title.Aggregate(0u, (hash, letter) => (hash * 31) + letter);
        return (int)(sum % CardColours);
    }
}
