using System.Collections.ObjectModel;
using System.ComponentModel;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>One folder that can be a game.</summary>
public sealed class LooseRow : ObservableObject
{
    private readonly Texts _texts;
    private readonly Action _picked;
    private string _name;
    private bool _isEdited;
    private bool _isPicked;
    private TextKey? _error;

    internal LooseRow(LocalGame game, Texts texts, Action picked, Func<string, Task> open)
    {
        (Id, Title, Path, _name, _texts, _picked) = (game.Id, game.Title, game.Path, game.Title, texts, picked);
        OpenCommand = new AsyncCommand(() => open(Path));
    }

    public Guid Id { get; }

    /// <summary>The name that was found.</summary>
    public string Title { get; private set; }

    public string Path { get; private set; }

    public AsyncCommand OpenCommand { get; }

    /// <summary>What the person is writing. A new search does not change it.</summary>
    public string Name
    {
        get => _name;
        set
        {
            if (Set(ref _name, value ?? string.Empty))
            {
                _isEdited = true;
                _error = null;
                RaiseAll();
            }
        }
    }

    public bool IsPicked
    {
        get => _isPicked;
        set
        {
            if (Set(ref _isPicked, value))
            {
                _picked();
            }
        }
    }

    public string? Error => _error is { } key ? _texts.With(key, GameTitle.MaxLength) : null;

    public bool HasError => _error is not null;

    public string PickName => _texts.With(TextKey.LoosePick, Title);

    public string NameLabel => _texts.With(TextKey.LooseNameOf, Title);

    public string OpenName => _texts.With(TextKey.LooseSeeFolderOf, Title);

    /// <returns>False when the name cannot be used, and then <see cref="Error"/> says why.</returns>
    internal bool Check()
    {
        _error = GameTitle.Clean(Name) is null ? TextKey.LooseNameMissing
            : Name.Trim().Length > GameTitle.MaxLength ? TextKey.LooseNameTooLong
            : null;
        RaiseAll();
        return _error is null;
    }

    /// <summary>The person put another name, which only joining keeps.</summary>
    internal bool IsRenamed => _name != Title;

    internal void Update(LocalGame game)
    {
        (Title, Path) = (game.Title, game.Path);
        if (!_isEdited)
        {
            _name = game.Title;
        }

        RaiseAll();
    }
}

/// <summary>Asks which of the folders found outside the stores are games. Nothing of them is sent before that.</summary>
public sealed class ValidateViewModel : ObservableObject
{
    private readonly AppSession _session;
    private readonly Texts _texts;
    private readonly IDesktop _desktop;
    private readonly Announcer _announcer;
    private bool _isUpdating;

    /// <param name="doubts">Asks which game a confirmed name is, when the site is not sure.</param>
    /// <param name="back">Goes to the library.</param>
    public ValidateViewModel(
        AppSession session, Texts texts, IDesktop desktop, Announcer announcer, DoubtsViewModel doubts, Action back)
    {
        (_session, _texts, _desktop, _announcer, Doubts) = (session, texts, desktop, announcer, doubts);
        BackCommand = new Command(back);
        JoinCommand = new AsyncCommand(JoinAsync, () => Picked.Any());
        RejectCommand = new AsyncCommand(RejectAsync, () => Picked.Any());
        PickAllCommand = new Command(PickAll);
        RetryCommand = new AsyncCommand(session.SendAsync);
        ChooseFolderCommand = new AsyncCommand(ChooseFolderAsync);
        session.Changed += Refresh;
        texts.PropertyChanged += Translate;
        doubts.PropertyChanged += Translate;
        Refresh();
    }

    /// <summary>A name cannot be used, so the person has to look at it.</summary>
    public event Action<LooseRow>? NameRefused;

    /// <summary>Some folders were answered, and their rows are gone.</summary>
    public event Action? Answered;

    public DoubtsViewModel Doubts { get; }

    public ObservableCollection<LooseRow> Rows { get; } = [];

    public Command BackCommand { get; }

    public AsyncCommand JoinCommand { get; }

    public AsyncCommand RejectCommand { get; }

    public Command PickAllCommand { get; }

    public AsyncCommand RetryCommand { get; }

    public AsyncCommand ChooseFolderCommand { get; }

    public bool HasRows => Rows.Count > 0;

    public bool IsEmpty => !HasRows;

    public bool IsSearching => _session.Work == SessionWork.Searching;

    public string SearchingText => _texts.Count(Rows.Count, TextKey.LooseSearchingOne, TextKey.LooseSearchingMany);

    public bool ShowsEmptyTitle => IsEmpty && !IsSearching && !HasDoubts;

    public bool ShowsEmptyBody => IsEmpty && !IsSearching;

    public bool HasDoubts => Doubts.Items.Any(item => _session.Games.Any(game => game.Id == item.Id && game.IsValidated));

    /// <summary>The confirmed games that did not reach the site.</summary>
    private IEnumerable<LocalGame> Unsent => _session.Failure is null ? []
        : _session.Games.Where(game => game is { IsValidated: true, Status: LocalGameStatus.Waiting });

