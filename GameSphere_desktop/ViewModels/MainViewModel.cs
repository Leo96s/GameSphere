using System.ComponentModel;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Notices;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

public enum TrayAction
{
    /// <summary>A line that cannot be chosen: what is being followed.</summary>
    Status,
    Separator,
    ChooseSaves,
    Open,
    Search,
    Site,
    Pause,
    /// <summary>Installs the new version.</summary>
    Update,
    /// <summary>Shows the update that is going on.</summary>
    SeeUpdate,
    Quit,
}

/// <param name="Text">Empty for a separator.</param>
public sealed record TrayEntry(TrayAction Action, string Text);

/// <summary>Decides which screen is in the window.</summary>
public sealed class MainViewModel : ObservableObject
{
    private readonly AppSession _session;
    private readonly Texts _texts;
    private static readonly TimeSpan Opening = TimeSpan.FromMinutes(1);
    private readonly IDesktop _desktop;
    private readonly TimeProvider _clock;
    private DateTimeOffset? _openedHiddenAt;
    private object? _screen;
    private DialogViewModel? _dialog;
    private DialogViewModel? _trayNotice;

    /// <param name="pcName">The first suggestion for the name of this PC.</param>
    public MainViewModel(AppSession session, Texts texts, IDesktop desktop, TimeProvider clock, IErrorLog log, Action<Action> onUi, string pcName)
    {
        (_session, _texts, _clock) = (session, texts, clock);
        // Every view asks through this one, so that an open choice of a file counts.
        _desktop = desktop = session.Busy.Watch(desktop);
        Announcer = new Announcer(clock, onUi);
        var doubts = new DoubtsViewModel(session, texts, Announcer);
        Updates = new UpdateViewModel(session, texts, desktop, Announcer, onUi, Unsaved, HasUnsavedText, ShowVersion);
        Startup = new StartupViewModel(session, texts, Announcer);
        Link = new LinkViewModel(session, texts, desktop, Announcer, log, pcName, StartFirstImport, OpenWithoutSearching);
        Link.Updates = Updates;
        FirstImport = new FirstImportViewModel(session, texts, desktop, doubts, AfterStop, OpenLibrary, ShowValidate);
        Library = new LibraryViewModel(session, texts, desktop, Announcer, doubts, dialog => Dialog = dialog, ShowValidate, ShowAddGame, ShowSteamGameFor,
            ShowPreferences, Updates);
        Preferences = new PreferencesViewModel(
            session, texts, desktop, Announcer, dialog => Dialog = dialog, () => ShowLink(wasLost: false), ShowValidate, ShowEpicGames, ShowSteam, ShowPcs,
            Updates, Startup);
        Preferences.PropertyChanged += ShowUnlinkError;
        Account = new AccountViewModel(session, texts, Announcer, AskToUnlink, ShowContact);
        AddGame = new AddGameViewModel(session, texts, Announcer, ReturnToLibrary, ShowAddedGame);
        Steam = new SteamViewModel(session, texts, Announcer, ShowPreferences, () => ShowSteamGames());
        SteamGames = new SteamGamesViewModel(
            session, texts, Announcer, dialog => Dialog = dialog, LeaveSteamGames, ReturnToLibrary);
        Contact = new ContactViewModel(session, texts, ReturnToLibrary);
        Pcs = new PcsViewModel(session, texts, Announcer, ShowPreferences, AskToUnlink);
        Achievements = new AchievementsViewModel(session, texts, OpenLibrary);
        EpicGames = new EpicGamesViewModel(session, texts, Announcer, ShowPreferences, OpenLibrary);
        Validate = new ValidateViewModel(session, texts, desktop, Announcer, doubts, OpenLibrary);
        TogglePauseCommand = new Command(TogglePause);
        ChooseSavesCommand = new Command(ChooseSaves);
        ConfirmDialogCommand = new AsyncCommand(ConfirmDialogAsync);
        CancelDialogCommand = new Command(() =>
        {
            // Not while it is being done: it would still happen.
            var dialog = Dialog;
            if (dialog is not { IsBusy: true })
            {
                dialog?.Cancelled?.Invoke();
                Dialog = null;
            }
        });
        // Choosing the section that is already marked changes nothing by itself.
        ShowLibraryCommand = new Command(() =>
        {
            Library.Close();
            OpenLibrary();
        });
        DismissProblemCommand = new Command(session.DismissProblem);
        SearchCommand = new AsyncCommand(SearchFromTrayAsync, () => session.IsLinked && session.Work == SessionWork.None);
        OpenSiteCommand = new AsyncCommand(OpenSiteAsync);
        UpdateFromTrayCommand = new Command(() =>
        {
            ShowVersion();
            Updates.UpdateCommand.Execute(null);
        });
        ShowVersionCommand = new Command(ShowVersion);
        Updates.Changed += () => Raise(nameof(TrayEntries));
        // The question of the start waits for those of the library.
        Library.PropertyChanged += (_, _) => OfferStartup();
        session.Changed += () =>
        {
            SearchCommand.Refresh();
            Raise(nameof(Problem));
            Raise(nameof(TrayEntries));
            OfferStartup();
        };
        session.Background.Changed += () =>
        {
            Raise(nameof(IsPaused));
            Raise(nameof(PauseText));
            Raise(nameof(TrayEntries));
        };
        session.LinkLost += () =>
        {
            ShowLink(wasLost: true);
            ShowIfHidden(_openedHiddenAt is { } opened && clock.GetUtcNow() - opened < Opening);
        };
        texts.PropertyChanged += OnTextsChanged;
    }

