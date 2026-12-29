using GameSphere_desktop.Copies;
using GameSphere_desktop.Localization;

namespace GameSphere_desktop.ViewModels;

/// <summary>The world or big save whose copies are asked for.</summary>
/// <param name="IsLost">A world that is no longer in the game.</param>
public sealed record CopyTarget(string Subject, CopyKind Kind, Guid Game, string Name, string From, bool IsLost);

/// <summary>One copy of the list.</summary>
public sealed class CopyRowViewModel : ObservableObject
{
    internal CopyRowViewModel(Func<Task> save, Action delete, Action remove)
    {
        SaveCommand = new AsyncCommand(save);
        DeleteCommand = new Command(delete);
        RemoveCommand = new Command(remove);
    }

    public string When { get; private set; } = string.Empty;

    /// <summary>Which save it is of, when the game has copies of more than one.</summary>
    public string? File { get; private set; }

    public CopyLine Status { get; private set; } = new(string.Empty);

    public bool IsThere { get; private set; }

    /// <summary>Its file is gone from a folder that is there.</summary>
    public bool CanRemove { get; private set; }

    public string DeleteName { get; private set; } = string.Empty;

    public bool IsIdle { get; private set; }

    public AsyncCommand SaveCommand { get; }

    public Command DeleteCommand { get; }

    public Command RemoveCommand { get; }

    internal void Show(string when, string? file, CopyLine status, bool isThere, bool canRemove, string deleteName, bool isIdle)
    {
        (When, File, Status, IsThere, CanRemove, DeleteName, IsIdle) = (when, file, status, isThere, canRemove, deleteName, isIdle);
        RaiseAll();
    }
}

/// <summary>The copies of one world or big save: open their folder, keep one elsewhere or delete it.</summary>
public sealed class CopiesViewModel : ObservableObject
{
    private readonly AppSession _session;
    private readonly Texts _texts;
    private readonly IDesktop _desktop;
    private readonly Announcer _announcer;
    private readonly Action<DialogViewModel> _ask;
    private readonly Dictionary<Guid, CopyRowViewModel> _known = [];
    private CopyTarget? _target;
    // The copy being saved elsewhere, and the one that could not be.
    private Guid? _saving;
    private Guid? _failed;
    private TextKey? _error;
    private int _percent;

    internal CopiesViewModel(
        AppSession session, Texts texts, IDesktop desktop, Announcer announcer, Action<DialogViewModel> ask, Action back)
    {
        (_session, _texts, _desktop, _announcer, _ask) = (session, texts, desktop, announcer, ask);
        BackCommand = new Command(back);
        OpenFolderCommand = new AsyncCommand(OpenFolderAsync);
        ChooseAgainCommand = new AsyncCommand(() => _failed is { } id ? SaveAsync(id) : Task.CompletedTask);
        Delete = session.Copies.DeleteAsync;
    }

    /// <summary>Deletes the file of a copy. Another one only to hold the question while it works.</summary>
    public Func<Guid, Task<bool>> Delete { get; set; }

    public Command BackCommand { get; }

    public AsyncCommand OpenFolderCommand { get; }

    /// <summary>Chooses another folder for the copy that could not be saved.</summary>
    public AsyncCommand ChooseAgainCommand { get; }

    public IReadOnlyList<CopyRowViewModel> Rows { get; private set; } = [];

    public bool HasRows => Rows.Count > 0;

    public bool HasNoRows => Rows.Count == 0;

    public string BackText { get; private set; } = string.Empty;

    public string Title => _target?.Name ?? string.Empty;

    public string Subtitle { get; private set; } = string.Empty;

    public bool CanOpenFolder { get; private set; }

    public string? Error => _error is { } error ? _texts[error] : null;

    public bool HasError => _error is not null;

    public bool CanChooseAgain => _error is TextKey.CopySaveNoSpace or TextKey.CopySaveRefused or TextKey.CopySaveFailed;

