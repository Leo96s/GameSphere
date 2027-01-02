using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>A game of the Steam account: to import, or to be where the hours of a game come from.</summary>
public sealed class SteamRow : ObservableObject
{
    private readonly Texts _texts;
    private readonly Action _changed;
    private bool _isPicked;

    internal SteamRow(SteamOwnedGame game, Texts texts, Action changed, Func<SteamRow, Task> use)
    {
        (Game, _texts, _changed) = (game, texts, changed);
        UseCommand = new AsyncCommand(() => use(this));
    }

    public SteamOwnedGame Game { get; }

    public string Name => Game.Name;

    public string Time => Game.Minutes > 0 ? _texts.Duration(Game.Minutes) : "0 h";

    public string PickName => _texts.With(TextKey.EpicPickName, Name, Time);

    public string UseName => _texts.With(TextKey.UseSteamGameName, Name);

    public AsyncCommand UseCommand { get; }

    public bool IsPicked
    {
        get => _isPicked;
        set
        {
            if (Set(ref _isPicked, value))
            {
                _changed();
            }
        }
    }

    internal void Translate() => RaiseAll();
}

/// <summary>
/// The games of the Steam account: which ones to add to the library, or which one gives its hours to a game of it.
/// </summary>
public sealed class SteamGamesViewModel : ObservableObject
{
    // The most that the site takes in one request.
    private const int Batch = 100;
    private readonly AppSession _session;
    private readonly Texts _texts;
    private readonly Announcer _announcer;
    private readonly Action<DialogViewModel> _ask;
    private readonly Action<int?> _back;
    private readonly Action _done;
    private List<SteamRow> _all = [];
    private int? _gameId;
    private string _search = string.Empty;
    private bool _isImporting;
    private ApiException? _failure;
    private Func<string>? _error;
    private int _opening;
    // Sent with no way to know whether they got in.
    private readonly HashSet<int> _unsure = [];
    // Got in from an opening that was left, after this one started.
    private readonly HashSet<int> _gotIn = [];

    /// <param name="ask">Shows a question over the window.</param>
    /// <param name="back">Goes to the page of the game when one is being chosen for it, and to Steam otherwise.</param>
    /// <param name="done">All that was picked is in the library.</param>
    public SteamGamesViewModel(
        AppSession session, Texts texts, Announcer announcer, Action<DialogViewModel> ask, Action<int?> back, Action done)
    {
        (_session, _texts, _announcer, _ask, _back, _done) = (session, texts, announcer, ask, back, done);
        BackCommand = new Command(() => back(_gameId));
        ImportCommand = new AsyncCommand(ImportAsync, () => !_isImporting && _all.Any(row => row.IsPicked));
        RetryCommand = new AsyncCommand(() => OpenAsync(_gameId));
        texts.PropertyChanged += (_, _) =>
        {
            foreach (var row in _all)
            {
                row.Translate();
            }

            RaiseState();
        };
    }

    public Command BackCommand { get; }

    public AsyncCommand ImportCommand { get; }

    public AsyncCommand RetryCommand { get; }

    /// <summary>One game is chosen for a game of the library, instead of importing many.</summary>
    public bool IsPicking => _gameId is not null;

    public bool IsImportMode => !IsPicking;

    public string BackText => _texts[IsPicking ? TextKey.BackToGame : TextKey.BackToSteam];

    public bool IsLoading { get; private set; }

    public bool HasFailed => _failure is not null;

    public string FailedBody => _session.IsWaking ? _texts[TextKey.WakingLong] : _failure is { Kind: ApiFailure.Offline } ? _texts[TextKey.SteamListOffline]
        : _failure is null ? string.Empty
        : Why(_failure);

    public bool IsEmpty => !IsLoading && !HasFailed && _all.Count == 0;

    public bool ShowsList => !IsLoading && !HasFailed && !IsEmpty;

    public string Heading => _texts[IsEmpty && IsImportMode ? TextKey.SteamNoneTitle
        : IsPicking ? TextKey.ChooseSteamGame
        : TextKey.SteamGamesTitle];

    public string EmptyBody => _texts[IsPicking ? TextKey.SteamNoMatch : TextKey.SteamNoneBody];

    public bool ShowsLede => ShowsList && IsImportMode;

    public string Search
    {
        get => _search;
        set
        {
            if (Set(ref _search, value ?? string.Empty))
            {
                Filter();
            }
        }
    }

    public IReadOnlyList<SteamRow> Rows { get; private set; } = [];

    public bool HasNoMatch => ShowsList && Rows.Count == 0;