    public Announcer Announcer { get; }

    public LinkViewModel Link { get; }

    public FirstImportViewModel FirstImport { get; }

    public LibraryViewModel Library { get; }

    public PreferencesViewModel Preferences { get; }

    public AccountViewModel Account { get; }

    public AchievementsViewModel Achievements { get; }

    public ValidateViewModel Validate { get; }

    public EpicGamesViewModel EpicGames { get; }

    public AddGameViewModel AddGame { get; }

    public SteamViewModel Steam { get; }

    public SteamGamesViewModel SteamGames { get; }

    public ContactViewModel Contact { get; }

    public PcsViewModel Pcs { get; }

    public UpdateViewModel Updates { get; }

    public StartupViewModel Startup { get; }

    public Command UpdateFromTrayCommand { get; }

    public Command ShowVersionCommand { get; }

    /// <summary>What the question tried did not work, and it is still there.</summary>
    public event Action? DialogFailed;

    public AsyncCommand ConfirmDialogCommand { get; }

    public Command CancelDialogCommand { get; }

    /// <summary>The section of the library at the top: always back to the cards.</summary>
    public Command ShowLibraryCommand { get; }

    public Command DismissProblemCommand { get; }

    /// <summary>Searches everything again, from the tray.</summary>
    public AsyncCommand SearchCommand { get; }

    public AsyncCommand OpenSiteCommand { get; }

    public Command TogglePauseCommand { get; }

    /// <summary>Shows the questions about saves, one after the other.</summary>
    public Command ChooseSavesCommand { get; }

    public bool IsPaused => _session.Background.IsPaused;

    public string PauseText => _texts[IsPaused ? TextKey.Resume : TextKey.Pause];

    /// <summary>The menu of the tray, in order.</summary>
    public IReadOnlyList<TrayEntry> TrayEntries
    {
        get
        {
            var separator = new TrayEntry(TrayAction.Separator, string.Empty);
            var entries = new List<TrayEntry>();
            if (_session.IsLinked)
            {
                entries.Add(new(TrayAction.Status, Followed()));
                if (Library.AskCount > 0)
                {
                    entries.Add(new(TrayAction.ChooseSaves, Library.TrayAsk));
                }

                entries.Add(separator);
            }

            entries.Add(new(TrayAction.Open, _texts[TextKey.TrayOpen]));
            entries.Add(new(TrayAction.Search, _texts[TextKey.FindGames]));
            entries.Add(new(TrayAction.Site, _texts[TextKey.OpenSite]));
            if (_session.IsLinked)
            {
                entries.Add(new(TrayAction.Pause, PauseText));
            }

            // Also after it failed, to try again.
            if (Updates.Step == UpdateStep.Available || (Updates.Step == UpdateStep.Failed && Updates.NewVersionNumber is not null))
            {
                entries.Add(new(TrayAction.Update, _texts.With(TextKey.TrayUpdate, Updates.NewVersionNumber!)));
            }
            else if (Updates.Step is UpdateStep.Downloading or UpdateStep.Waiting or UpdateStep.Restarting)
            {
                entries.Add(new(TrayAction.SeeUpdate, _texts[TextKey.TraySeeUpdate]));
            }

            entries.Add(separator);
            entries.Add(new(TrayAction.Quit, _texts[TextKey.Quit]));
            return entries;
        }
    }

