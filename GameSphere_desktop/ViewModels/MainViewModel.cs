using System.ComponentModel;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>Decides which screen is in the window.</summary>
public sealed class MainViewModel : ObservableObject
{
    private readonly AppSession _session;
    private readonly Texts _texts;
    private readonly IDesktop _desktop;
    private object? _screen;
    private DialogViewModel? _dialog;
    private DialogViewModel? _trayNotice;

    /// <param name="pcName">The first suggestion for the name of this PC.</param>
    public MainViewModel(AppSession session, Texts texts, IDesktop desktop, TimeProvider clock, IErrorLog log, Action<Action> onUi, string pcName)
    {
        (_session, _texts, _desktop) = (session, texts, desktop);
        Announcer = new Announcer(clock, onUi);
        var doubts = new DoubtsViewModel(session, texts, Announcer);
        Link = new LinkViewModel(session, texts, desktop, Announcer, log, pcName, StartFirstImport, OpenWithoutSearching);
        FirstImport = new FirstImportViewModel(session, texts, desktop, doubts, AfterStop, OpenLibrary);
        Library = new LibraryViewModel(session, texts, desktop, Announcer, doubts);
        Preferences = new PreferencesViewModel(session, texts, desktop, Announcer, dialog => Dialog = dialog, () => ShowLink(wasLost: false));
        ConfirmDialogCommand = new AsyncCommand(ConfirmDialogAsync);
        CancelDialogCommand = new Command(() => Dialog = null);
        DismissProblemCommand = new Command(session.DismissProblem);
        SearchCommand = new AsyncCommand(SearchFromTrayAsync, () => session.IsLinked && session.Work == SessionWork.None);
        OpenSiteCommand = new AsyncCommand(OpenSiteAsync);
        session.Changed += () =>
        {
            SearchCommand.Refresh();
            Raise(nameof(Problem));
        };
        session.LinkLost += () => ShowLink(wasLost: true);
        texts.PropertyChanged += OnTextsChanged;
    }

    public Announcer Announcer { get; }

    public LinkViewModel Link { get; }

    public FirstImportViewModel FirstImport { get; }

    public LibraryViewModel Library { get; }

    public PreferencesViewModel Preferences { get; }

    public AsyncCommand ConfirmDialogCommand { get; }

    public Command CancelDialogCommand { get; }

    public Command DismissProblemCommand { get; }

    /// <summary>Searches everything again, from the tray.</summary>
    public AsyncCommand SearchCommand { get; }

    public AsyncCommand OpenSiteCommand { get; }

    /// <summary>One of the view models above. Null while the key is being read.</summary>
    public object? Screen
    {
        get => _screen;
        private set
        {
            if (Set(ref _screen, value))
            {
                Raise(nameof(ShowsTabs));
                Raise(nameof(IsLibrary));
                Raise(nameof(IsPreferences));
            }
        }
    }

    public bool ShowsTabs => Screen == Library || Screen == Preferences;

    public bool IsLibrary
    {
        get => Screen == Library;
        set
        {
            if (value)
            {
                Screen = Library;
            }
        }
    }

    public bool IsPreferences
    {
        get => Screen == Preferences;
        set
        {
            if (value)
            {
                Screen = Preferences;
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
            }
        }
    }

    public bool HasDialog => Dialog is not null;

    public string? Problem => _session.Problem switch
    {
        SessionProblem.Storage => _texts[TextKey.ProblemStorage],
        SessionProblem.Key => _texts[TextKey.ProblemKey],
        SessionProblem.Unexpected => _texts[TextKey.ProblemUnexpected],
        _ => null,
    };

    /// <summary>Reads the key and shows the first screen.</summary>
    public async Task StartAsync()
    {
        switch (await _session.StartAsync())
        {
            case LinkState.Linked:
                Screen = Library;
                break;
            case LinkState.KeyUnreadable:
                Link.Restart(LinkStep.KeyUnreadable, wasLost: false);
                Screen = Link;
                break;
            default:
                ShowLink(wasLost: false);
                break;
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

    private void ShowLink(bool wasLost)
    {
        Dialog = null;
        Library.IsConfirming = false;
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
        if (Dialog is { } dialog)
        {
            Dialog = null;
            await dialog.RunAsync();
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
    }
}
