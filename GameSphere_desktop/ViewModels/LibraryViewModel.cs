using System.Collections.ObjectModel;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>The games of this PC, and what the app knows of each one.</summary>
public sealed class LibraryViewModel : ObservableObject
{
    private readonly AppSession _session;
    private readonly Texts _texts;
    private readonly IDesktop _desktop;
    private readonly Announcer _announcer;
    private readonly GameCards _cards;
    private GameViewModel? _selected;
    private bool _isConfirming;
    private bool _isRefreshing;

    public LibraryViewModel(AppSession session, Texts texts, IDesktop desktop, Announcer announcer, DoubtsViewModel doubts)
    {
        (_session, _texts, _desktop, _announcer, Doubts) = (session, texts, desktop, announcer, doubts);
        _cards = new GameCards(session, texts);
        SearchCommand = new AsyncCommand(session.SearchAsync);
        StopCommand = new Command(session.StopSearch);
        RetryCommand = new AsyncCommand(session.SendAsync);
        ChooseFolderCommand = new AsyncCommand(ChooseFolderAsync);
        SeeOnSiteCommand = new AsyncCommand(SeeOnSiteAsync);
        ConfirmCommand = new Command(() => IsConfirming = true);
        BackCommand = new Command(() => IsConfirming = false);
        session.Changed += Refresh;
        texts.PropertyChanged += (_, _) => RaiseAll();
        doubts.PropertyChanged += (_, _) => RaiseAll();
        Refresh();
    }

    public DoubtsViewModel Doubts { get; }

    public AsyncCommand SearchCommand { get; }

    public Command StopCommand { get; }

    public AsyncCommand RetryCommand { get; }

    public AsyncCommand ChooseFolderCommand { get; }

    public AsyncCommand SeeOnSiteCommand { get; }

    /// <summary>Shows all the games to confirm.</summary>
    public Command ConfirmCommand { get; }

    public Command BackCommand { get; }

    public ObservableCollection<GameViewModel> Games { get; } = [];

    public GameViewModel? Selected
    {
        get => _selected;
        set
        {
            // The list forgets the selection while its games change.
            if (!_isRefreshing && value is not null)
            {
                Set(ref _selected, value);
            }
        }
    }

    public bool IsConfirming
    {
        get => _isConfirming;
        set
        {
            if (_isConfirming != value)
            {
                _isConfirming = value;
                if (!value)
                {
                    Doubts.ForgetAnswered();
                }

                RaiseAll();
            }
        }
    }

    public bool ShowsGames => !IsConfirming && Games.Count > 0;

    public bool IsEmpty => !IsConfirming && Games.Count == 0;

    /// <summary>A search already ran and found nothing.</summary>
    public string EmptyTitle => _texts[_session.Places.Count > 0 ? TextKey.EmptyTitle : TextKey.LibraryEmptyTitle];

    public string EmptyBody => _session.Places.Count > 0
        ? _texts.Count(_session.Places.Count, TextKey.EmptyBodyOne, TextKey.EmptyBodyMany)
        : _texts[TextKey.LibraryEmptyBody];

    public bool IsSearching => _session.Work == SessionWork.Searching;

    public bool IsIdle => _session.Work == SessionWork.None;

    public string SearchingText => _texts.With(TextKey.SearchingBody, _texts.Games(_session.Found.Count));

    public bool HasFailure => !_session.IsSending && _session.Failure is not null && WaitingCount > 0;

    public string FailureText => HasFailure
        ? $"{_texts.Count(WaitingCount, TextKey.NotSentOne, TextKey.NotSentMany)}. {_texts.Failure(_session.Failure!.Value)}"
        : string.Empty;

    public bool HasToConfirm => !IsConfirming && Doubts.HasOpen;

    public bool HasNotices => HasToConfirm || HasFailure || IsSearching;

    private int WaitingCount => _session.Games.Count(game => game.Status == LocalGameStatus.Waiting);

    private async Task ChooseFolderAsync()
    {
        if (await _desktop.PickFolderAsync(_texts[TextKey.ChooseFolder]) is { } folder)
        {
            await _session.AddFolderAsync(folder);
        }
    }

    private async Task SeeOnSiteAsync()
    {
        if (Selected?.Game?.GameId is { } id && !await _session.OpenSiteAsync(id))
        {
            _announcer.Say(_texts.With(TextKey.BrowserFailed, $"{_session.Settings.Address}/library/{id}"));
        }
    }

    private void Refresh()
    {
        var games = _cards.Of(_session.Games
            .Where(game => game.Status != LocalGameStatus.Skipped)
            .OrderBy(game => game.Title, StringComparer.Create(_texts.Culture, ignoreCase: true)));
        var selected = _selected?.Game?.Id;
        _isRefreshing = true;
        Games.SyncTo(games);
        _isRefreshing = false;
        _selected = Games.FirstOrDefault(game => game.Game!.Id == selected) ?? Games.FirstOrDefault();
        RaiseAll();
    }
}