    /// <summary>One of the view models above. Null while the key is being read.</summary>
    public object? Screen
    {
        get => _screen;
        private set
        {
            var left = _screen;
            if (Set(ref _screen, value))
            {
                // What these pages still wait for must not move the person.
                if (left == AddGame)
                {
                    AddGame.Leave();
                }
                else if (left == SteamGames)
                {
                    SteamGames.Leave();
                }

                Raise(nameof(ShowsTabs));
                Raise(nameof(IsLibrary));
                Raise(nameof(IsAchievements));
                Raise(nameof(IsPreferences));
                OfferStartup();
            }
        }
    }

    public bool ShowsTabs => IsLibrary || IsAchievements || IsPreferences;

    public bool IsLibrary
    {
        // Validating, adding a game, the contact and choosing the Steam game of one are part of the library.
        get => Screen == Library || Screen == Validate || Screen == AddGame || Screen == Contact
            || (Screen == SteamGames && SteamGames.IsPicking);
        set
        {
            if (value && !IsLibrary)
            {
                Screen = Library;
            }
        }
    }

    public bool IsAchievements
    {
        get => Screen == Achievements;
        set
        {
            if (value)
            {
                ShowAchievements();
            }
        }
    }

    public bool IsPreferences
    {
        // Choosing games of the stores and the list of PCs are part of the preferences.
        get => Screen == Preferences || Screen == EpicGames || Screen == Steam || Screen == Pcs
            || (Screen == SteamGames && !SteamGames.IsPicking);
        set
        {
            if (value && !IsPreferences)
            {
                ShowPreferences();
            }
        }
    }

    public DialogViewModel? Dialog
    {
        get => _dialog;
        private set
        {
            if (Set(ref _dialog, value))
            {
                Raise(nameof(HasDialog));
                // The question that waited for another one to close.
                OfferStartup();
            }
        }
    }

    public bool HasDialog => Dialog is not null;

    public string? Problem => _session.Problem switch
    {
        SessionProblem.Storage => _texts[TextKey.ProblemStorage],
        SessionProblem.Key => _texts[TextKey.ProblemKey],
        SessionProblem.Unexpected => _texts[TextKey.ProblemUnexpected],
        SessionProblem.GameFile => _texts[TextKey.RlOffFailed],
        _ => null,
    };

    /// <summary>Reads the key and shows the first screen.</summary>
    public async Task StartAsync(bool inBackground = false)
    {
        // Opened with the system it stays hidden, unless something of the opening needs the person.
        _openedHiddenAt = inBackground ? _clock.GetUtcNow() : null;
        Startup.Repair();
        // Not awaited: the window never waits for the network.
        _ = Updates.OpenAsync();
        switch (await _session.StartAsync())
        {
            case LinkState.Linked:
                // The site can have refused this PC meanwhile, and that screen stays.
                if (_session.IsLinked)
                {
                    Screen = Library;
                }

                break;
            case LinkState.KeyUnreadable:
                Link.Restart(LinkStep.KeyUnreadable, wasLost: false);
                Screen = Link;
                ShowIfHidden(inBackground);
                break;
            default:
                ShowLink(wasLost: false);
                ShowIfHidden(inBackground);
                break;
        }
    }

    public void ShowAchievements() => Screen = Achievements;

