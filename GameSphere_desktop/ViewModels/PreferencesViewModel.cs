using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Stores;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

public sealed class FolderViewModel(string path, Texts texts, Func<Task> remove)
{
    public string Path { get; } = path;

    public string RemoveName { get; } = texts.With(TextKey.RemoveFolder, path);

    public AsyncCommand RemoveCommand { get; } = new(remove);
}

/// <summary>A game that the person did not want in the library.</summary>
public sealed class SkippedViewModel(LocalGame game, Texts texts, Func<Task> askAgain)
{
    public string Title { get; } = game.Title;

    public string Path { get; } = game.Path;

    public string AskAgainText { get; } = texts[game.IsRemoved ? TextKey.JoinAgain : TextKey.AskAgain];

    public string AskAgainName { get; } = texts.With(game.IsRemoved ? TextKey.JoinAgainName : TextKey.AskAgainName, game.Title);

    /// <summary>For a folder that the person said is not a game.</summary>
    public string? Reason { get; } = game.IsRemoved ? texts[TextKey.RemovedByYou]
        : game is { Store: GameStore.Folder, IsValidated: false, IsDecided: false } ? texts[TextKey.NotAGame]
        : null;

    public bool HasReason => Reason is not null;

    public AsyncCommand AskAgainCommand { get; } = new(askAgain);
}

public sealed class PreferencesViewModel : ObservableObject
{
    private readonly AppSession _session;
    private readonly Texts _texts;
    private readonly IDesktop _desktop;
    private readonly Announcer _announcer;
    private readonly Action<DialogViewModel> _ask;
    private readonly Action _unlinked;
    private readonly Action _validate;
    private string? _unlinkError;
    private IReadOnlyList<LocalGame> _skipped = [];
    private Language? _shownIn;
    private ApiFailure? _cutFailure;

    /// <param name="ask">Shows a question over the window.</param>
    /// <param name="unlinked">The PC is no longer linked.</param>
    /// <param name="validate">Shows the folders that wait to be validated.</param>
    /// <param name="chooseEpicGames">Shows the games of the Epic account.</param>
    /// <param name="steam">Shows the Steam account.</param>
    /// <param name="pcs">Shows the PCs linked to the account.</param>
    /// <param name="updates">The version of the app.</param>
    /// <param name="startup">Opening with the system.</param>
    public PreferencesViewModel(
        AppSession session, Texts texts, IDesktop desktop, Announcer announcer, Action<DialogViewModel> ask, Action unlinked,
        Action validate, Action chooseEpicGames, Action steam, Action pcs, UpdateViewModel updates, StartupViewModel startup)
    {
        _validate = validate;
        (Updates, Startup) = (updates, startup);
        (_session, _texts, _desktop, _announcer, _ask, _unlinked) = (session, texts, desktop, announcer, ask, unlinked);
        Language = new LanguageViewModel(session, texts);
        Copies = new CopySettingsViewModel(session, texts, desktop, announcer);
        AddFolderCommand = new AsyncCommand(AddFolderAsync, () => IsIdle);
        SearchCommand = new AsyncCommand(session.SearchAsync);
        StopCommand = new Command(session.StopSearch);
        UnlinkCommand = new Command(AskToUnlink);
        LinkEpicCommand = new Command(AskToLinkEpic);
        CutEpicCommand = new Command(AskToCutEpic);
        ChooseEpicGamesCommand = new Command(chooseEpicGames);
        SteamCommand = new Command(() =>
        {
            Left = "steam";
            steam();
        });
        PcsCommand = new Command(() =>
        {
            Left = "pcs";
            pcs();
        });
        UpdateHoursCommand = new AsyncCommand(UpdateHoursAsync, () => !session.Stores.IsReading);
        session.Stores.Changed += Refresh;
        session.Changed += Refresh;
        // Only the line of what waits.
        session.Background.Changed += () => Raise(nameof(WaitingText));
        session.Library.Changed += () => Raise(nameof(WaitingText));
        texts.PropertyChanged += (_, _) => Refresh();
        Refresh();
    }

    public UpdateViewModel Updates { get; }

    public StartupViewModel Startup { get; }

    public LanguageViewModel Language { get; }