    public bool ShowsFoot => ShowsList && (IsImportMode || HasError);

    public string Status => _all.Count(row => row.IsPicked) is > 0 and var picked
        ? _texts.With(picked == 1 ? TextKey.EpicPickedOne : TextKey.EpicPickedMany, picked, _all.Count)
        : _texts[TextKey.EpicPickSome];

    public bool HasError => _error is not null;

    public string? Error => _error?.Invoke();

    public string ImportText => HasError ? _texts[TextKey.TryAgain]
        : _all.Count(row => row.IsPicked) is > 0 and var picked
            ? _texts.Count(picked, TextKey.LooseJoinGamesOne, TextKey.LooseJoinGamesMany)
            : _texts[TextKey.LooseJoin];

    /// <summary>Reads the games again. What was picked before is forgotten.</summary>
    /// <param name="gameId">The game of the library that one is being chosen for, or null to import.</param>
    public async Task OpenAsync(int? gameId)
    {
        var opening = ++_opening;
        _unsure.Clear();
        _gotIn.Clear();
        (_gameId, _all, Rows, _search, _failure, _error, _isImporting, IsLoading) = (gameId, [], [], string.Empty, null, null, false, true);
        RaiseState();
        var outcome = await _session.Account.RunAsync((site, token) => site.SteamGamesAsync(token));
        if (outcome is null || opening != _opening)
        {
            return;
        }

        (IsLoading, _failure) = (false, outcome.Failure);
        _all =
        [
            .. (outcome.Answer ?? []).Where(game => gameId is not null || (!game.IsInLibrary && !_gotIn.Contains(game.AppId)))
                .OrderByDescending(game => game.Minutes).ThenBy(game => game.Name, StringComparer.Create(_texts.Culture, ignoreCase: true))
                .Select(game => new SteamRow(game, _texts, RaiseState, UseAsync)),
        ];
        Filter();
    }

