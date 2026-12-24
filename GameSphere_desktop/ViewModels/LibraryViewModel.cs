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
    private readonly Action<DialogViewModel> _ask;
    private GameViewModel? _selected;
    private bool _isConfirming;
    private bool _isRefreshing;

    /// <param name="ask">Shows a question over the window.</param>
    public LibraryViewModel(
        AppSession session, Texts texts, IDesktop desktop, Announcer announcer, DoubtsViewModel doubts, Action<DialogViewModel> ask)
    {
        (_session, _texts, _desktop, _announcer, Doubts, _ask) = (session, texts, desktop, announcer, doubts, ask);
        Detail = new GameDetailViewModel(session, texts, ChangeSave, OpenSiteAsync);
        _cards = new GameCards(session, texts);
        SearchCommand = new AsyncCommand(session.SearchAsync);
        StopCommand = new Command(session.StopSearch);
        RetryCommand = new AsyncCommand(RetryAsync);
        ChooseFolderCommand = new AsyncCommand(ChooseFolderAsync);
        SeeOnSiteCommand = new AsyncCommand(SeeOnSiteAsync);
        ConfirmCommand = new Command(() => IsConfirming = true);
        NoteCommand = new Command(ActOnNote);
        BackCommand = new Command(() => IsConfirming = false);
        session.Changed += Refresh;
        session.Background.Changed += Refresh;
        texts.PropertyChanged += (_, _) => Refresh();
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
                if (Set(ref _selected, value))
                {
                    RefreshDetail();
                }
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

    /// <summary>What the game page says of the selected game.</summary>
    public GameDetailViewModel Detail { get; }

    /// <summary>The question about a save, while it is on the screen.</summary>
    public SaveQuestionViewModel? Question { get; private set; }

    /// <summary>What waits from an earlier link, while it is on the screen.</summary>
    public HeldViewModel? Held { get; private set; }

    public bool IsAsking => Question is not null;

    public bool ShowsHeld => Held is not null;

    public bool ShowsGames => IsList && Games.Count > 0;

    public bool IsEmpty => IsList && Games.Count == 0;

    private bool IsList => !IsConfirming && !IsAsking && !ShowsHeld;

    /// <summary>The questions that can be answered now.</summary>
    public int AskCount => Askable().Count;

    public Command NoteCommand { get; }

    /// <summary>Only one message at the top, the most urgent: the smallest window has no room for more.</summary>
    private Note? TopNote
    {
        get
        {
            var background = _session.Background;
            var pending = background.Pending;
            return HasFailure ? new(NoteKind.Failure, FailureText, TextKey.TryAgain)
                : background.Failure == ApiFailure.Offline && pending.Any(item => !item.IsHeld)
                    ? new(NoteKind.Offline, _texts[TextKey.NoteOffline], TextKey.TryAgain)
                : pending.Any(item => item.IsHeld) ? new(NoteKind.Held, _texts[TextKey.NoteHeld], TextKey.Decide)
                : background.IsPaused ? new(NoteKind.Paused, _texts[TextKey.NotePaused], TextKey.Resume)
                : AskCount is > 0 and var asks
                    ? new(NoteKind.Ask, _texts.Count(asks, TextKey.NoteAskOne, TextKey.NoteAskMany), TextKey.Choose)
                : HasToConfirm ? new(NoteKind.Confirm, Doubts.Title, TextKey.Confirm)
                : IsSearching ? new(NoteKind.Searching, SearchingText, TextKey.Stop)
                : null;
        }
    }

    public bool HasNote => TopNote is not null;

    public string NoteText => TopNote?.Text ?? string.Empty;

    public string NoteAction => TopNote is { } note ? _texts[note.Action] : string.Empty;

    public bool IsNoteWarning => TopNote?.Kind is NoteKind.Failure or NoteKind.Offline or NoteKind.Held or NoteKind.Paused;

    public bool IsNoteInfo => TopNote?.Kind is NoteKind.Ask or NoteKind.Confirm;

    public bool IsNoteSearch => TopNote?.Kind == NoteKind.Searching;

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

    private int WaitingCount => _session.Games.Count(game => game.Status == LocalGameStatus.Waiting);

    private async Task ChooseFolderAsync()
    {
        if (await _desktop.PickFolderAsync(_texts[TextKey.ChooseFolder]) is { } folder)
        {
            await _session.AddFolderAsync(folder);
        }
    }

    /// <summary>Asks about every save that waits for an answer.</summary>
    public void AskAll() => Ask(Askable(), isQueue: true);

    /// <summary>Selects a game and, when it has a question, asks it.</summary>
    public void Open(Guid? game, bool asks)
    {
        Close();
        Select(game);
        if (asks && game is { } id && Askable().Contains(id))
        {
            Ask([id], isQueue: false);
        }
    }

    /// <summary>Goes back to the list.</summary>
    public void Close()
    {
        Replace(null, null);
        IsConfirming = false;
        RaiseAll();
    }

    // Saves are not changed while the game is open.
    private List<Guid> Askable()
    {
        var playing = _session.Background.Playing.Select(game => game.Game).ToHashSet();
        var asked = _session.Background.Questions.Select(question => question.Game).ToHashSet();
        return [.. Games.Select(game => game.Game!.Id).Where(id => asked.Contains(id) && !playing.Contains(id))];
    }

    private void Ask(IReadOnlyList<Guid> games, bool isQueue)
    {
        if (games.Count == 0)
        {
            return;
        }

        IsConfirming = false;
        var question = new SaveQuestionViewModel(_session, _texts, _desktop, _announcer, games, isQueue, Leave);
        // So that the view takes the focus to the new question.
        question.Moved += () => Raise(nameof(Question));
        Replace(question, null);
        RaiseAll();
    }

    private void ChangeSave()
    {
        if (Selected?.Game?.Id is { } id)
        {
            Ask([id], isQueue: false);
        }
    }

    private void ShowHeld()
    {
        IsConfirming = false;
        Replace(null, new HeldViewModel(_session, _texts, _announcer, _ask, () => Leave(null), () => IsConfirming = true));
        RaiseAll();
    }

    private void Replace(SaveQuestionViewModel? question, HeldViewModel? held)
    {
        Question?.Forget();
        Held?.Forget();
        (Question, Held) = (question, held);
    }

    private void Leave(Guid? game)
    {
        Close();
        Select(game);
    }

    private void Select(Guid? game)
    {
        if (Games.FirstOrDefault(found => found.Game!.Id == game) is { } card)
        {
            Selected = card;
            RaiseAll();
        }
    }

    private void ActOnNote()
    {
        switch (TopNote?.Kind)
        {
            case NoteKind.Failure or NoteKind.Offline:
                RetryCommand.Execute(null);
                break;
            case NoteKind.Held:
                ShowHeld();
                break;
            case NoteKind.Paused:
                _session.Background.Resume();
                _announcer.Say(_texts[TextKey.ResumedSaid]);
                break;
            case NoteKind.Ask:
                AskAll();
                break;
            case NoteKind.Confirm:
                IsConfirming = true;
                break;
            case NoteKind.Searching:
                _session.StopSearch();
                break;
        }
    }

    private async Task RetryAsync()
    {
        await _session.SendAsync();
        await _session.Background.SendAsync();
    }

    private Task SeeOnSiteAsync() => Selected?.Game?.GameId is { } id ? OpenSiteAsync(id) : Task.CompletedTask;

    private async Task OpenSiteAsync(int? id)
    {
        if (!await _session.OpenSiteAsync(id))
        {
            var address = id is null ? $"{_session.Settings.Address}/library" : $"{_session.Settings.Address}/library/{id}";
            _announcer.Say(_texts.With(TextKey.BrowserFailed, address));
        }
    }

    private void RefreshDetail() => Detail.Show(_selected);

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
        ShowActivities();
        RefreshDetail();
        RaiseAll();
    }

    private void ShowActivities()
    {
        var background = _session.Background;
        var playing = background.Playing.Select(game => game.Game).ToHashSet();
        var checking = background.Checking;
        var queued = background.Pending.Where(item => !item.IsHeld).Select(item => item.Game).ToHashSet();
        foreach (var card in Games)
        {
            var game = card.Game!;
            var isInLibrary = game.Status == LocalGameStatus.InLibrary;
            card.Show(playing.Contains(game.Id) ? GameActivity.Playing
                : checking.Contains(game.Id) ? GameActivity.Checking
                : game.SaveQuestion is not null ? GameActivity.ToChoose
                : GameDetailViewModel.IsRefused(game) ? GameActivity.Refused
                : isInLibrary && queued.Contains(game.Id) ? GameActivity.Queued
                : isInLibrary && (game.LastSession is not null || game.SaveSentAt is not null) ? GameActivity.UpToDate
                : GameActivity.None);
        }
    }

    private enum NoteKind
    {
        Failure,
        Offline,
        Held,
        Paused,
        Ask,
        Confirm,
        Searching,
    }

    private sealed record Note(NoteKind Kind, string Text, TextKey Action);
}