    public CopySettingsViewModel Copies { get; }

    public AsyncCommand AddFolderCommand { get; }

    public AsyncCommand SearchCommand { get; }

    public Command StopCommand { get; }

    public Command UnlinkCommand { get; }

    /// <summary>What the site does not have yet, also when it is nothing.</summary>
    public string WaitingText => WaitingLine.Of(_session, _texts) ?? _texts[TextKey.NothingWaits];

    public IReadOnlyList<FolderViewModel> Folders { get; private set; } = [];

    public IReadOnlyList<SkippedViewModel> Skipped { get; private set; } = [];

    public bool HasSkipped => Skipped.Count > 0;

    public bool IsIdle => _session.Work == SessionWork.None;

    // Hours from the stores.

    public Command LinkEpicCommand { get; }

    public Command CutEpicCommand { get; }

    public Command ChooseEpicGamesCommand { get; }

    public AsyncCommand UpdateHoursCommand { get; }

    public Command SteamCommand { get; }

    public Command PcsCommand { get; }

    /// <summary>The button that took the person away, to give it the keyboard when they come back.</summary>
    public string? Left { get; set; }

    private StoreState Stores => _session.Stores.State;

    public bool IsReadingHours => _session.Stores.IsReading;

    public string UpdateHoursText => _texts[IsReadingHours ? TextKey.UpdatingHours : TextKey.UpdateHours];

    private string SinceOffline(DateTimeOffset? read) => _session.IsWaking
        ? Since(read, TextKey.WakingStoreFrom, TextKey.WakingLong)
        : Since(read, TextKey.StoreOffline, TextKey.StoreOfflineNever);

    public string SteamStatus => IsReadingHours ? _texts[TextKey.StoreReading] : Stores.Steam switch
    {
        SteamReading.Read => _texts.With(TextKey.SteamReadAt, Moment(Stores.SteamReadAt!.Value)),
        SteamReading.NotLinked => _texts[TextKey.SteamNotLinked],
        SteamReading.Private => _texts[TextKey.SteamPrivate],
        SteamReading.Unavailable => Since(Stores.SteamReadAt, TextKey.SteamUnavailable, TextKey.SteamUnavailableNever),
        SteamReading.Offline => SinceOffline(Stores.SteamReadAt),
        _ => _texts[TextKey.StoreNotRead],
    };

    public bool IsSteamOk => !IsReadingHours && Stores is { Steam: SteamReading.Read, SteamReadAt: not null };

    public bool IsSteamWarn => !IsReadingHours && Stores.Steam is SteamReading.Private or SteamReading.Unavailable or SteamReading.Offline;

    private bool IsEpicLinked => Stores.IsEpicLinked;

    public string EpicStatus => !IsEpicLinked ? _texts[_session.Stores.HasSession ? TextKey.EpicFound : TextKey.EpicNoSession]
        : IsReadingHours ? _texts[TextKey.StoreReading]
        : Stores.EpicFailure switch
        {
            EpicFailure.SessionMissing => _texts[TextKey.EpicNoSession],
            EpicFailure.SessionExpired => Since(Stores.EpicReadAt, TextKey.EpicExpired, TextKey.EpicExpiredNever),
            EpicFailure.Unavailable => Since(Stores.EpicReadAt, TextKey.EpicUnavailable, TextKey.EpicUnavailableNever),
            EpicFailure.Offline => SinceOffline(Stores.EpicReadAt),
            _ => Since(Stores.EpicReadAt, TextKey.EpicReadAt, TextKey.StoreNotRead),
        };

    public bool IsEpicOk => IsEpicLinked && !IsReadingHours && Stores is { EpicFailure: EpicFailure.None, EpicReadAt: not null };

    public bool IsEpicWarn => IsEpicLinked && !IsReadingHours && Stores.EpicFailure != EpicFailure.None;

    public bool ShowsLinkEpic => !IsEpicLinked;

    public bool CanLinkEpic => _session.Stores.HasSession;

    public bool ShowsCutEpic => IsEpicLinked;

    public bool ShowsChooseEpic => IsEpicLinked && !IsReadingHours && Stores.EpicFailure == EpicFailure.None;

