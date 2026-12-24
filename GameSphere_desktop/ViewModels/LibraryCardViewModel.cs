using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>What happens with a game in this PC.</summary>
public enum CardSign
{
    None,
    Playing,
    Queued,
    Choose,
    Refused,
    Confirm,
}

/// <summary>A card of the library: a game of the account, of this PC, or both.</summary>
public sealed class LibraryCardViewModel : ObservableObject
{
    private readonly AppSession _session;
    private readonly Texts _texts;
    private CoverViewModel? _siteCover;
    private string? _coverUrl;
    private int _reads;

    public LibraryCardViewModel(AppSession session, Texts texts, Action<LibraryCardViewModel> open)
    {
        (_session, _texts) = (session, texts);
        OpenCommand = new Command(() => open(this));
    }

    public Command OpenCommand { get; }

    /// <summary>Null when the account does not have it, or was not read.</summary>
    public SiteGame? Site { get; private set; }

    /// <summary>Null when it is not in this PC.</summary>
    public GameViewModel? Pc { get; private set; }

    public string Title => Site?.Title ?? Pc!.Title;

    public CardSign Sign => Pc?.Activity switch
    {
        GameActivity.Playing => CardSign.Playing,
        GameActivity.Queued => CardSign.Queued,
        GameActivity.ToChoose => CardSign.Choose,
        GameActivity.Refused => CardSign.Refused,
        _ => Pc?.Game?.Status switch
        {
            LocalGameStatus.ToConfirm => CardSign.Confirm,
            LocalGameStatus.Waiting => CardSign.Queued,
            _ => CardSign.None,
        },
    };

    public bool HasSign => Sign != CardSign.None;

    /// <summary>The person has something to answer.</summary>
    public bool IsSignAction => Sign is CardSign.Choose or CardSign.Refused or CardSign.Confirm;

    public string SignText => Sign switch
    {
        CardSign.Playing => _texts[TextKey.SignPlaying],
        CardSign.Queued => _texts[TextKey.StateQueued],
        CardSign.Choose => _texts[TextKey.SignChoose],
        CardSign.Refused => Pc!.State,
        CardSign.Confirm => _texts[TextKey.ToConfirm],
        _ => string.Empty,
    };

    public bool IsPlaying => Sign == CardSign.Playing;

    public bool IsQueued => Sign == CardSign.Queued;

    public bool IsChoose => Sign == CardSign.Choose;

    public bool IsRefused => Sign == CardSign.Refused;

    public bool IsDoubt => Sign == CardSign.Confirm;

    public bool ShowsFacts => !IsDoubt;

    public string Status => Site is { } site ? SiteTexts.Of(_texts, site.Status) : Pc!.State;

    public string Hours => Site is { } site ? SiteTexts.Hours(_texts, site.PlayTime.Minutes) : Pc!.HoursFound;

    public string Achievements => Site?.Progress is { Total: > 0 } progress
        ? $"{progress.Completed.ToString("N0", _texts.Culture)}/{progress.Total.ToString("N0", _texts.Culture)}"
        : _texts[TextKey.NotReadYet];

    public string LastSave => Site?.Progress?.LastSaveAt is { } time
        ? _texts.Age(TimeZoneInfo.ConvertTime(time, _session.Clock.LocalTimeZone), _session.Clock.GetLocalNow())
        : _texts[TextKey.NoneYet];

    public double Ratio => Site?.Progress is { Total: > 0 } progress ? (double)progress.Completed / progress.Total : 0;

    public bool HasProgress => Site?.Progress is { Total: > 0 };

    /// <summary>For the blocks of the card, which has none below zero.</summary>
    public double Blocks => HasProgress ? Ratio : -1;

    public int ColourNumber => Site is { } site ? SiteTexts.Colour(site.CardColor) : Pc!.ColourNumber;

    public CoverViewModel Cover => _siteCover ?? Pc?.Cover ?? NoCover;

    /// <summary>What a screen reader says of the card.</summary>
    public string Name => HasSign ? $"{Title}, {SignText.ToLower(_texts.Culture)}" : Title;

    public string Facts => IsDoubt
        ? _texts[TextKey.DoubtCard]
        : $"{_texts[TextKey.Status]} {Status}, {_texts[TextKey.Hours]} {Hours}, {_texts[TextKey.AchievementsTitle]} {Achievements}, "
            + $"{_texts[TextKey.LastSave]} {LastSave}";

    private static CoverViewModel NoCover { get; } = new(bring: null);

    public void Update(SiteGame? site, GameViewModel? pc)
    {
        (Site, Pc) = (site, pc);
        if (site?.CoverUrl != _coverUrl)
        {
            _coverUrl = site?.CoverUrl;
            _siteCover = _coverUrl is null ? null : new CoverViewModel(() => _session.Library.CoverAsync(site!));
        }

        if (_reads != _session.Library.Reads)
        {
            _reads = _session.Library.Reads;
            _siteCover?.Retry();
            pc?.Cover.Retry();
        }

        RaiseAll();
    }
}
