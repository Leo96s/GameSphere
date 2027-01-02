using System.Globalization;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>A game that the catalogue found.</summary>
public sealed class CatalogChoice(SiteCatalogGame game, Action chosen) : ObservableObject
{
    private bool _isChosen;

    public SiteCatalogGame Game { get; } = game;

    public string Title => Game.Title;

    public string Year => Game.ReleaseDate?.Year.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    public string Name => Year.Length == 0 ? Title : $"{Title}, {Year}";

    public bool IsChosen
    {
        get => _isChosen;
        set
        {
            if (Set(ref _isChosen, value) && value)
            {
                chosen();
            }
        }
    }
}

/// <summary>A game that is not on this PC, from the catalogue or written by hand.</summary>
public sealed class AddGameViewModel : ObservableObject
{
    private readonly AppSession _session;
    private readonly Texts _texts;
    private readonly Announcer _announcer;
    private string _query = string.Empty;
    private string _title = string.Empty;
    private string _date = string.Empty;
    private FilterOption _status;
    private Search _search;
    private bool _isAdding;
    private readonly Action<int> _added;
    // What was sent with no way to know whether it arrived, and what the library had before.
    private (string Title, HashSet<int> Before)? _unsure;
    private Func<string>? _error;
    private Func<string>? _titleError;
    private Func<string>? _dateError;
    private int _opening;

    /// <param name="back">Goes to the library.</param>
    /// <param name="added">Shows the page of the game that was added.</param>
    public AddGameViewModel(AppSession session, Texts texts, Announcer announcer, Action back, Action<int> added)
    {
        (_session, _texts, _announcer, _added) = (session, texts, announcer, added);
        Statuses = [.. Enum.GetValues<SiteGameStatus>().Select(status => new FilterOption(status.ToString(), () => SiteTexts.Of(texts, status)))];
        _status = Backlog;
        BackCommand = new Command(back);
        SearchCommand = new AsyncCommand(FindAsync);
        AddCommand = new AsyncCommand(() => AddAsync(_added), () => CanAdd);
        RetryCommand = new AsyncCommand(async () =>
        {
            await session.Library.RefreshAsync();
            RaiseState();
        });
        session.Library.Changed += RaiseState;
        texts.PropertyChanged += (_, _) =>
        {
            foreach (var status in Statuses)
            {
                status.Refresh();
            }

            RaiseState();
        };
    }

    private enum Search
    {
        None,
        Running,
        Found,
        NotFound,
        Failed,
    }

    private FilterOption Backlog => Statuses[(int)SiteGameStatus.Backlog];

    public Command BackCommand { get; }

    public AsyncCommand SearchCommand { get; private set; }

    public AsyncCommand AddCommand { get; private set; }

    public AsyncCommand RetryCommand { get; }

    public string OfflineText => _texts[_session.IsWaking ? TextKey.WakingLong : TextKey.AddGameOffline];

    public bool IsOffline => _session.Library.Failure == ApiFailure.Offline;

    public bool IsOnline => !IsOffline;

    public string Query
    {
        get => _query;
        set => Set(ref _query, value ?? string.Empty);
    }

    public IReadOnlyList<CatalogChoice> Results { get; private set; } = [];

    public bool IsSearching => _search == Search.Running;

    public string SearchText => _texts[IsSearching ? TextKey.CatalogSearching : TextKey.CatalogSearch];

    public bool ShowsResults => _search == Search.Found;

    public bool HasCatalogFailed => _search == Search.Failed;

    public bool HasFoundNothing => _search == Search.NotFound;

    public bool ByHand => _search is Search.NotFound or Search.Failed;

    public bool ShowsStatus => !IsSearching;

    public string Title
    {
        get => _title;
        set => Set(ref _title, value ?? string.Empty);
    }

    public string Date
    {
        get => _date;
        set => Set(ref _date, value ?? string.Empty);
    }

    /// <summary>Something written in the form and not added.</summary>
    public bool HasUnsavedText => !string.IsNullOrWhiteSpace(_query) || !string.IsNullOrWhiteSpace(_title)
        || !string.IsNullOrWhiteSpace(_date);

    public IReadOnlyList<FilterOption> Statuses { get; }

    public FilterOption Status
    {
        get => _status;
        set
        {
            // A list forgets what was selected while it is drawn again.
            if (value is not null)
            {
                Set(ref _status, value);
            }
        }
    }

    public string? TitleError => _titleError?.Invoke();

    public bool HasTitleError => _titleError is not null;

    public string? DateError => _dateError?.Invoke();

    public bool HasDateError => _dateError is not null;

    public string? Error => _error?.Invoke();

    public bool HasError => _error is not null;

    public string AddText => _texts[_isAdding ? TextKey.AddingGame : _unsure is null ? TextKey.AddToLibrary : TextKey.TryAgain];

    private bool CanAdd => !_isAdding && IsOnline && (ByHand || Results.Any(result => result.IsChosen));

    /// <summary>An empty page, without what was there before.</summary>
    public void Open()
    {
        _opening++;
        // New ones, so that what the last opening still waits for blocks nothing here.
        SearchCommand = new AsyncCommand(FindAsync);
        AddCommand = new AsyncCommand(() => AddAsync(_added), () => CanAdd);
        _unsure = null;
        (_query, _title, _date, _status, _search, Results) = (string.Empty, string.Empty, string.Empty, Backlog, Search.None, []);
        (_isAdding, _error, _titleError, _dateError) = (false, null, null, null);
        RaiseState();
    }