    public string? CutError => _cutFailure is { } failure
        ? _texts[failure == ApiFailure.Offline ? TextKey.EpicCutOffline : TextKey.EpicCutFailed]
        : null;

    public bool HasCutError => _cutFailure is not null;

    public bool IsSearching => _session.Work == SessionWork.Searching;

    public string SearchingText => _session.Work switch
    {
        SessionWork.Searching => _texts.With(TextKey.SearchingBody, _texts.Games(_session.Found.Count)),
        SessionWork.Sending => _texts[TextKey.SendingTitle],
        _ => _texts[TextKey.SearchHint],
    };

    public bool NoticesOn
    {
        get => !_session.Settings.NoticesOff;
        set => SetNotices(value, isOn: true);
    }

    public bool NoticesOff
    {
        get => _session.Settings.NoticesOff;
        set => SetNotices(value, isOn: false);
    }

    public bool HasLeftOut => _session.LeftOut.Count > 0;

    public string LeftOutNames => string.Join(", ", _session.LeftOut) + ".";

    public string Address => _session.Settings.Address.ToString();

    public string? UnlinkError
    {
        get => _unlinkError;
        private set => Set(ref _unlinkError, value);
    }

    private async Task AddFolderAsync()
    {
        if (await _desktop.PickFolderAsync(_texts[TextKey.ChooseFolder]) is { } folder)
        {
            await _session.AddFolderAsync(folder);
        }
    }

    private string Moment(DateTimeOffset time) => _texts.MomentInline(
        TimeZoneInfo.ConvertTime(time, _session.Clock.LocalTimeZone), _session.Clock.GetLocalNow());

    private string Since(DateTimeOffset? read, TextKey since, TextKey never) =>
        read is { } time ? _texts.With(since, Moment(time)) : _texts[never];

    // Confirming is what lets the app read the session.
    private void AskToLinkEpic()
    {
        _cutFailure = null;
        _ask(new DialogViewModel(
            () => _texts[TextKey.EpicAskTitle], () => _texts[TextKey.EpicAskBody], () => _texts[TextKey.LinkEpic],
            () => _texts[TextKey.Cancel], () => Task.CompletedTask)
        {
            FactTexts =
            [
                () => _texts[TextKey.EpicFactSession], () => _texts[TextKey.EpicFactHours], () => _texts[TextKey.EpicFactUnofficial],
            ],
            Attempt = LinkEpicAsync,
            BusyText = () => _texts[TextKey.EpicLinking],
            RetryText = () => _texts[TextKey.TryAgain],
        });
    }

    private async Task<Func<string>?> LinkEpicAsync()
    {
        switch (await _session.Stores.LinkEpicAsync())
        {
            case EpicLinkResult.SessionMissing:
                return () => _texts[TextKey.EpicNoSession];
            case EpicLinkResult.SessionExpired:
                return () => _texts[TextKey.EpicAskExpired];
            case EpicLinkResult.Unavailable:
                return () => _texts[TextKey.EpicNoAnswer];
            case EpicLinkResult.Linked:
                _announcer.Say(_texts[Stores.EpicFailure == EpicFailure.None ? TextKey.EpicLinkedUpdated : TextKey.EpicLinkedSaid]);
                return null;
            default:
                return null;
        }
    }

    private void AskToCutEpic()
    {
        _cutFailure = null;
        Refresh();
        _ask(new DialogViewModel(
            () => _texts[TextKey.EpicCutTitle], () => _texts[TextKey.EpicCutBody], () => _texts[TextKey.Disconnect],
            () => _texts[TextKey.Cancel], CutEpicAsync)
        {
            IsDangerous = true,
        });
    }

    private async Task CutEpicAsync()
    {
        _cutFailure = await _session.Stores.UnlinkEpicAsync();
        Refresh();
        if (_cutFailure is null)
        {
            _announcer.Say(_texts[TextKey.EpicCut]);
        }
    }

    private async Task UpdateHoursAsync()
    {
        if (!await _session.Stores.UpdateAsync())
        {
            var said = _session.Stores.HasFailed ? TextKey.HoursTriedRecently : TextKey.HoursReadRecently;
            _announcer.Say(_texts.With(said, Moment(Stores.AskedAt!.Value)));
        }
        else if (!_session.Stores.IsReading && !IsSteamWarn && !IsEpicWarn)
        {
            _announcer.Say(_texts[TextKey.HoursUpdated]);
        }
    }