    /// <summary>The window is in front again. The person may have changed something on the site.</summary>
    public void ComeBack()
    {
        _session.Library.RefreshIfOld();
        // It may have been changed in the system meanwhile.
        Startup.Refresh();
        OfferStartup();
        if (Screen == Steam)
        {
            _ = Steam.ReadQuietlyAsync();
        }
    }

    public void ShowValidate() => Screen = Validate;

    public void ShowEpicGames()
    {
        Screen = EpicGames;
        _ = EpicGames.OpenAsync();
    }

    public void ShowAddGame()
    {
        AddGame.Open();
        Screen = AddGame;
    }

    public void ShowContact()
    {
        Contact.Open();
        Screen = Contact;
    }

    public void ShowSteam()
    {
        _ = Steam.OpenAsync();
        Screen = Steam;
    }

    /// <param name="gameId">The game of the library that one is being chosen for, or null to import.</param>
    public void ShowSteamGames(int? gameId = null)
    {
        _ = SteamGames.OpenAsync(gameId);
        Screen = SteamGames;
    }

    public void ShowPcs()
    {
        _ = Pcs.OpenAsync();
        Screen = Pcs;
    }

    private void ShowIfHidden(bool isWanted)
    {
        if (isWanted && _desktop.IsWindowHidden)
        {
            _desktop.ShowWindow();
        }
    }

    // The version is in the preferences; a PC that is not linked has its note on the screen that links it.
    private void ShowVersion()
    {
        if (_session.IsLinked)
        {
            ShowPreferences();
        }
        else
        {
            Screen = Link;
        }
    }

    // Once, after linking and after the first search, and never over another question.
    private void OfferStartup()
    {
        if (Startup is null || Library is null || Screen != Library || Dialog is not null
            || Library.IsAsking || Library.IsAskingPlayer || Library.ShowsHeld || Library.ShowsRocketQuestion || !_session.IsLinked
            || !_session.Settings.HasSearched || _session.Work != SessionWork.None || _desktop.IsWindowHidden || !Startup.ShouldAsk)
        {
            return;
        }

        Dialog = Startup.Question();
    }

    // What is being done in the window, which closing the app would cut.
    private UpdateWait? Unsaved() => _session.IsPairing ? UpdateWait.Link
        : Library.CopiesPage.IsSaving ? UpdateWait.Copy
        : _session.Busy.IsInWindow || Dialog is { IsBusy: true } || _session.Changes.IsAnyBusy
            || Library.Question is { IsBusy: true } || Library.PlayerAsked is { IsBusy: true } || Library.Held is { IsSending: true }
            ? UpdateWait.Box
        : null;

    // What the person wrote and is still there to be lost. A page that empties when opened again only counts while open.
    private bool HasUnsavedText() => (Screen == Contact && Contact.HasUnsavedText) || (Screen == AddGame && AddGame.HasUnsavedText)
        || Validate.Rows.Any(row => row.IsRenamed) || Library.Sheet.Edit.HasUnsavedText;

    private void ShowSteamGameFor(int gameId) => ShowSteamGames(gameId);

    // The page that asked for them: the one of the game, which is still open, or the one of Steam.
    private void LeaveSteamGames(int? gameId)
    {
        if (gameId is null)
        {
            ShowSteam();
        }
        else
        {
            ReturnToLibrary();
        }
    }

    private void ReturnToLibrary()
    {
        OpenLibrary();
        Library.TakeFocusBack();
    }

    private void ShowAddedGame(int gameId)
    {
        OpenLibrary();
        Library.ShowAdded(gameId);
    }

    private void ShowPreferences()
    {
        Screen = Preferences;
        Startup.Refresh();
        Preferences.Copies.Refresh();
        _ = _session.Stores.LookForSessionAsync();
    }

    // From any screen. When it cannot be done, the reason shows in the preferences.
    private void AskToUnlink() => Preferences.UnlinkCommand.Execute(null);

