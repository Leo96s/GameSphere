using System.ComponentModel;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tracking;

namespace GameSphere_desktop.ViewModels;

/// <summary>One file that can be chosen as the save, or that the game keeps none.</summary>
public sealed class SaveOption(string group, string? path, Action<SaveOption> picked) : ObservableObject
{
    private bool _isPicked;

    public string Group { get; } = group;

    /// <summary>Null when the answer is that the game keeps no saves.</summary>
    public string? Path { get; } = path;

    public string Name { get; init; } = string.Empty;

    /// <summary>Inside the folder that all the files share.</summary>
    public string Folder { get; init; } = string.Empty;

    public bool HasFolder => Folder.Length > 0;

    public string Changed { get; init; } = string.Empty;

    public string Size { get; init; } = string.Empty;

    /// <summary>Over what the site takes, so it is only kept in this PC.</summary>
    public bool IsBig { get; init; }

    /// <summary>What a screen reader says.</summary>
    public string Description { get; init; } = string.Empty;

    public bool IsPicked
    {
        get => _isPicked;
        set
        {
            if (Set(ref _isPicked, value) && value)
            {
                picked(this);
            }
        }
    }
}

/// <summary>Which file is the save of a game: one question after the other, or the choice of one game.</summary>
public sealed class SaveQuestionViewModel : ObservableObject
{
    private readonly AppSession _session;
    private readonly Texts _texts;
    private readonly IDesktop _desktop;
    private readonly Announcer _announcer;
    private readonly Action<Guid?> _done;
    private readonly List<Guid> _games;
    // The ones that are on the screen because they have a question.
    private readonly HashSet<Guid> _asked;
    private readonly bool _isQueue;
    private IReadOnlyList<SaveCandidate>? _shown;
    private string? _otherPath;
    private int _index;
    private TextKey? _error;

    /// <param name="isQueue">Every question that waits, and not only the one of a game.</param>
    /// <param name="done">Leaves the screen, with the game to select.</param>
    public SaveQuestionViewModel(
        AppSession session, Texts texts, IDesktop desktop, Announcer announcer, IReadOnlyList<Guid> games, bool isQueue,
        Action<Guid?> done)
    {
        (_session, _texts, _desktop, _announcer, _done, _isQueue) = (session, texts, desktop, announcer, done, isQueue);
        _games = [.. games];
        _asked = games.Where(id => Find(id)?.SaveQuestion is not null).ToHashSet();
        NextCommand = new Command(() => Go(_index + 1));
        PickOtherCommand = new AsyncCommand(PickOtherAsync);
        NoSavesCommand = new AsyncCommand(() => AnswerAsync(new SaveChoice(SaveChoiceKind.None, null)));
        BackCommand = new Command(() => _done(GameId));
        AnswerCommand = new AsyncCommand(AnswerPickedAsync, () => Picked is not null && !IsBusy);
        session.Background.Changed += Refresh;
        texts.PropertyChanged += Translate;
        Build(keep: false);
    }

    /// <summary>Tells the view that another game is on the screen.</summary>
    public event Action? Moved;

    public Command NextCommand { get; }

    public AsyncCommand PickOtherCommand { get; }

    public AsyncCommand NoSavesCommand { get; }

    public Command BackCommand { get; }

    public AsyncCommand AnswerCommand { get; }

    public Guid GameId => _games[_index];

    public string Title { get; private set; } = string.Empty;

    public int ColourNumber { get; private set; }

    public bool HasStep => _games.Count > 1;

    public string Step => _texts.With(TextKey.QuestionStep, _index + 1, _games.Count);

    public bool IsEmpty { get; private set; }

    public bool HasFiles => !IsEmpty;

    public string Intro { get; private set; } = string.Empty;

    public string Promise { get; private set; } = string.Empty;

    public string OfflineText => _texts[_session.IsWaking ? TextKey.WakingLong : TextKey.ChooseOffline];

    public bool IsOffline => _session.Background.Failure == ApiFailure.Offline;

    public bool HasSameNames { get; private set; }

    public IReadOnlyList<SaveOption> Other { get; private set; } = [];

    public IReadOnlyList<SaveOption> Likely { get; private set; } = [];

    public IReadOnlyList<SaveOption> Rest { get; private set; } = [];

    public SaveOption NoSaves { get; private set; } = null!;

    public bool HasOther => Other.Count > 0;

    public bool HasRest => Rest.Count > 0;

    public bool ShowsLikelyTitle => HasRest || HasOther;

    public string Root { get; private set; } = string.Empty;

    public bool HasRoot => Root.Length > 0;

    public bool IsBusy { get; private set; }

    public bool IsIdle => !IsBusy;