    public bool HasUnsent => Unsent.Any();

    public string UnsentText => !HasUnsent ? string.Empty : _texts.With(
        _session.Failure == ApiFailure.Offline ? TextKey.LooseUnsentOffline : TextKey.LooseUnsent,
        string.Join(", ", Unsent.Select(game => game.Title)));

    public string OfflineText => _texts[_session.IsWaking ? TextKey.WakingLong : TextKey.LooseOffline];

    public bool IsOffline => HasRows && !HasUnsent
        && (_session.Failure == ApiFailure.Offline || _session.Library.Failure == ApiFailure.Offline);

    public bool IsNotStored => _session.Problem == SessionProblem.Storage;

    public bool ShowsPickAll => Rows.Count > 1;

    public string PickAllText => _texts[Rows.All(row => row.IsPicked) ? TextKey.LoosePickNone : TextKey.LoosePickAll];

    public string Status => !Picked.Any() ? _texts[TextKey.LooseNonePicked]
        : _texts.With(Picked.Count() == 1 ? TextKey.LoosePickedOne : TextKey.LoosePickedMany, Picked.Count(), Rows.Count);

    public string RejectText => _texts[Picked.Count() == 1 ? TextKey.LooseNotGame : TextKey.LooseNotGames];

    public string JoinText => !Picked.Any() ? _texts[TextKey.LooseJoin]
        : _texts.Count(Picked.Count(), TextKey.LooseJoinGamesOne, TextKey.LooseJoinGamesMany);

    private IEnumerable<LooseRow> Picked => Rows.Where(row => row.IsPicked);

    public void Forget()
    {
        _session.Changed -= Refresh;
        _texts.PropertyChanged -= Translate;
        Doubts.PropertyChanged -= Translate;
    }

    private void Translate(object? sender, PropertyChangedEventArgs change) => Refresh();

    private void Refresh()
    {
        var known = Rows.ToDictionary(row => row.Id);
        var wanted = new List<LooseRow>();
        foreach (var game in _session.ToValidate)
        {
            if (known.TryGetValue(game.Id, out var row))
            {
                row.Update(game);
            }
            else
            {
                row = new LooseRow(game, _texts, RaiseTotals, OpenAsync);
            }

            wanted.Add(row);
        }

        Rows.SyncTo(wanted);
        RaiseTotals();
    }

    private void RaiseTotals()
    {
        if (_isUpdating)
        {
            return;
        }

        RaiseAll();
        JoinCommand.Refresh();
        RejectCommand.Refresh();
    }

    private void PickAll()
    {
        var pick = !Rows.All(row => row.IsPicked);
        _isUpdating = true;
        foreach (var row in Rows)
        {
            row.IsPicked = pick;
        }

        _isUpdating = false;
        RaiseTotals();
    }

    private async Task JoinAsync()
    {
        var picked = Picked.ToList();
        // All of them, so that every name that is wrong says so.
        var refused = picked.Where(row => !row.Check()).ToList();
        if (refused.Count > 0)
        {
            NameRefused?.Invoke(refused[0]);
            return;
        }

        var ids = picked.Select(row => row.Id).ToHashSet();
        await _session.ValidateAsync([.. picked.Select(row => new Validation(row.Id, row.Name))]);
        Answered?.Invoke();
        if (IsNotStored)
        {
            return;
        }

        var games = _session.Games.Where(game => ids.Contains(game.Id)).ToList();
        if (_session.Failure == ApiFailure.Offline)
        {
            _announcer.Say(_texts[TextKey.LooseAddedOffline]);
        }
        else if (games.FirstOrDefault(game => game.Status == LocalGameStatus.ToConfirm) is { } doubt)
        {
            _announcer.Say(_texts.With(TextKey.LooseAddedWhich, doubt.Title));
        }
        else if (_session.Failure is null)
        {
            _announcer.Say(_texts.Count(games.Count, TextKey.LooseAddedOne, TextKey.LooseAddedMany));
        }
    }

    private async Task RejectAsync()
    {
        await _session.RejectAsync([.. Picked.Select(row => row.Id)]);
        Answered?.Invoke();
        if (!IsNotStored)
        {
            _announcer.Say(_texts[TextKey.LooseRefused]);
        }
    }

    private async Task OpenAsync(string path)
    {
        try
        {
            // A game can be known by its program, and then it is the folder of the program that is shown.
            await _desktop.OpenFolderAsync(File.Exists(path) ? System.IO.Path.GetDirectoryName(path)! : path);
        }
        catch (IOException)
        {
            _announcer.Say(_texts[TextKey.LooseFolderFailed]);
        }
    }

    private async Task ChooseFolderAsync()
    {
        if (await _desktop.PickFolderAsync(_texts[TextKey.ChooseFolder]) is { } folder)
        {
            await _session.AddFolderAsync(folder);
        }
    }
}