    private void ShowUnlinkError(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName == nameof(PreferencesViewModel.UnlinkError) && Preferences.UnlinkError is not null)
        {
            Screen = Preferences;
        }
    }

    /// <summary>The person closed the window. The app goes on, in the tray when there is one.</summary>
    public void CloseWindow(bool hasTray)
    {
        if (!hasTray)
        {
            _desktop.MinimiseWindow();
        }
        else if (_session.Settings.TrayNoticeShown)
        {
            if (Dialog == _trayNotice)
            {
                Dialog = null;
            }

            _desktop.HideWindow();
        }
        else
        {
            // It was seen, whatever way it is closed.
            var saving = _session.SetTrayNoticeShownAsync();
            _trayNotice = new DialogViewModel(
                () => _texts[TextKey.TrayTitle], () => _texts[TextKey.TrayBody], () => _texts[TextKey.GotIt], null, () =>
                {
                    _desktop.HideWindow();
                    return saving;
                });
            Dialog = _trayNotice;
        }
    }

    /// <summary>The person chose a notice: the game, or its question.</summary>
    public void OpenNotice(Notice notice)
    {
        if (!_session.IsLinked)
        {
            return;
        }

        OpenLibrary();
        Library.Open(notice.Game, asks: notice.Kind == NoticeKind.Question);
    }

    private void ChooseSaves()
    {
        if (_session.IsLinked)
        {
            OpenLibrary();
            Library.AskAll();
        }
    }

    private void TogglePause()
    {
        var background = _session.Background;
        if (background.IsPaused)
        {
            background.Resume();
        }
        else
        {
            background.Pause();
        }

        Announcer.Say(_texts[background.IsPaused ? TextKey.PausedSaid : TextKey.ResumedSaid]);
    }

    private string Followed()
    {
        var playing = _session.Background.Playing;
        return IsPaused ? _texts[TextKey.TrayPaused]
            : playing.Count == 0 ? _texts[TextKey.TrayNoGame]
            : playing.Count > 1 ? _texts.With(TextKey.TrayFollowingMany, playing.Count)
            : _texts.With(TextKey.TrayFollowingOne, _session.Games.FirstOrDefault(game => game.Id == playing[0].Game)?.Title ?? string.Empty);
    }

    private void ShowLink(bool wasLost)
    {
        Dialog = null;
        Library.Close();
        Link.Restart(LinkStep.Start, wasLost);
        Screen = Link;
    }

    private void StartFirstImport()
    {
        Screen = FirstImport;
        FirstImport.Start();
    }

    private void OpenLibrary()
    {
        Library.Doubts.ForgetAnswered();
        Screen = Library;
    }

    private void OpenWithoutSearching()
    {
        OpenLibrary();
        // Games of before may still have to be sent.
        Library.RetryCommand.Execute(null);
    }

    private void AfterStop()
    {
        OpenLibrary();
        Announcer.Say(_texts[TextKey.SearchStopped]);
    }

    private async Task ConfirmDialogAsync()
    {
        if (Dialog is not { IsBusy: false } dialog)
        {
            return;
        }

        // Until it ends, also what is done after the box is gone.
        using var working = _session.Busy.InWindow();

        if (dialog.Attempt is null)
        {
            Dialog = null;
            await dialog.RunAsync();
        }
        else if (await dialog.TryAsync())
        {
            if (Dialog == dialog)
            {
                Dialog = null;
            }

            if (dialog.Then is { } then)
            {
                await then();
            }
        }
        else if (Dialog == dialog)
        {
            DialogFailed?.Invoke();
        }
    }

    private async Task SearchFromTrayAsync()
    {
        if (Screen != FirstImport)
        {
            OpenLibrary();
        }

        await _session.SearchAsync();
    }

    private async Task OpenSiteAsync()
    {
        if (!await _session.OpenSiteAsync())
        {
            Announcer.Say(_texts.With(TextKey.BrowserFailed, _session.Settings.Address));
        }
    }

    private void OnTextsChanged(object? sender, PropertyChangedEventArgs change)
    {
        Dialog?.RefreshTexts();
        Raise(nameof(Problem));
        Raise(nameof(PauseText));
        Raise(nameof(TrayEntries));
    }
}
