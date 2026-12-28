using System.Collections.ObjectModel;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Stores;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>One game of the Epic account.</summary>
public sealed class EpicRow : ObservableObject
{
    private readonly Texts _texts;
    private readonly Action _changed;
    private bool _isPicked;
    private bool _isInLibrary;
    private SitePlayTimeSource? _countedFrom;

    internal EpicRow(EpicOffer offer, Texts texts, Action changed)
    {
        (AppName, Title, Minutes, _isInLibrary, _countedFrom) =
            (offer.AppName, offer.Title, offer.Minutes, offer.IsInLibrary, offer.CountedFrom);
        (_texts, _changed) = (texts, changed);
    }

    public string AppName { get; }

    public string Title { get; }

    public int Minutes { get; }

    public string Time => _texts.Duration(Minutes);

    public bool CanPick => !_isInLibrary;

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

    public string? Reason => !_isInLibrary ? null : _countedFrom switch
    {
        SitePlayTimeSource.Steam => _texts.With(TextKey.EpicInLibraryFrom, _texts[TextKey.SourceSteam]),
        SitePlayTimeSource.Epic => _texts.With(TextKey.EpicInLibraryFrom, _texts[TextKey.SourceEpic]),
        _ => _texts[TextKey.EpicInLibrary],
    };

    public bool HasReason => _isInLibrary;

    public string PickName => _texts.With(TextKey.EpicPickName, Title, Reason ?? Time);

    /// <summary>Which game of the catalogue it is, when the name is not enough.</summary>
    public DoubtViewModel? Doubt { get; private set; }

    public bool HasDoubt => Doubt is not null;

    /// <summary>What to send for it, or null when it is not wanted now.</summary>
    internal EpicPick? Pick => !IsPicked || !CanPick ? null
        : Doubt is null ? new EpicPick(AppName, Title, Minutes)
        : Doubt.Picked?.Choice is not { Kind: not ChoiceKind.Skip } choice ? null
        : new EpicPick(AppName, Title, Minutes, IsDecided: true, choice.CatalogId);

    internal void Ask(IReadOnlyList<CatalogMatch> candidates, Action changed)
    {
        var game = new LocalGame(Guid.NewGuid(), Title, GameStore.Epic, string.Empty, null, null, false, LocalGameStatus.ToConfirm)
        {
            Candidates = candidates,
        };
        Doubt = new DoubtViewModel(game, _texts, () =>
        {
            if (Doubt?.Picked?.Choice.Kind == ChoiceKind.Skip)
            {
                IsPicked = false;
            }

            changed();
        });
        RaiseAll();
    }

    internal void MarkInLibrary()
    {
        (_isInLibrary, _isPicked, Doubt) = (true, false, null);
        RaiseAll();
    }

    internal void Translate()
    {
        Doubt?.RefreshTexts();
        RaiseAll();
    }
}

/// <summary>Which games of the Epic account to bring to the library. Nothing is sent before the person says so.</summary>
public sealed class EpicGamesViewModel : ObservableObject
{
    private readonly AppSession _session;
    private readonly Texts _texts;
    private readonly Announcer _announcer;
    private readonly Action _done;
    private EpicFailure _failure;
    private ApiFailure? _addFailure;
    private bool _isPartlyAdded;
    private bool _isJoining;
    private int _nameless;
    private int _opening;
    private bool _isUpdating;

    /// <param name="back">Goes to the preferences.</param>
    /// <param name="done">All that was picked is in the library.</param>
    public EpicGamesViewModel(AppSession session, Texts texts, Announcer announcer, Action back, Action done)
    {
        (_session, _texts, _announcer, _done) = (session, texts, announcer, done);
        BackCommand = new Command(back);
        JoinCommand = new AsyncCommand(JoinAsync, () => !_isJoining && Picks().Count > 0);
        PickAllCommand = new Command(PickAll);
        RetryCommand = new AsyncCommand(OpenAsync);
        texts.PropertyChanged += (_, _) =>
        {
            foreach (var row in Rows)
            {
                row.Translate();
            }

            RaiseTotals();
        };
    }

    public ObservableCollection<EpicRow> Rows { get; } = [];

    public Command BackCommand { get; }

    public AsyncCommand JoinCommand { get; }

    public Command PickAllCommand { get; }

    public AsyncCommand RetryCommand { get; }

    public bool IsLoading { get; private set; }

    public bool HasFailed => !IsLoading && _failure != EpicFailure.None;

    public bool IsEmpty => !IsLoading && !HasFailed && !HasError && !Rows.Any(row => row.CanPick);

    public bool ShowsList => !IsLoading && !HasFailed && !IsEmpty;

    public bool ShowsHead => IsLoading || ShowsList;

    public string FailedTitle => _texts[TextKey.EpicGamesOfflineTitle];

    public string FailedBody => _texts[_failure switch
    {
        EpicFailure.SessionExpired => TextKey.EpicExpiredNever,
        EpicFailure.SessionMissing => TextKey.EpicNoSession,
        _ => TextKey.EpicGamesOfflineBody,
    }];