    // A radio button also says when it is no longer the chosen one.
    private void SetNotices(bool isChosen, bool isOn)
    {
        if (isChosen && NoticesOn != isOn)
        {
            _session.SetNotices(isOn);
        }
    }

    private void AskToUnlink()
    {
        UnlinkError = null;
        var pending = _session.Background.Pending;
        var (minutes, saves) = (pending.Sum(item => item.Minutes), pending.Sum(item => item.Saves));
        var matches = pending.Sum(item => item.Matches);
        var changes = pending.Sum(item => item.Changes);
        var loses = minutes > 0 || saves > 0 || matches > 0 || changes > 0;
        _ask(new DialogViewModel(
            () => _texts[TextKey.UnlinkTitle], () => _texts[loses ? TextKey.UnlinkPendingBody : TextKey.UnlinkBody],
            () => _texts[loses ? TextKey.UnlinkAndDelete : TextKey.Disconnect], () => _texts[TextKey.Cancel], UnlinkAsync)
        {
            IsDangerous = true,
            LeadText = loses ? () => Lost(minutes, saves, matches, changes) : null,
        });
    }

    private string Lost(int minutes, int saves, int matches, int changes)
    {
        var copies = _texts.Count(saves, TextKey.SavesOne, TextKey.SavesMany);
        if (matches > 0)
        {
            var played = _texts.Count(matches, TextKey.MatchesOne, TextKey.MatchesMany);
            copies = saves == 0 ? played : _texts.With(TextKey.TimeAndSaves, copies, played);
        }

        if (changes > 0)
        {
            var made = _texts.Count(changes, TextKey.ChangesOne, TextKey.ChangesMany);
            copies = saves == 0 && matches == 0 ? made : _texts.With(TextKey.TimeAndSaves, copies, made);
        }

        return minutes == 0 ? _texts.With(TextKey.PendingSavesOnly, copies)
            : saves == 0 && matches == 0 && changes == 0 ? _texts.With(TextKey.PendingPlay, _texts.Duration(minutes))
            : _texts.With(TextKey.PendingBoth, _texts.Duration(minutes), copies);
    }

    private async Task UnlinkAsync()
    {
        if (await _session.UnlinkAsync() is { } failure)
        {
            UnlinkError = _texts[failure == ApiFailure.Offline ? TextKey.UnlinkOffline : TextKey.UnlinkFailed];
            return;
        }

        _unlinked();
        _announcer.Say(_texts[TextKey.Unlinked]);
    }

    private void Refresh()
    {
        var folders = _session.Settings.Folders;
        if (!folders.SequenceEqual(Folders.Select(folder => folder.Path)) || _shownIn != _texts.Language)
        {
            Folders = [.. folders.Select(folder => new FolderViewModel(folder, _texts, () => _session.RemoveFolderAsync(folder)))];
        }

        var skipped = _session.Games.Where(game => game.Status == LocalGameStatus.Skipped).ToList();
        if (!skipped.SequenceEqual(_skipped) || _shownIn != _texts.Language)
        {
            _skipped = skipped;
            Skipped = [.. skipped.Select(game => new SkippedViewModel(game, _texts, () => AskAgainAsync(game.Id)))];
        }

        _shownIn = _texts.Language;
        AddFolderCommand.Refresh();
        UpdateHoursCommand.Refresh();
        RaiseAll();
    }

    private async Task AskAgainAsync(Guid game)
    {
        var isRemoved = _session.Games.Any(found => found.Id == game && found.IsRemoved);
        await _session.AskAgainAsync(game);
        // A folder that was never validated is not added yet, also when it had been removed.
        if (isRemoved && !_session.ToValidate.Any(found => found.Id == game))
        {
            _announcer.Say(_texts[TextKey.JoinAgainDone]);
            return;
        }

        if (_session.ToValidate.Any(found => found.Id == game))
        {
            _validate();
            _announcer.Say(_texts[TextKey.AskAgainValidate]);
            return;
        }

        _announcer.Say(_texts[TextKey.AskAgainDone]);
    }
}
