using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

public enum ImportStep
{
    Searching,
    Sending,
    /// <summary>The site did not take everything.</summary>
    NotSent,
    Empty,
    Result,
}

/// <summary>The first search after linking, from beginning to end.</summary>
public sealed class FirstImportViewModel : ObservableObject
{
    public const int FirstCards = 16;
    private const int RackSize = 8;
    private readonly AppSession _session;
    private readonly Texts _texts;
    private readonly IDesktop _desktop;
    private readonly GameCards _cards;
    private bool _showsAll;
    private bool _showsLeftOut;
    private bool _isRetrying;
    private int _cardCount;

    public FirstImportViewModel(
        AppSession session, Texts texts, IDesktop desktop, DoubtsViewModel doubts, Action stopped, Action openApp, Action validate)
    {
        (_session, _texts, _desktop, Doubts) = (session, texts, desktop, doubts);
        _cards = new GameCards(session, texts);
        StopCommand = new Command(() =>
        {
            session.StopSearch();
            stopped();
        });
        SearchCommand = new AsyncCommand(session.SearchAsync);
        ChooseFolderCommand = new AsyncCommand(ChooseFolderAsync);
        RetryCommand = new AsyncCommand(RetryAsync);
        SeeAllCommand = new Command(() =>
        {
            _showsAll = true;
            Refresh();
        });
        OpenAppCommand = new Command(openApp);
        ValidateCommand = new Command(validate);
        session.Changed += Refresh;
        doubts.PropertyChanged += (_, _) =>
        {
            Raise(nameof(ShowsConfirmLater));
            Raise(nameof(IsDone));
        };
        texts.PropertyChanged += (_, _) => Refresh();
        Refresh();
    }

    public DoubtsViewModel Doubts { get; }

    public Command ValidateCommand { get; }

    public bool HasLoose => IsResult && _session.ToValidate.Count > 0;

    public string LooseText => _texts.Count(_session.ToValidate.Count, TextKey.LooseImportOne, TextKey.LooseImportMany);

    public Command StopCommand { get; }

    public AsyncCommand SearchCommand { get; }

    public AsyncCommand ChooseFolderCommand { get; }

    public AsyncCommand RetryCommand { get; }

    public Command SeeAllCommand { get; }

    public Command OpenAppCommand { get; }

    public IReadOnlyList<GameViewModel> Cards { get; private set; } = [];

    public IReadOnlyList<PlaceViewModel> Places { get; private set; } = [];

    public ImportStep Step => _session.Work switch
    {
        SessionWork.Searching => ImportStep.Searching,
        SessionWork.Sending => ImportStep.Sending,
        _ when _isRetrying => ImportStep.Sending,
        _ when _session.Games.Count == 0 => ImportStep.Empty,
        _ when _session.Failure is not null && WaitingCount > 0 => ImportStep.NotSent,
        _ => ImportStep.Result,
    };

    public bool IsSearching => Step == ImportStep.Searching;

    public bool IsWorking => Step is ImportStep.Searching or ImportStep.Sending;

    public bool IsNotSent => Step == ImportStep.NotSent;

    public bool IsEmpty => Step == ImportStep.Empty;

    public bool IsResult => Step == ImportStep.Result;

    public bool ShowsPlaces => Step is ImportStep.Searching or ImportStep.Sending or ImportStep.NotSent;

    public bool ShowsRack => IsSearching || (Step is ImportStep.Sending or ImportStep.Result && Cards.Count > 0);

    /// <summary>The empty places of the rack while the search goes on.</summary>
    public int Holes => IsSearching ? Math.Max(0, RackSize - Cards.Count) : 0;

    public bool CanSeeAll => ShowsRack && _cardCount > Cards.Count;

    public string SeeAllText => _texts.With(TextKey.SeeAll, _cardCount);