    public bool HasMissing { get; private set; }

    public bool IsSaving => _saving is not null;

    public string SavingText { get; private set; } = string.Empty;

    public string Percent => $"{_percent}%";

    public double Ratio => _percent / 100.0;

    public string RecoverTitle { get; private set; } = string.Empty;

    public string RecoverLast { get; private set; } = string.Empty;

    internal Guid Game => _target?.Game ?? Guid.Empty;

    internal void Open(CopyTarget target)
    {
        if (_target?.Subject != target.Subject || _target.Game != target.Game)
        {
            _known.Clear();
            (_error, _failed) = (null, null);
        }

        _target = target;
        Refresh();
    }

    public void Refresh()
    {
        if (_target is not { } target)
        {
            return;
        }

        var copies = Copies(target);
        var files = copies.Select(row => row.Copy.Subject).Distinct().Count();
        var isWorld = target.Kind == CopyKind.World;
        BackText = _texts[isWorld ? TextKey.BackToMinecraft : TextKey.BackToGameSettings];
        var from = isWorld ? target.From : _texts.With(TextKey.SaveFrom, target.From);
        Subtitle = copies.Count == 0 ? from + "."
            : files > 1 ? $"{_texts.With(TextKey.SavesOfGame, files)} {_texts.Count(_session.Copies.PerItem, TextKey.KeptEachOne, TextKey.KeptEachMany)}"
            : $"{from}. {_texts.Count(_session.Copies.PerItem, TextKey.KeptOne, TextKey.KeptMany)}";
        RecoverTitle = _texts[isWorld ? TextKey.RecoverWorld : TextKey.RecoverSave];
        RecoverLast = _texts[isWorld ? TextKey.RecoverPutWorld : TextKey.RecoverPutSave];
        CanOpenFolder = copies.Count > 0 && Directory.Exists(Folder(copies));
        HasMissing = copies.Any(row => row.IsMissing && Directory.Exists(row.Copy.Folder));
        SavingText = _saving is { } saving && copies.FirstOrDefault(row => row.Copy.Id == saving) is { } being
            ? _texts.With(TextKey.SavingCopy, CopyLines.When(_texts, _session.Clock, being.Copy.TakenAt))
            : string.Empty;

        var rows = copies.Select(row => Row(row, files > 1)).ToList();
        if (!rows.SequenceEqual(Rows))
        {
            Rows = rows;
        }

        RaiseAll();
    }

    private CopyRowViewModel Row(CopyRow row, bool withFile)
    {
        var id = row.Copy.Id;
        if (!_known.TryGetValue(id, out var shown))
        {
            _known[id] = shown = new CopyRowViewModel(() => SaveAsync(id), () => AskToDelete(id), () => Remove(id));
        }

        // Only asked for a missing one, because this runs at each percent of a copy.
        var isFolderThere = !row.IsMissing || Directory.Exists(row.Copy.Folder);
        var when = CopyLines.Date(_texts, _session.Clock, row.Copy.TakenAt);
        var status = !row.IsMissing
            ? new CopyLine(_texts.With(TextKey.CopyComplete, _texts.Size(row.Copy.Bytes)), IsOk: true)
            : new CopyLine(_texts[isFolderThere ? TextKey.CopyMissing : TextKey.CopyFolderNotFound], IsWarn: true);
        shown.Show(
            when, withFile ? row.Copy.From : null, status, !row.IsMissing, row.IsMissing && isFolderThere,
            _texts.With(TextKey.DeleteCopyName, CopyLines.When(_texts, _session.Clock, row.Copy.TakenAt)), !IsSaving);
        return shown;
    }

    /// <summary>Those of a world, or of all the big saves of a game, the newest first.</summary>
    private IReadOnlyList<CopyRow> Copies(CopyTarget target) =>
    [
        .. _session.Copies.Subjects
            .Where(subject => target.Kind == CopyKind.World
                ? subject.Subject == target.Subject : subject.Kind == CopyKind.Save && subject.Game == target.Game)
            .SelectMany(subject => subject.Copies).OrderByDescending(row => row.Copy.TakenAt),
    ];