    public bool HasNameless => ShowsList && _nameless > 0;

    public string NamelessText => _texts.Count(_nameless, TextKey.EpicNamelessOne, TextKey.EpicNamelessMany);

    public bool ShowsPickAll => ShowsList && Rows.Count(row => row.CanPick) > 1;

    public string PickAllText => _texts[IsAllPicked ? TextKey.LoosePickNone : TextKey.LoosePickAll];

    public string Status => Picks().Count is > 0 and var picked
        ? _texts.With(picked == 1 ? TextKey.EpicPickedOne : TextKey.EpicPickedMany, picked, Rows.Count(row => row.CanPick))
        : _texts[TextKey.EpicPickSome];

    public bool HasError => _addFailure is not null;

    public string Error => !HasError ? string.Empty : _texts[_isPartlyAdded ? TextKey.EpicAddPartly : TextKey.EpicAddFailed];

    public string JoinText => HasError ? _texts[TextKey.TryAgain]
        : Picks().Count is > 0 and var picked ? _texts.Count(picked, TextKey.LooseJoinGamesOne, TextKey.LooseJoinGamesMany)
        : _texts[TextKey.LooseJoin];

    private bool IsAllPicked => Rows.Where(row => row.CanPick).All(row => row.IsPicked);

    /// <summary>Reads the list again. What was picked before is forgotten.</summary>
    public async Task OpenAsync()
    {
        var opening = ++_opening;
        Rows.Clear();
        (IsLoading, _failure, _addFailure, _nameless) = (true, EpicFailure.None, null, 0);
        RaiseTotals();
        // The list says which games the site already has.
        if (_session.Library.Library is null)
        {
            await _session.Library.RefreshAsync();
        }

        var offers = await _session.Stores.OffersAsync();
        if (opening != _opening)
        {
            return;
        }

        (IsLoading, _failure, _nameless) = (false, offers.Failure, offers.Nameless);
        foreach (var offer in offers.Games)
        {
            Rows.Add(new EpicRow(offer, _texts, RaiseTotals));
        }

        RaiseTotals();
    }

    private List<EpicPick> Picks() => [.. Rows.Select(row => row.Pick).OfType<EpicPick>()];

    private void RaiseTotals()
    {
        if (_isUpdating)
        {
            return;
        }

        RaiseAll();
        JoinCommand.Refresh();
    }

    private void PickAll()
    {
        var pick = !IsAllPicked;
        _isUpdating = true;
        foreach (var row in Rows.Where(row => row.CanPick))
        {
            row.IsPicked = pick;
        }

        _isUpdating = false;
        RaiseTotals();
    }

    private async Task JoinAsync()
    {
        var picks = Picks();
        var opening = _opening;
        (_isJoining, _addFailure) = (true, null);
        RaiseTotals();
        // The list says if a game picked in a doubt is already there.
        if (picks.Exists(pick => pick.IsDecided))
        {
            await _session.Library.RefreshAsync();
        }

        var result = await _session.Stores.BringAsync(picks);
        _isJoining = false;
        // The person ticked them, so the ones that had been removed count again.
        var same = new SameGames();
        foreach (var pick in picks.Where(pick => result.Apps.Contains(pick.AppName) || result.AlreadyThere.Contains(pick.AppName)))
        {
            same.Add(pick.Title, heroic: new HeroicGame(HeroicRunner.Legendary, pick.AppName), catalogId: pick.CatalogId);
        }

        await _session.RestoreRemovedAsync(same);
        if (opening != _opening)
        {
            return;
        }

        _isUpdating = true;
        foreach (var row in Rows.Where(row => picks.Exists(pick => pick.AppName == row.AppName)).ToList())
        {
            if (result.Apps.Contains(row.AppName))
            {
                Rows.Remove(row);
            }
            else if (result.AlreadyThere.Contains(row.AppName))
            {
                row.MarkInLibrary();
            }
            else if (result.Doubts.FirstOrDefault(doubt => doubt.AppName == row.AppName) is { } doubt)
            {
                row.Ask(doubt.Candidates, RaiseTotals);
            }
        }

        _isUpdating = false;
        // With all of them there, hours that did not go are sent by the next reading.
        var isDone = picks.TrueForAll(pick => result.Apps.Contains(pick.AppName) || result.AlreadyThere.Contains(pick.AppName));
        (_addFailure, _isPartlyAdded) = (isDone ? null : result.Failure, result.Added > 0);
        RaiseTotals();
        if (_addFailure is not null)
        {
            return;
        }

        if (Rows.FirstOrDefault(row => row.HasDoubt && result.Doubts.Any(doubt => doubt.AppName == row.AppName)) is { } asked)
        {
            _announcer.Say(_texts.With(TextKey.EpicChooseWhich, asked.Title));
        }
        else if (isDone)
        {
            _done();
            _announcer.Say(_texts.With(TextKey.EpicAdded, _texts.Games(result.Added)));
        }
    }
}