    public bool HasError => _error is not null && !IsBusy;

    public string Status => _texts[IsBusy ? TextKey.StoringStatus
        : _error is { } error ? error
        : Picked is not { } picked ? TextKey.ChooseToContinue
        : picked.Path is null ? TextKey.NoSaveWillGo
        : picked.IsBig ? TextKey.BigSaveStays
        : TextKey.OnlyThisGoes];

    public string AnswerText => _texts[IsBusy ? TextKey.Storing
        : _error is not null ? TextKey.TryAgain
        : Picked is { Path: null } or { IsBig: true } ? TextKey.KeepAnswer
        : TextKey.SendThisSave];

    public string BackText => _texts[Find(GameId)?.SaveChoice is null ? TextKey.AnswerLater : TextKey.Cancel];

    private SaveOption? Picked => Options.FirstOrDefault(option => option.IsPicked);

    private IEnumerable<SaveOption> Options => [.. Other, .. Likely, .. Rest, NoSaves];

    /// <summary>The screen is gone, so nothing moves it any more.</summary>
    public void Forget()
    {
        _session.Background.Changed -= Refresh;
        _texts.PropertyChanged -= Translate;
    }

    private void Translate(object? sender, PropertyChangedEventArgs change)
    {
        Build(keep: true);
        RaiseAll();
    }

    private LocalGame? Find(Guid id) => _session.Games.FirstOrDefault(game => game.Id == id);

    private void Refresh()
    {
        // The answer raises it too, and then the question is already gone.
        if (IsBusy)
        {
            return;
        }

        var playing = _session.Background.Playing.Select(game => game.Game).ToHashSet();
        var current = GameId;
        _games.RemoveAll(id => playing.Contains(id) || Find(id) is not { Status: not LocalGameStatus.Skipped } game
            || (_asked.Contains(id) && game.SaveQuestion is null));
        if (_games.Count == 0)
        {
            _done(current);
        }
        else if (!_games.Contains(current))
        {
            Go(_index);
        }
        else
        {
            _index = _games.IndexOf(current);
            if (!ReferenceEquals(Find(current)!.SaveQuestion, _shown))
            {
                Build(keep: true);
            }

            RaiseAll();
        }
    }

    private void Go(int index)
    {
        _index = index % _games.Count;
        _otherPath = null;
        _error = null;
        Build(keep: false);
        RaiseAll();
        AnswerCommand.Refresh();
        Moved?.Invoke();
    }

    /// <param name="keep">Of the same game, so what was picked stays.</param>
    private void Build(bool keep)
    {
        var pickedPath = keep ? Picked?.Path : null;
        var hadNone = keep && NoSaves is { IsPicked: true };
        var game = Find(GameId)!;
        _shown = game.SaveQuestion;
        var isChange = game.SaveChoice is not null;
        Title = _texts.With(isChange ? TextKey.ChangeSaveTitle : TextKey.QuestionTitle, game.Title);
        ColourNumber = GameViewModel.NumberOf(game.Title);

        // Without a question, only the file that is chosen can be shown.
        var files = game.SaveQuestion ?? Chosen(game);
        var other = _otherPath is null ? null : Describe(_otherPath);
        var root = CommonFolder([.. files.Select(file => Path.GetDirectoryName(file.Path) ?? string.Empty)]);
        Root = files.Count == 0 ? string.Empty : root;
        IsEmpty = files.Count == 0 && other is null;
        HasSameNames = files.Count > 1 && files.Select(file => Path.GetFileName(file.Path)).Distinct(RealPath.Comparer).Count() == 1;
        Other = other is null ? [] : [Option(other, Path.GetDirectoryName(other.Path) ?? string.Empty)];
        Likely = [.. files.Where(file => file.HasSign).Select(file => Option(file, Inside(root, file.Path)))];
        Rest = [.. files.Where(file => !file.HasSign).Select(file => Option(file, Inside(root, file.Path)))];
        NoSaves = new SaveOption(Group, null, OnPicked) { Name = _texts[TextKey.NoSavesHere] };
        NoSaves.IsPicked = hadNone;
        if (pickedPath is not null && Options.FirstOrDefault(option => option.Path == pickedPath) is { } again)
        {
            again.IsPicked = true;
        }

        Intro = isChange || game.LastSession is not { } last ? _texts[TextKey.SeenChanging]
            : files.Count == 1 ? _texts.With(TextKey.PlayedOne, _texts.Duration(last.Minutes))
            : _texts.With(TextKey.PlayedMany, _texts.Duration(last.Minutes), files.Count);
        Promise = _texts[isChange ? TextKey.PromiseChange : TextKey.PromiseFirst];
    }

    private string Group => "save " + GameId;