    private string Folder(IReadOnlyList<CopyRow> copies) =>
        copies.FirstOrDefault(row => !row.IsMissing)?.Copy.Folder ?? _session.Copies.Folder;

    private async Task OpenFolderAsync()
    {
        var copies = _target is { } target ? Copies(target) : [];
        try
        {
            await _desktop.OpenFolderAsync(Folder(copies));
        }
        catch (IOException)
        {
            _announcer.Say(_texts[TextKey.LooseFolderFailed]);
        }
    }

    private async Task SaveAsync(Guid id)
    {
        var copy = _session.Copies.Subjects.SelectMany(subject => subject.Copies).FirstOrDefault(row => row.Copy.Id == id)?.Copy;
        if (IsSaving || copy is null
            || await _desktop.SaveFileAsync(_texts[TextKey.KeepCopyTitle], copy.FileName) is not { } destination)
        {
            return;
        }

        (_saving, _percent, _error, _failed) = (id, 0, null, null);
        Refresh();
        var progress = new Progress<int>(percent =>
        {
            _percent = percent;
            Raise(nameof(Percent));
            Raise(nameof(Ratio));
        });
        CopySaveAnswer answer;
        try
        {
            answer = await _session.Copies.SaveElsewhereAsync(id, destination, progress, CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            // The app is closing.
            _saving = null;
            Refresh();
            return;
        }

        _saving = null;
        _error = answer switch
        {
            CopySaveAnswer.Saved => null,
            CopySaveAnswer.NoSpace => TextKey.CopySaveNoSpace,
            CopySaveAnswer.Refused => TextKey.CopySaveRefused,
            CopySaveAnswer.Missing => TextKey.CopySaveMissing,
            _ => TextKey.CopySaveFailed,
        };
        _failed = _error is null ? null : id;
        if (_error is null)
        {
            _announcer.Say(_texts[TextKey.CopySavedSaid]);
        }

        Refresh();
    }

    private void Remove(Guid id)
    {
        _session.Copies.RemoveMissing(id);
        _announcer.Say(_texts[TextKey.RemovedFromList]);
        Refresh();
    }

    private void AskToDelete(Guid id)
    {
        if (IsSaving || _target is not { } target
            || Copies(target) is not { } copies
            || copies.FirstOrDefault(row => row.Copy.Id == id) is not { } found)
        {
            return;
        }

        var only = _session.Copies.IsOnly(id);
        var rest = copies.Count(row => !row.IsMissing && row.Copy.Id != id && row.Copy.Subject == found.Copy.Subject);
        var name = copies.Any(row => row.Copy.Subject != found.Copy.Subject) ? found.Copy.From ?? target.Name : target.Name;
        var day = () => CopyLines.When(_texts, _session.Clock, found.Copy.TakenAt);
        _ask(new DialogViewModel(
            () => _texts[only ? TextKey.DeleteOnlyTitle : TextKey.DeleteCopyTitle],
            () => only ? _texts.With(target.IsLost ? TextKey.DeleteOnlyLost : TextKey.DeleteOnlyBody, name)
                : _texts.With(rest == 1 ? TextKey.DeleteRestOne : TextKey.DeleteRestMany, day(), rest),
            () => _texts[TextKey.DeleteCopy], () => _texts[TextKey.Cancel], () => Task.CompletedTask)
        {
            IsDangerous = true,
            IsDelete = true,
            BusyText = () => _texts[TextKey.DeletingCopy],
            RetryText = () => _texts[TextKey.TryAgain],
            Attempt = async () =>
            {
                if (!await Delete(id))
                {
                    return () => _texts[TextKey.DeleteCopyFailed];
                }

                _announcer.Say(_texts[TextKey.CopyDeleted]);
                Refresh();
                return null;
            },
        });
    }
}
