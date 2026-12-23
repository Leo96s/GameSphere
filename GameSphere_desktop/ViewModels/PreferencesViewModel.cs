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
    private string? _unlinkError;
    private IReadOnlyList<LocalGame> _skipped = [];
    private Language? _shownIn;

    /// <param name="ask">Shows a question over the window.</param>
    /// <param name="unlinked">The PC is no longer linked.</param>
    public PreferencesViewModel(
        AppSession session, Texts texts, IDesktop desktop, Announcer announcer, Action<DialogViewModel> ask, Action unlinked)
    {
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

    private void AskToUnlink()
    {
        UnlinkError = null;
        _ask(new DialogViewModel(
            () => _texts[TextKey.UnlinkTitle], () => _texts[TextKey.UnlinkBody], () => _texts[TextKey.Unlink], () => _texts[TextKey.Cancel],
            UnlinkAsync) { IsDangerous = true });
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
        _announcer.Say(_texts[TextKey.AskAgainDone]);
    }
}