    private void Filter()
    {
        var text = _search.Trim();
        Rows = text.Length == 0 ? _all : [.. _all.Where(row => row.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase))];
        RaiseState();
    }

    private void RaiseState()
    {
        RaiseAll();
        ImportCommand.Refresh();
    }

    private string Why(ApiException failure) => _texts[failure.Code switch
    {
        "steam_not_linked" => TextKey.WhySteamNotLinked,
        "steam_private" => TextKey.SteamPrivate,
        "steam_unavailable" => TextKey.SteamUnavailableNever,
        "steam_game_not_found" => TextKey.WhySteamGameGone,
        "catalog_unavailable" => TextKey.WhyCatalog,
        _ => failure.Kind switch
        {
            ApiFailure.Offline => TextKey.WhyNoConnection,
            ApiFailure.Limited => TextKey.TooManyBody,
            _ => TextKey.WhyNoAnswer,
        },
    }];

    private async Task ImportAsync()
    {
        var opening = _opening;
        var picked = _all.Where(row => row.IsPicked).ToList();
        var done = new List<SteamRow>();
        ApiException? failure = null;
        var unsure = new HashSet<int>(_unsure);
        var isUnknown = false;
        (_isImporting, _error) = (true, null);
        RaiseState();
        // Those of a try that nobody could check are looked for before they are sent again.
        if (picked.Any(row => unsure.Contains(row.Game.AppId)))
        {
            var read = await _session.Account.RunAsync((site, token) => site.SteamGamesAsync(token));
            if (read is null)
            {
                return;
            }

            if (read.Answer is { } now)
            {
                var there = now.Where(game => game.IsInLibrary).Select(game => game.AppId).ToHashSet();
                done.AddRange(picked.Where(row => there.Contains(row.Game.AppId)));
                unsure.Clear();
            }
            else
            {
                (failure, isUnknown) = (read.Failure, true);
            }
        }

        foreach (var batch in isUnknown ? [] : picked.Except(done).ToList().Chunk(Batch))
        {
            var ids = batch.Select(row => row.Game.AppId).ToList();
            var outcome = await _session.Account.RunAsync((site, token) => site.ImportSteamAsync(ids, token));
            if (outcome is null)
            {
                return;
            }

            if (outcome.Failure is { } failed)
            {
                failure = failed;
                if (failed is { NeverSent: false, Kind: ApiFailure.Offline or ApiFailure.Server, Code: null })
                {
                    // It can have arrived: the site says which are in the library now.
                    var read = await _session.Account.RunAsync((site, token) => site.SteamGamesAsync(token));
                    if (read is null)
                    {
                        return;
                    }

                    if (read.Answer is { } now)
                    {
                        var there = now.Where(game => game.IsInLibrary).Select(game => game.AppId).ToHashSet();
                        done.AddRange(batch.Where(row => there.Contains(row.Game.AppId)));
                        failure = done.Count == picked.Count ? null : failed;
                    }
                    else
                    {
                        isUnknown = true;
                        unsure.UnionWith(ids);
                    }
                }

                break;
            }

            done.AddRange(batch);
        }

        if (done.Count > 0)
        {
            var same = new SameGames();
            foreach (var row in done)
            {
                same.Add(row.Name, steamAppId: row.Game.AppId);
            }

            await _session.RestoreRemovedAsync(same);
            _session.Library.Invalidate();
            _session.Stores.Request();
        }

        var count = done.Count;
        Func<string>? error = failure is null ? null
            : isUnknown && count == 0 ? () => _texts[TextKey.SteamNotConfirmed]
            : isUnknown ? () => _texts.With(count == 1 ? TextKey.SteamNotConfirmedOne : TextKey.SteamNotConfirmedMany, count)
            : count == 0 ? () => _texts.With(TextKey.SteamNothingAdded, Why(failure))
            : () => _texts.With(count == 1 ? TextKey.SteamPartOne : TextKey.SteamPartMany, count, Why(failure));
        if (opening != _opening)
        {
            // The list opened again stops offering what got in.
            if (IsImportMode)
            {
                _gotIn.UnionWith(done.Select(row => row.Game.AppId));
                _all = [.. _all.Where(row => !_gotIn.Contains(row.Game.AppId))];
                Filter();
            }

            _announcer.Say(error?.Invoke() ?? _texts.Count(count, TextKey.SteamAddedOne, TextKey.SteamAddedMany));
            return;
        }

        _isImporting = false;
        _unsure.Clear();
        _unsure.UnionWith(unsure);
        _all = [.. _all.Except(done)];
        _error = error;
        Filter();
        if (failure is null)
        {
            _done();
            _announcer.Say(_texts.Count(count, TextKey.SteamAddedOne, TextKey.SteamAddedMany));
        }
    }

    // Asks first when the game already has hours from Steam, because its achievements can be of another game.
    private async Task UseAsync(SteamRow row)
    {
        if (_gameId is not { } gameId)
        {
            return;
        }

        var opening = _opening;
        var hasHours = _session.Library.Library?.Games.FirstOrDefault(game => game.Id == gameId)?.PlayTime.Sources
            .Any(source => source.Source == SitePlayTimeSource.Steam) == true;
        if (!hasHours)
        {
            _error = null;
            RaiseState();
            var why = await ChooseAsync(gameId, row.Game.AppId);
            if (opening != _opening)
            {
                if (why is not null)
                {
                    var title = _session.Library.Library?.Games.FirstOrDefault(game => game.Id == gameId)?.Title;
                    _announcer.Say(title is null ? why() : _texts.With(TextKey.GameSaid, title, why()));
                }
            }
            else if (why is null)
            {
                _back(gameId);
            }
            else
            {
                _error = why;
                RaiseState();
            }

            return;
        }

        var isDone = false;
        _ask(new DialogViewModel(
            () => _texts[TextKey.SteamChangeAsk], () => _texts[TextKey.SteamChangeBody], () => _texts[TextKey.SteamChange],
            () => _texts[TextKey.Cancel], () => Task.CompletedTask)
        {
            RetryText = () => _texts[TextKey.TryAgain],
            Attempt = async () =>
            {
                var why = await ChooseAsync(gameId, row.Game.AppId);
                isDone = why is null;
                return why;
            },
            Then = () =>
            {
                // Unless the person left this page meanwhile.
                if (isDone && opening == _opening)
                {
                    _back(gameId);
                }

                return Task.CompletedTask;
            },
        });
    }

    /// <returns>Null when it was done, or when the account left meanwhile.</returns>
    private async Task<Func<string>?> ChooseAsync(int gameId, int appId)
    {
        if (_session.Changes.IsBusy(gameId))
        {
            return () => _texts[TextKey.ChangeBusy];
        }

        var outcome = await _session.Changes.RunAsync(gameId, (site, token) => site.ChooseSteamGameAsync(gameId, appId, token));
        if (outcome is { Failure: { } failure })
        {
            return () => Why(failure);
        }

        if (outcome is { Answer: { } answer })
        {
            _session.Library.Apply(answer);
            _session.Library.Invalidate();
            _announcer.Say(_texts[TextKey.SteamGameChosen]);
        }

        return null;
    }

    /// <summary>Another page is shown: what is still to come does not move the person.</summary>
    public void Leave() => _opening++;
}