    /// <summary>Another page is shown: what is still to come does not change this one.</summary>
    public void Leave() => _opening++;

    private void RaiseState()
    {
        RaiseAll();
        AddCommand.Refresh();
    }

    private async Task FindAsync()
    {
        var query = _query.Trim();
        if (query.Length == 0 || IsOffline)
        {
            return;
        }

        var opening = _opening;
        (_search, Results, _error) = (Search.Running, [], null);
        RaiseState();
        var outcome = await _session.Account.RunAsync((site, token) => site.SearchCatalogAsync(query, token));
        if (outcome is null || opening != _opening)
        {
            return;
        }

        if (outcome.Answer is { } found)
        {
            Results = [.. found.Select(game => new CatalogChoice(game, RaiseState))];
            _search = found.Count > 0 ? Search.Found : Search.NotFound;
            if (Results.Count > 0)
            {
                Results[0].IsChosen = true;
            }
        }
        else
        {
            _search = Search.Failed;
        }

        if (ByHand)
        {
            _title = query;
        }

        RaiseState();
    }

    // What the person wrote by hand, or null when something is wrong in it.
    private NewGame? Written(SiteGameStatus status)
    {
        var (title, written) = (_title.Trim(), _date.Trim());
        _titleError = title.Length == 0 ? () => _texts[TextKey.TitleMissing] : null;
        DateOnly? released = null;
        if (written.Length > 0 && DateOnly.TryParseExact(written, "d/M/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            released = date;
        }

        _dateError = written.Length > 0 && released is null ? () => _texts[TextKey.DateInvalid] : null;
        return _titleError is null && _dateError is null
            ? new NewGame(title, string.Empty, [], released, SiteCardColor.Slate, status, null)
            : null;
    }

    private async Task AddAsync(Action<int> show)
    {
        var status = Enum.Parse<SiteGameStatus>(_status.Value);
        var chosen = Results.FirstOrDefault(result => result.IsChosen)?.Game;
        _error = null;
        var game = ByHand ? Written(status)
            : chosen is null ? null
            : new NewGame(chosen.Title, chosen.Description ?? string.Empty, chosen.Genres, chosen.ReleaseDate, SiteCardColor.Slate, status,
                chosen.Id);
        if (game is null)
        {
            RaiseState();
            return;
        }

        var opening = _opening;
        _isAdding = true;
        RaiseState();
        SiteGame? added = null;
        var before = Listed().Select(found => found.Id).ToHashSet();
        // After an answer that nobody knows, it is looked for before it is sent again.
        var isUnknown = false;
        if (_unsure is { } unsure && unsure.Title == game.Title)
        {
            before = unsure.Before;
            isUnknown = !await _session.Library.ReadNowAsync();
            added = isUnknown ? null : Arrived();
        }

        ApiException? failure = null;
        if (added is null && !isUnknown)
        {
            var outcome = await _session.Account.RunAsync((site, token) => site.AddGameAsync(game, token));
            if (outcome is null)
            {
                _isAdding &= opening != _opening;
                return;
            }

            (added, failure) = (outcome.Answer, outcome.Failure);
            if (failure is { NeverSent: false, Kind: ApiFailure.Offline or ApiFailure.Server, Code: null })
            {
                // It can have arrived, which only a reading that starts now can tell.
                isUnknown = !await _session.Library.ReadNowAsync();
                added = isUnknown ? null : Arrived();
            }
        }

        var isHere = opening == _opening;
        if (isHere)
        {
            _isAdding = false;
            _unsure = isUnknown ? (game.Title, before) : null;
        }

        if (added is null)
        {
            Func<string> why;
            if (isUnknown)
            {
                why = () => _texts.With(TextKey.AddNotConfirmed, game.Title);
            }
            else
            {
                var key = Why(failure!);
                why = () => _texts[key];
            }

            if (isHere)
            {
                _error = why;
                if (failure?.Code == "catalog_unavailable")
                {
                    (_search, _title) = (Search.Failed, _query.Trim());
                }

                RaiseState();
            }
            else
            {
                _announcer.Say(isUnknown ? why() : _texts.With(TextKey.GameSaid, game.Title, why()));
            }

            return;
        }

        _session.Library.Add(added);
        _session.Library.Invalidate();
        var same = new SameGames();
        same.Add(game.Title, catalogId: game.CatalogId ?? added.CatalogId);
        same.Add(added.Title);
        await _session.RestoreRemovedAsync(same, added);
        if (opening == _opening)
        {
            show(added.Id);
        }

        _announcer.Say(_texts.With(TextKey.GameAdded, added.Title));

        IEnumerable<SiteGame> Listed() => _session.Library.Library?.Games ?? [];

        SiteGame? Arrived() => Listed().FirstOrDefault(found =>
            !before.Contains(found.Id) && found.Title.Equals(game.Title, StringComparison.OrdinalIgnoreCase));
    }

    private static TextKey Why(ApiException failure) => failure.Code switch
    {
        "title_taken" => TextKey.TitleTaken,
        "catalog_game_not_found" => TextKey.CatalogGone,
        "catalog_unavailable" => TextKey.WhyCatalog,
        _ => failure.Kind switch
        {
            ApiFailure.Offline => TextKey.ChangeOffline,
            ApiFailure.Limited => TextKey.TooManyBody,
            _ => TextKey.ChangeFailed,
        },
    };
}