    public string Title => Step switch
    {
        ImportStep.Searching => _texts[TextKey.SearchingTitle],
        ImportStep.Sending => _texts[TextKey.SendingTitle],
        ImportStep.NotSent => _texts.Count(WaitingCount, TextKey.NotSentOne, TextKey.NotSentMany),
        ImportStep.Empty => _texts[TextKey.EmptyTitle],
        _ when NewCount == 0 => _texts[TextKey.NewGamesNone],
        _ => _texts.Count(NewCount, TextKey.NewGamesOne, TextKey.NewGamesMany),
    };

    public string Body => Step switch
    {
        ImportStep.Searching => _texts.With(TextKey.SearchingBody, _texts.Games(_session.Found.Count)),
        ImportStep.Sending => _texts.Count(SendingCount, TextKey.SendingBodyOne, TextKey.SendingBodyMany),
        ImportStep.NotSent => _texts.Failure(_session.Failure!.Value, _session.IsWaking),
        ImportStep.Empty => _texts.Count(_session.Places.Count, TextKey.EmptyBodyOne, TextKey.EmptyBodyMany),
        _ => _texts[TextKey.NoSaveSent],
    };

    public bool HasLostDisk => !IsWorking && _session.Places.Any(place => place.Status == PlaceStatus.Unplugged);

    /// <summary>Some of the games on the rack have hours that nobody knows.</summary>
    public bool HasUnknownHours => IsResult && _session.Games.Any(
        game => game is { Status: LocalGameStatus.InLibrary, IsNew: not false, Minutes: null });

    public bool HasLeftOut => IsResult && _session.LeftOut.Count > 0;

    public string LeftOutText => _texts.Count(_session.LeftOut.Count, TextKey.LeftOutOne, TextKey.LeftOutMany);

    public string LeftOutNames => string.Join(", ", _session.LeftOut) + ".";

    public bool ShowsLeftOut
    {
        get => _showsLeftOut;
        set
        {
            if (Set(ref _showsLeftOut, value))
            {
                Raise(nameof(ShowsLeftOutNames));
            }
        }
    }

    public bool ShowsLeftOutNames => ShowsLeftOut && HasLeftOut;

    public bool CanOpenApp => Step is ImportStep.Sending or ImportStep.NotSent or ImportStep.Result;

    /// <summary>There is nothing left to do here.</summary>
    public bool IsDone => IsResult && !Doubts.HasOpen;

    public bool ShowsConfirmLater => IsResult && Doubts.HasOpen;

    private int WaitingCount => _session.Games.Count(game => game.Status == LocalGameStatus.Waiting);

    private int SendingCount => _isRetrying ? WaitingCount : _session.Found.Count;

    private int NewCount => _session.Games.Count(game => game is { Status: LocalGameStatus.InLibrary, IsNew: true });

    /// <summary>Starts from the beginning.</summary>
    public void Start()
    {
        _showsAll = false;
        SearchCommand.Execute(null);
    }

    private async Task ChooseFolderAsync()
    {
        if (await _desktop.PickFolderAsync(_texts[TextKey.ChooseFolder]) is { } folder)
        {
            await _session.AddFolderAsync(folder);
        }
    }

    private async Task RetryAsync()
    {
        _isRetrying = true;
        Refresh();
        try
        {
            await _session.SendAsync();
        }
        finally
        {
            _isRetrying = false;
            Refresh();
        }
    }

    private void Refresh()
    {
        var all = IsWorking && !_isRetrying
            ? _cards.Of(_session.Found)
            : _cards.Of(_session.Games.Where(game => game.Status == LocalGameStatus.InLibrary).OrderBy(game => game.IsNew == false));
        _cardCount = all.Count;
        var shown = _showsAll ? all : [.. all.Take(FirstCards)];
        if (!shown.SequenceEqual(Cards))
        {
            Cards = shown;
        }

        Places = [.. _session.Places.Select(place => new PlaceViewModel(place, _texts))];
        RaiseAll();
    }
}