    private IReadOnlyList<SaveCandidate> Chosen(LocalGame game) =>
        game.SaveChoice is { Kind: SaveChoiceKind.File, Path: { } path } && Describe(path) is { } file ? [file] : [];

    private static SaveCandidate? Describe(string path)
    {
        try
        {
            var file = new FileInfo(path);
            return file.Exists ? new SaveCandidate(file.FullName, file.Length, new DateTimeOffset(file.LastWriteTimeUtc), true) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    private SaveOption Option(SaveCandidate file, string folder)
    {
        var clock = _session.Clock;
        var changed = _texts.With(TextKey.ChangedWhen, _texts.MomentInline(
            TimeZoneInfo.ConvertTime(file.ChangedAt, clock.LocalTimeZone), clock.GetLocalNow()));
        var (name, size) = (Path.GetFileName(file.Path), _texts.Size(file.Bytes));
        return new SaveOption(Group, file.Path, OnPicked)
        {
            Name = name,
            Folder = folder,
            Changed = changed,
            Size = size,
            IsBig = file.Bytes > SaveRules.MaxBytes,
            Description = _texts.With(TextKey.FileDescription, name, folder, changed, size),
        };
    }

    /// <summary>The folder that all share. It goes one up when a file is right in it, so that each line says its folder.</summary>
    private static string CommonFolder(IReadOnlyList<string> folders)
    {
        if (folders.Count == 0)
        {
            return string.Empty;
        }

        var common = folders[0];
        while (common.Length > 0 && !folders.All(folder => IsIn(folder, common)))
        {
            common = Path.GetDirectoryName(common) ?? string.Empty;
        }

        return folders.Any(folder => RealPath.Comparer.Equals(folder, common))
            ? Path.GetDirectoryName(common) ?? common
            : common;
    }

    private static bool IsIn(string folder, string parent) => RealPath.Comparer.Equals(folder, parent)
        || (folder.Length > parent.Length && Path.EndsInDirectorySeparator(parent + Path.DirectorySeparatorChar)
            && RealPath.Comparer.Equals(folder[..parent.Length], parent)
            && (Path.EndsInDirectorySeparator(parent) || folder[parent.Length] == Path.DirectorySeparatorChar
                || folder[parent.Length] == Path.AltDirectorySeparatorChar));

    private static string Inside(string root, string path)
    {
        var folder = Path.GetDirectoryName(path) ?? string.Empty;
        return root.Length == 0 ? folder
            : RealPath.Comparer.Equals(folder, root) ? string.Empty
            : Path.GetRelativePath(root, folder).Replace('\\', '/');
    }

    private void OnPicked(SaveOption picked)
    {
        foreach (var option in Options.Where(option => option != picked))
        {
            option.IsPicked = false;
        }

        _error = null;
        RaiseAll();
        AnswerCommand?.Refresh();
    }

    private async Task PickOtherAsync()
    {
        var game = GameId;
        if (await _desktop.PickFileAsync(_texts[TextKey.ChooseOtherFile]) is not { } path || game != GameId)
        {
            return;
        }

        _error = Describe(path) is null ? TextKey.FileUnreadable : null;
        _otherPath = path;
        Build(keep: true);
        if (Other.Count > 0)
        {
            Other[0].IsPicked = true;
        }

        RaiseAll();
        AnswerCommand.Refresh();
    }

    private Task AnswerPickedAsync() => Picked is { } picked
        ? AnswerAsync(new SaveChoice(picked.Path is null ? SaveChoiceKind.None : SaveChoiceKind.File, picked.Path))
        : Task.CompletedTask;

    private async Task AnswerAsync(SaveChoice choice)
    {
        var game = GameId;
        var isBig = Picked is { IsBig: true } && choice.Kind == SaveChoiceKind.File;
        IsBusy = true;
        _error = null;
        RaiseAll();
        AnswerCommand.Refresh();
        SaveAnswer answer;
        var flaw = SaveFlaw.None;
        try
        {
            answer = await _session.Background.AnswerAsync(game, choice, refused => flaw = refused);
        }
        finally
        {
            IsBusy = false;
        }

        if (answer != SaveAnswer.Kept)
        {
            _error = GameDetailViewModel.Why(flaw);
            RaiseAll();
            AnswerCommand.Refresh();
            return;
        }

        _announcer.Say(_texts[choice.Kind == SaveChoiceKind.None ? TextKey.AnswerKept
            : isBig ? TextKey.BigSaveKept : TextKey.ChoiceKept]);
        _games.Remove(game);
        if (_isQueue && _games.Count > 0)
        {
            Go(_index);
        }
        else
        {
            _done(game);
        }
    }
}
