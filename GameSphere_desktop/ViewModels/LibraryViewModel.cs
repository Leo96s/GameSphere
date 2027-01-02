using System.Collections.ObjectModel;
using System.Globalization;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

public enum LibraryPage
{
    Cards,
    /// <summary>The page of a game, as on the site.</summary>
    Game,
    /// <summary>What this PC knows of a game, behind the gear.</summary>
    ThisPc,
    /// <summary>The copies of a world or of a big save, reached from <see cref="ThisPc"/>.</summary>
    Copies,
}

/// <summary>The library of the account, the page of a game and what this PC knows of each one.</summary>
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
    private readonly Dictionary<object, LibraryCardViewModel> _cardsByKey = [];
    private readonly Action _validate;
    private IReadOnlyList<LibraryCardViewModel> _all = [];
    private LibraryPage _page;
    private string _search = string.Empty;
    private FilterOption _status;
    private FilterOption _genre;
    private FilterOption _sort;

    /// <param name="showPreferences">Goes to where the limits of the copies are.</param>
    /// <param name="ask">Shows a question over the window.</param>
    /// <param name="validate">Shows the folders that wait to be validated.</param>
    /// <param name="addGame">Shows the page to add a game by hand.</param>
    /// <param name="chooseSteamGame">Shows the Steam games, to choose the one of a game.</param>
    /// <param name="updates">The version of the app, which shares the note at the top.</param>
    public LibraryViewModel(
        AppSession session, Texts texts, IDesktop desktop, Announcer announcer, DoubtsViewModel doubts, Action<DialogViewModel> ask,
        Action validate, Action addGame, Action<int> chooseSteamGame, Action showPreferences, UpdateViewModel updates)
    {
        Updates = updates;
        updates.Changed += () =>
        {
            Raise(nameof(HasNote));
            Raise(nameof(ShowsUpdateNote));
        };
        (_session, _texts, _desktop, _announcer, Doubts, _ask, _validate) = (session, texts, desktop, announcer, doubts, ask, validate);
        Statuses =
        [
            new("all", () => texts[TextKey.All]),
            .. Enum.GetValues<SiteGameStatus>().Select(status => new FilterOption(status.ToString(), () => SiteTexts.Of(texts, status))),
        ];
        Genres =
        [
            new("all", () => texts[TextKey.All]),
            .. SiteTexts.Genres.Select(genre => new FilterOption(genre, () => SiteTexts.Genre(texts, genre))),
        ];
        Sorts =
        [
            new("recent", () => texts[TextKey.SortRecent]), new("hours", () => texts[TextKey.SortHours]),
            new("title", () => texts[TextKey.SortName]),
        ];
        (_status, _genre, _sort) = (Statuses[0], Genres[0], Sorts[0]);
        Sheet = new GameSheetViewModel(
            session, texts, announcer, ChangeSaveOfPage, ShowPcOfPage, desktop, ask, ShowCards, chooseSteamGame);
        Rocket = new RocketLeagueViewModel(
            session, texts, announcer, ask, () => Sheet.IsAchievementsTab ? Sheet.RocketLeagueGame : null, () => Selected?.Game?.GameId);
        Rocket.PropertyChanged += (_, change) =>
        {
            // The question takes the whole page.
            if (change.PropertyName == nameof(RocketLeagueViewModel.IsAsking))
            {
                RaiseAll();
            }
        };
        Sheet.PropertyChanged += (_, _) => Rocket.Refresh();
        AddGameCommand = new Command(addGame);
        ValidateCommand = new Command(validate);
        RefreshSiteCommand = new AsyncCommand(session.Library.RefreshAsync);
        ClearFiltersCommand = new Command(ClearFilters);
        BackToLibraryCommand = new Command(ShowCards);
        BackToGameCommand = new Command(BackToGame);
        GearCommand = new Command(ShowPcOfPage);
        Detail = new GameDetailViewModel(session, texts, ChangeSave, OpenSiteAsync, ShowCopies);
        CopiesPage = new CopiesViewModel(session, texts, desktop, announcer, ask, LeaveCopies);
        Minecraft = new MinecraftViewModel(this, session, texts, ShowCopies, AskPlayer, showPreferences);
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
        session.Background.Changed += () =>
        {
            // A game that closed can have left other worlds.
            if (ShowsMinecraft)
            {
                _ = Minecraft.ReadAsync();
            }
        };
        session.Copies.Changed += RefreshCopies;
        session.Library.Changed += Refresh;
        // Only the page of a game shows something of the hours of the stores.
        session.Stores.Changed += () =>
        {
            if (Page == LibraryPage.Game)
            {
                Sheet.Update(PcOf(Sheet.GameId), Listed(Sheet.GameId));
            }
        };
        texts.PropertyChanged += (_, _) =>
        {
            foreach (var option in Statuses.Concat(Genres).Concat(Sorts))
            {
                option.Refresh();
            }

            Refresh();
        };
        doubts.PropertyChanged += (_, _) => RaiseAll();
        Refresh();
    }

    public DoubtsViewModel Doubts { get; }

    public UpdateViewModel Updates { get; }

    /// <summary>The note at the top is about the version of the app.</summary>
    public bool ShowsUpdateNote => TopNote?.Kind == NoteKind.Update;

    public AsyncCommand SearchCommand { get; }

    public Command StopCommand { get; }

    public AsyncCommand RetryCommand { get; }

    public AsyncCommand ChooseFolderCommand { get; }

    public AsyncCommand SeeOnSiteCommand { get; }

    /// <summary>Shows all the games to confirm.</summary>
    public Command ConfirmCommand { get; }

    public Command BackCommand { get; }

    /// <summary>The games of this PC.</summary>
    public ObservableCollection<GameViewModel> Games { get; } = [];

    /// <summary>The cards on the screen, after the search, the filters and the order.</summary>
    public IReadOnlyList<LibraryCardViewModel> Cards { get; private set; } = [];

    public GameSheetViewModel Sheet { get; }

    public RocketLeagueViewModel Rocket { get; }

    private const int MostOthers = 48;

    /// <summary>To go from the page of a game to another, the last changed first, as on the site.</summary>
    public IReadOnlyList<LibraryCardViewModel> Others { get; private set; } = [];

    public Command ValidateCommand { get; }

    public Command AddGameCommand { get; }

    /// <summary>Nothing is added without a connection.</summary>
    public bool CanAddGame => _session.Library.Failure != ApiFailure.Offline;

    /// <summary>The person came back from a page over this one, and the keyboard was on that page.</summary>
    public event Action? FocusWanted;

    public void TakeFocusBack() => FocusWanted?.Invoke();

    /// <summary>Opens the page of a game that was just added.</summary>
    public void ShowAdded(int gameId)
    {
        CloseOver();
        ShowGame(gameId);
        TakeFocusBack();
    }

    public AsyncCommand RefreshSiteCommand { get; }

    public Command ClearFiltersCommand { get; }

    public Command BackToLibraryCommand { get; }

    public Command BackToGameCommand { get; }

    /// <summary>The gear next to the numbers of the page of a game.</summary>
    public Command GearCommand { get; }

    public IReadOnlyList<FilterOption> Statuses { get; }

    public IReadOnlyList<FilterOption> Genres { get; }

    public IReadOnlyList<FilterOption> Sorts { get; }

    public string Search
    {
        get => _search;
        set
        {
            if (Set(ref _search, value ?? string.Empty))
            {
                ShowCardsFound();
            }
        }
    }

    public FilterOption StatusChoice
    {
        get => _status;
        set => Choose(ref _status, value);
    }

    public FilterOption GenreChoice
    {
        get => _genre;
        set => Choose(ref _genre, value);
    }

    public FilterOption SortChoice
    {
        get => _sort;
        set => Choose(ref _sort, value);
    }

    public LibraryPage Page
    {
        get => _page;
        private set
        {
            if (_page != value)
            {
                _page = value;
                RaiseAll();
            }
        }
    }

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

    /// <summary>The question about who the person is in Rocket League waits behind any other.</summary>
    public bool ShowsRocketQuestion => Rocket is { IsAsking: true } && !IsConfirming && !IsAsking && !IsAskingPlayer && !ShowsHeld;

    public bool ShowsCards => IsList && Page == LibraryPage.Cards;

    public bool ShowsGame => IsList && Page == LibraryPage.Game;

    public bool ShowsPc => IsList && Page == LibraryPage.ThisPc && !IsMinecraft;

    public bool ShowsMinecraft => IsList && Page == LibraryPage.ThisPc && IsMinecraft;

    public bool ShowsCopies => IsList && Page == LibraryPage.Copies;

    private bool IsMinecraft => _selected?.Game?.Store == GameStore.Minecraft;

    public MinecraftViewModel Minecraft { get; }

    public CopiesViewModel CopiesPage { get; }

    /// <summary>The question about who the person is in a world, while it is on the screen.</summary>
    public PlayerQuestionViewModel? PlayerAsked { get; private set; }

    public bool IsAskingPlayer => PlayerAsked is not null;

    /// <summary>The first reading, with nothing kept to show meanwhile.</summary>
    public bool IsLoading => _session.Library is { Library: null, IsReading: true, Failure: null };

    public bool HasFailed => _session.Library is { Library: null, Failure: not null };

    public bool IsEmpty => _all.Count == 0 && !IsLoading && !HasFailed;

    public bool ShowsTools => _all.Count > 0;

    public bool ShowsRack => Cards.Count > 0;

    public bool HasNoMatch => _all.Count > 0 && Cards.Count == 0;

    public bool HasSummary => _session.Library.Library is not null && !IsEmpty;

    /// <summary>Also with an empty library, but not before it is known.</summary>
    public bool ShowsAddGame => HasSummary || IsEmpty;

    public string Summary => _session.Library.Library is { } library
        ? $"{_texts.Games(_all.Count(card => !card.IsDoubt))}, "
            + _texts.Count(library.Progress.Completed, TextKey.AchievementsOne, TextKey.AchievementsMany)
        : string.Empty;

    public bool HasSiteNote => _session.Library is { Library: not null, Failure: not null };

    public string SiteNote => !HasSiteNote ? string.Empty
        // What waits is said where being without the site is said.
        : _session.IsWaking || _session.Library.Failure == ApiFailure.Offline ? WithWaiting(SiteNoteText) : SiteNoteText;

    private string WithWaiting(string note) => WaitingLine.Of(_session, _texts) is { } waiting ? $"{note} {waiting}" : note;

    private string SiteNoteText => _session.IsWaking ? _texts.With(TextKey.WakingLibraryFrom, Moment(_session.Library.Library!.ReadAt))
        : _session.Library.Failure == ApiFailure.Offline
            ? _texts.With(TextKey.LibraryFrom, Moment(_session.Library.Library!.ReadAt))
            : _texts[TextKey.LibraryStale];

    public bool IsSiteNoteWarning => !_session.IsWaking;

    public string FailedTitle => _texts[_session.IsWaking ? TextKey.Waking : TextKey.LibraryFailedTitle];

    public string FailedBody => _texts[_session.IsWaking ? TextKey.WakingBody : TextKey.LibraryFailedBody];

    public bool HasLoose => _session.ToValidate.Count > 0;

    public string LooseText => _texts.Count(_session.ToValidate.Count, TextKey.LooseOne, TextKey.LooseMany);

    /// <summary>The selected game has a page to go back to.</summary>
    public bool CanSeeGame => Listed(Selected?.Game?.GameId) is not null;

    private bool IsList => !IsConfirming && !IsAsking && !IsAskingPlayer && !ShowsHeld && Rocket is not { IsAsking: true };

    /// <summary>The questions that can be answered now.</summary>
    public int AskCount => Askable().Count + (AskablePlayer is null ? 0 : 1);

    /// <summary>What the top of the library says of the questions.</summary>
    private string AskNote => AskablePlayer is not { } player
        ? _texts.Count(AskCount, TextKey.NoteAskOne, TextKey.NoteAskMany)
        : AskCount > 1 ? _texts.With(TextKey.NoteAskBoth, AskCount)
        : _texts.Count(player.Worlds, TextKey.NotePlayerOne, TextKey.NotePlayerMany);

    /// <summary>The same in the menu of the tray.</summary>
    public string TrayAsk => AskablePlayer is null ? _texts.Count(AskCount, TextKey.TrayAskOne, TextKey.TrayAskMany)
        : AskCount > 1 ? _texts.With(TextKey.TrayAskBoth, AskCount)
        : _texts[TextKey.TrayPlayer];

    // As with saves, not while the game is open.
    private (Guid Game, int Worlds)? AskablePlayer =>
        _session.Background.PlayerQuestion is { } question
        && _session.Background.Playing.All(playing => playing.Game != question.Game)
            ? (question.Game, _session.Games.FirstOrDefault(game => game.Id == question.Game)?.PlayerQuestions?.Count ?? 1)
            : null;

    public Command NoteCommand { get; }

    /// <summary>Only one message at the top, the most urgent: the smallest window has no room for more.</summary>
    private Note? TopNote
    {
        get
        {
            var background = _session.Background;
            var pending = background.Pending;
            var update = new Note(NoteKind.Update, string.Empty, TextKey.UpdateAction);
            var isUnsent = pending.Any(item => !item.IsHeld);
            // Also before any reading failed: a sleeping server can hold the requests instead of refusing them.
            var isWaking = _session.IsWaking;
            return Updates.HasUrgentNote ? update
                // The note of the library already says it, and it is only said once.
                : isWaking && !HasSiteNote ? new(NoteKind.Waking, WithWaiting(_texts[TextKey.WakingNote]), TextKey.TryAgain)
                : HasFailure && !isWaking ? new(NoteKind.Failure, FailureText, TextKey.TryAgain)
                : !isWaking && isUnsent && background.Failure == ApiFailure.Offline
                    ? new(NoteKind.Offline, HasSiteNote ? _texts[TextKey.NoteOffline] : WithWaiting(_texts[TextKey.NoteOffline]), TextKey.TryAgain)
                : pending.Any(item => item.IsHeld) ? new(NoteKind.Held, _texts[TextKey.NoteHeld], TextKey.Decide)
                : _session.Lost.Count > 0 ? new(NoteKind.Lost, string.Join("\n", _session.Lost.Select(LostText).Distinct()), TextKey.Close)
                : background.IsPaused ? new(NoteKind.Paused, _texts[TextKey.NotePaused], TextKey.Resume)
                : Updates.HasNews ? update
                : AskCount > 0
                    ? new(NoteKind.Ask, AskNote, TextKey.Choose)
                : HasToConfirm ? new(NoteKind.Confirm, Doubts.Title, TextKey.Confirm)
                : IsSearching ? new(NoteKind.Searching, SearchingText, TextKey.Stop)
                : null;
        }
    }

    private string LostText(LostChange lost) => lost.Code switch
    {
        LostChange.Outdated => _texts.With(TextKey.LostOutdated, lost.Title, _texts[FieldName(lost.Field)]),
        GameDetailViewModel.GameNotFound => _texts.With(TextKey.LostGameGone, lost.Title),
        _ => _texts.With(TextKey.LostRefused, lost.Title, _texts[FieldName(lost.Field)]),
    };

    private static TextKey FieldName(ChangeField field) => field switch
    {
        ChangeField.Status => TextKey.FieldStatus,
        ChangeField.Colour => TextKey.FieldColour,
        ChangeField.Review => TextKey.FieldReview,
        ChangeField.Hours => TextKey.FieldHours,
        _ => TextKey.FieldHoursSource,
    };

    public bool HasNote => TopNote is { Kind: not NoteKind.Update };

    public string NoteText => TopNote?.Text ?? string.Empty;

    public string NoteAction => TopNote is { } note ? _texts[note.Action] : string.Empty;

    public bool IsNoteWarning => TopNote?.Kind is NoteKind.Failure or NoteKind.Offline or NoteKind.Held or NoteKind.Paused or NoteKind.Lost;

    public bool IsNoteInfo => TopNote?.Kind is NoteKind.Waking or NoteKind.Ask or NoteKind.Confirm;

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
    public void AskAll()
    {
        if (Askable() is { Count: > 0 } saves)
        {
            Ask(saves, isQueue: true);
        }
        else
        {
            AskPlayer();
        }
    }

    /// <summary>Selects a game and, when it has a question, asks it.</summary>
    public void Open(Guid? game, bool asks)
    {
        Close();
        Select(game);
        if (Games.FirstOrDefault(found => found.Game!.Id == game) is { } shown)
        {
            if (Listed(shown.Game!.GameId) is { } listed)
            {
                ShowGame(listed.Id);
            }
            else
            {
                ShowPc(shown);
            }
        }
        if (asks && game is { } id && Askable().Contains(id))
        {
            Ask([id], isQueue: false);
        }
        else if (asks && AskablePlayer is { } player && player.Game == game)
        {
            AskPlayer();
        }
    }

    /// <summary>Goes back to the cards.</summary>
    public void Close()
    {
        CloseOver();
        ShowCards();
    }

    public void OpenCard(LibraryCardViewModel card)
    {
        if (card.Site is { } site)
        {
            if (card.Pc is { } pc)
            {
                Selected = pc;
            }

            ShowGame(site.Id);
        }
        else if (card.Pc is { } pc)
        {
            ShowPc(pc);
        }
    }

    public void ShowPc(GameViewModel game)
    {
        Selected = game;
        Page = LibraryPage.ThisPc;
        if (IsMinecraft)
        {
            Minecraft.Show(game.Game);
            _ = Minecraft.ReadAsync();
        }

        ReadForLastMatch(game.Game?.GameId);
        Rocket.Refresh();
        RaiseAll();
    }

    // The last match of Rocket League comes with the page of the game, also read for the page of this PC.
    private void ReadForLastMatch(int? gameId)
    {
        if (gameId is { } id && Listed(id) is { CatalogId: AppSession.RocketLeagueCatalogId } && _session.Library.Game?.Game.Id != id)
        {
            _ = _session.Library.OpenAsync(id);
        }
    }

    private void ShowCopies(CopyTarget target)
    {
        CopiesPage.Open(target);
        Page = LibraryPage.Copies;
    }

    private void LeaveCopies()
    {
        if (Games.FirstOrDefault(game => game.Game!.Id == CopiesPage.Game) is { } game)
        {
            ShowPc(game);
        }
        else
        {
            ShowCards();
        }
    }

    private void AskPlayer()
    {
        if (AskablePlayer is null)
        {
            return;
        }

        IsConfirming = false;
        var question = new PlayerQuestionViewModel(_session, _texts, _announcer, _session.Background.PlayerQuestion!, Leave);
        // So that the view takes the focus to the next world.
        question.Moved += () => Raise(nameof(PlayerAsked));
        Replace(null, null, question);
        RaiseAll();
    }

    // What changes while a copy is made, without reading anything else again.
    private void RefreshCopies()
    {
        RefreshDetail();
        if (IsMinecraft && Page == LibraryPage.ThisPc)
        {
            Minecraft.Show(_selected?.Game);
        }

        if (Page == LibraryPage.Copies)
        {
            CopiesPage.Refresh();
        }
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
        // Minecraft has no save to choose: what is asked of it is who the person is.
        if (IsMinecraft)
        {
            AskPlayer();
        }
        else if (Selected?.Game?.Id is { } id)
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

    private void Replace(SaveQuestionViewModel? question, HeldViewModel? held, PlayerQuestionViewModel? player = null)
    {
        Question?.Forget();
        Held?.Forget();
        PlayerAsked?.Forget();
        (Question, Held, PlayerAsked) = (question, held, player);
    }

    // Back to the page that asked.
    private void Leave(Guid? game)
    {
        CloseOver();
        Select(game);
    }

    // What is over the pages: the questions, what waits from before and the games to confirm.
    private void CloseOver()
    {
        Replace(null, null);
        IsConfirming = false;
        RaiseAll();
    }

    private void ShowCards()
    {
        Page = LibraryPage.Cards;
        Sheet.Close();
        _session.Library.Close();
        RaiseAll();
    }

    private void ShowGame(int gameId)
    {
        Page = LibraryPage.Game;
        Sheet.Open(gameId, PcOf(gameId), Listed(gameId));
        _ = _session.Library.OpenAsync(gameId);
        ShowOthers();
        RaiseAll();
    }

    // The selection can be of another game, such as the one of the last question.
    private void ShowPcOfPage()
    {
        if (PcOf(Sheet.GameId) is { } game)
        {
            ShowPc(game);
        }
    }

    private void ChangeSaveOfPage()
    {
        if (PcOf(Sheet.GameId) is { } game)
        {
            Selected = game;
            ChangeSave();
        }
    }

    private void BackToGame()
    {
        if (Listed(Selected?.Game?.GameId) is { } game)
        {
            ShowGame(game.Id);
        }
    }

    private SiteGame? Listed(int? gameId) =>
        gameId is null ? null : _session.Library.Library?.Games.FirstOrDefault(game => game.Id == gameId);

    private GameViewModel? PcOf(int gameId) => Games.FirstOrDefault(game => game.Game!.GameId == gameId);

    private void ShowOthers()
    {
        var others = _all.Where(card => card.Site is { } site && site.Id != Sheet.GameId)
            .OrderByDescending(card => card.Site!.UpdatedAt).Take(MostOthers).ToList();
        if (!others.SequenceEqual(Others))
        {
            Others = others;
        }
    }

    private void Choose(ref FilterOption field, FilterOption? value)
    {
        // A list forgets what was selected while it is drawn again.
        if (value is not null && Set(ref field, value))
        {
            ShowCardsFound();
        }
    }

    private void ClearFilters()
    {
        (_search, _status, _genre) = (string.Empty, Statuses[0], Genres[0]);
        ShowCardsFound();
    }

    // The games of the account, and those of this PC that it does not have.
    private void MakeCards()
    {
        var listed = _session.Library.Library?.Games ?? [];
        var byGame = Games.Where(game => game.Game!.GameId is not null)
            .GroupBy(game => game.Game!.GameId!.Value)
            .ToDictionary(group => group.Key, group => group.First());
        var ids = listed.Select(game => game.Id).ToHashSet();
        var used = new HashSet<object>();
        var cards = new List<LibraryCardViewModel>();
        var gone = _session.Library.Gone;
        foreach (var game in listed)
        {
            cards.Add(Card(game.Id, game, byGame.GetValueOrDefault(game.Id)));
        }

        foreach (var game in Games.Where(game => game.Game!.GameId is not { } id
            || (ids.Contains(id) ? byGame[id] != game : !gone.Contains(id))))
        {
            cards.Add(Card(game.Game!.Id, null, game));
        }

        foreach (var key in _cardsByKey.Keys.Where(key => !used.Contains(key)).ToList())
        {
            _cardsByKey.Remove(key);
        }

        _all = cards;
        ShowCardsFound();

        LibraryCardViewModel Card(object key, SiteGame? site, GameViewModel? pc)
        {
            used.Add(key);
            if (!_cardsByKey.TryGetValue(key, out var card))
            {
                _cardsByKey[key] = card = new LibraryCardViewModel(_session, _texts, OpenCard);
            }

            card.Update(site, pc);
            return card;
        }
    }

    private void ShowCardsFound()
    {
        var culture = _texts.Culture.CompareInfo;
        var text = _search.Trim();
        var found = _all.Where(card =>
            (text.Length == 0 || culture.IndexOf(card.Title, text, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0)
            && (_status.Value == "all" || card.Site?.Status.ToString() == _status.Value)
            && (_genre.Value == "all" || card.Site?.Genres.Contains(_genre.Value) == true));
        var byName = StringComparer.Create(_texts.Culture, ignoreCase: true);
        // What waits for an answer comes first.
        var ordered = found.OrderByDescending(card => card.IsDoubt);
        var cards = (_sort.Value switch
        {
            "hours" => ordered.ThenByDescending(card => card.Site?.PlayTime.Minutes ?? card.Pc?.Game?.Minutes ?? 0),
            "title" => ordered,
            _ => ordered.ThenByDescending(card => card.Site?.UpdatedAt ?? DateTimeOffset.MinValue),
        }).ThenBy(card => card.Title, byName).ToList();
        // The same list stays, so that the card with the focus is not made again.
        if (!cards.SequenceEqual(Cards))
        {
            Cards = cards;
        }

        RaiseAll();
    }

    private string Moment(DateTimeOffset time) => _texts.MomentInline(
        TimeZoneInfo.ConvertTime(time, _session.Clock.LocalTimeZone), _session.Clock.GetLocalNow());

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
            case NoteKind.Failure or NoteKind.Offline or NoteKind.Waking:
                RetryCommand.Execute(null);
                break;
            case NoteKind.Held:
                ShowHeld();
                break;
            case NoteKind.Lost:
                _session.DismissLost();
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

    private void RefreshDetail()
    {
        Detail.Show(_selected);
        Rocket.Refresh();
    }

    private void Refresh()
    {
        var games = _cards.Of(_session.Games
            // A folder that was not validated is only a message at the top.
            .Where(game => game.Status is not (LocalGameStatus.Skipped or LocalGameStatus.ToValidate))
            .OrderBy(game => game.Title, StringComparer.Create(_texts.Culture, ignoreCase: true)));
        var selected = _selected?.Game?.Id;
        _isRefreshing = true;
        Games.SyncTo(games);
        _isRefreshing = false;
        _selected = Games.FirstOrDefault(game => game.Game!.Id == selected) ?? Games.FirstOrDefault();
        ShowActivities();
        MakeCards();
        if (Page is LibraryPage.ThisPc or LibraryPage.Copies && _selected?.Game?.Id != selected)
        {
            Page = LibraryPage.Cards;
        }

        RefreshCopies();

        // The list only changes with an answer of the site, so a game that it lost was taken out there.
        if (Page == LibraryPage.Game && _session.Library.Library is not null && Listed(Sheet.GameId) is null)
        {
            ShowCards();
            _announcer.Say(_texts[TextKey.GameGone]);
        }

        if (Page == LibraryPage.Game)
        {
            Sheet.Update(PcOf(Sheet.GameId), Listed(Sheet.GameId));
            ShowOthers();
        }

        if (Page == LibraryPage.ThisPc)
        {
            Rocket.Refresh();
        }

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
                : game.SaveQuestion is not null || game.PlayerQuestions is { Count: > 0 } ? GameActivity.ToChoose
                : GameDetailViewModel.IsRefused(game) ? GameActivity.Refused
                : isInLibrary && queued.Contains(game.Id) ? GameActivity.Queued
                : isInLibrary && (game.LastSession is not null || game.SaveSentAt is not null) ? GameActivity.UpToDate
                : GameActivity.None);
        }
    }

    private enum NoteKind
    {
        Waking,
        Failure,
        Offline,
        Held,
        /// <summary>Changes that did not reach the site.</summary>
        Lost,
        Paused,
        Ask,
        Confirm,
        Searching,
        /// <summary>Drawn apart, with its own buttons.</summary>
        Update,
    }

    private sealed record Note(NoteKind Kind, string Text, TextKey Action);
}
