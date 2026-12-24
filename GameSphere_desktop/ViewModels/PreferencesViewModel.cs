using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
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

    public string AskAgainName { get; } = texts.With(TextKey.AskAgainName, game.Title);

    /// <summary>For a folder that the person said is not a game.</summary>
    public string? Reason { get; } = game is { Store: GameStore.Folder, IsValidated: false, IsDecided: false }
        ? texts[TextKey.NotAGame]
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

    /// <param name="ask">Shows a question over the window.</param>
    /// <param name="unlinked">The PC is no longer linked.</param>
    /// <param name="validate">Shows the folders that wait to be validated.</param>
    public PreferencesViewModel(
        AppSession session, Texts texts, IDesktop desktop, Announcer announcer, Action<DialogViewModel> ask, Action unlinked,
        Action validate)
    {
        _validate = validate;
        (_session, _texts, _desktop, _announcer, _ask, _unlinked) = (session, texts, desktop, announcer, ask, unlinked);
        Language = new LanguageViewModel(session, texts);
        AddFolderCommand = new AsyncCommand(AddFolderAsync, () => IsIdle);
        SearchCommand = new AsyncCommand(session.SearchAsync);
        StopCommand = new Command(session.StopSearch);
        UnlinkCommand = new Command(AskToUnlink);
        session.Changed += Refresh;
        texts.PropertyChanged += (_, _) => Refresh();
        Refresh();
    }

    public LanguageViewModel Language { get; }

    public AsyncCommand AddFolderCommand { get; }

    public AsyncCommand SearchCommand { get; }

    public Command StopCommand { get; }

    public Command UnlinkCommand { get; }

    public IReadOnlyList<FolderViewModel> Folders { get; private set; } = [];

    public IReadOnlyList<SkippedViewModel> Skipped { get; private set; } = [];

    public bool HasSkipped => Skipped.Count > 0;

    public bool IsIdle => _session.Work == SessionWork.None;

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
        var loses = minutes > 0 || saves > 0;
        _ask(new DialogViewModel(
            () => _texts[TextKey.UnlinkTitle], () => _texts[loses ? TextKey.UnlinkPendingBody : TextKey.UnlinkBody],
            () => _texts[loses ? TextKey.UnlinkAndDelete : TextKey.Disconnect], () => _texts[TextKey.Cancel], UnlinkAsync)
        {
            IsDangerous = true,
            LeadText = loses ? () => Waiting(minutes, saves) : null,
        });
    }

    private string Waiting(int minutes, int saves)
    {
        var copies = _texts.Count(saves, TextKey.SavesOne, TextKey.SavesMany);
        return minutes == 0 ? _texts.With(TextKey.PendingSavesOnly, copies)
            : saves == 0 ? _texts.With(TextKey.PendingPlay, _texts.Duration(minutes))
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
        RaiseAll();
    }

    private async Task AskAgainAsync(Guid game)
    {
        await _session.AskAgainAsync(game);
        if (_session.ToValidate.Any(found => found.Id == game))
        {
            _validate();
            _announcer.Say(_texts[TextKey.AskAgainValidate]);
            return;
        }

        _announcer.Say(_texts[TextKey.AskAgainDone]);
    }
}
