using GameSphere_desktop.Copies;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Updates;
using Velopack;

namespace GameSphere_desktop.ViewModels;

public enum UpdateStep
{
    /// <summary>Nothing is being done: the newest one, or not looked for yet.</summary>
    Rest,
    Checking,
    Available,
    Downloading,
    /// <summary>Downloaded, and it is not a safe moment to restart.</summary>
    Waiting,
    Restarting,
    Failed,
    /// <summary>This copy never updates itself.</summary>
    NotInstalled,
}

/// <summary>Why the app is not closed yet.</summary>
public enum UpdateWait
{
    Game,
    Save,
    /// <summary>The copy of a world.</summary>
    World,
    SaveCopy,
    Copy,
    Send,
    Search,
    Box,
    Link,
    /// <summary>Something else is being exchanged with the site.</summary>
    Site,
    /// <summary>The person wrote something that is not saved.</summary>
    Text,
}

/// <summary>
/// The version of the app and its updates: looked for at each opening, downloaded only when the person asks, and installed
/// only when nothing would be lost.
/// </summary>
public sealed class UpdateViewModel : ObservableObject, IDisposable
{
    private static readonly TimeSpan CheckLimit = TimeSpan.FromSeconds(30);
    // Without any progress for this long, the download is given up.
    private static readonly TimeSpan StallLimit = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(5);

    private readonly AppSession _session;
    private readonly Texts _texts;
    private readonly IDesktop _desktop;
    private readonly Announcer _announcer;
    private readonly Action<Action> _onUi;
    private readonly Func<UpdateWait?> _unsaved;
    private readonly Func<bool> _hasText;
    private readonly CancellationTokenSource _closing = new();
    private CancellationTokenSource? _work;
    private NewVersion? _found;
    private UpdateStep _step;
    private UpdateFailure _failure;
    private (UpdateWait Why, string Name) _wait;
    private int _percent;
    private bool _isNewest;
    private bool _isLater;
    // The last installation did not replace the app.
    private bool _wasNotReplaced;
    private bool _wasUpdated;
    private bool _showsDone;
    private bool _isDoneSeen;

    /// <param name="unsaved">Something of the window that is being done, or null.</param>
    /// <param name="hasText">The person wrote something that is not saved.</param>
    /// <param name="showVersion">Goes to where the version is.</param>
    public UpdateViewModel(
        AppSession session, Texts texts, IDesktop desktop, Announcer announcer, Action<Action> onUi, Func<UpdateWait?> unsaved,
        Func<bool> hasText, Action showVersion)
    {
        (_session, _texts, _desktop, _announcer, _onUi, _unsaved) = (session, texts, desktop, announcer, onUi, unsaved);
        _hasText = hasText;
        CheckCommand = new AsyncCommand(() => CheckAsync(byHand: true));
        UpdateCommand = new AsyncCommand(UpdateAsync);
        RetryCommand = new Command(() => (_failure == UpdateFailure.Search ? CheckCommand : UpdateCommand).Execute(null));
        CancelCommand = new Command(Cancel);
        LaterCommand = new Command(Later);
        SeeChangesCommand = new Command(() =>
        {
            CloseDone();
            showVersion();
        });
        CloseDoneCommand = new Command(CloseDone);
        texts.PropertyChanged += (_, _) => Refresh();
    }

    /// <summary>Something of the version changed.</summary>
    public event Action? Changed;

    public AsyncCommand CheckCommand { get; }

    public AsyncCommand UpdateCommand { get; }

    public Command RetryCommand { get; }

    public Command CancelCommand { get; }

    public Command LaterCommand { get; }

    public Command SeeChangesCommand { get; }

    public Command CloseDoneCommand { get; }

    public UpdateStep Step => _session.Updater.IsInstalled ? _step : UpdateStep.NotInstalled;

    public UpdateFailure? Failure => _step == UpdateStep.Failed ? _failure : null;

    /// <summary>Why it waits, while it does.</summary>
    public UpdateWait? Wait => _step == UpdateStep.Waiting ? _wait.Why : null;

    public string Version => _texts.With(TextKey.UpdateName, _session.Updater.Version);

    public string? NewVersionNumber => _found?.Version;

    // The block of the preferences.

    public bool IsNewest => Step == UpdateStep.Rest && _isNewest;

    public bool ShowsLastCheck => LastCheck.Length > 0
        && (Step is UpdateStep.Rest or UpdateStep.Checking || Failure == UpdateFailure.Search);

    public string LastCheck => _session.Settings.LastUpdateCheck is { } time
        ? _texts.With(TextKey.UpdateLastCheck, _texts.MomentInline(
            TimeZoneInfo.ConvertTime(time, _session.Clock.LocalTimeZone), _session.Clock.GetLocalNow()))
        : string.Empty;

    public bool ShowsCheck => Step == UpdateStep.Rest;

    public bool IsChecking => _step == UpdateStep.Checking;

    public bool IsAvailable => _step == UpdateStep.Available;

    public string FoundText => _found is { } found ? _texts.With(TextKey.UpdateFound, found.Version, _texts.Size(found.Size)) : string.Empty;

    /// <summary>What the new version changes, or what this one changed just after it was installed.</summary>
    public IReadOnlyList<string> Changes => IsAvailable ? ReleaseNotes.Read(_found?.Notes, _texts.Language)
        : _step == UpdateStep.Rest && _wasUpdated ? ReleaseNotes.Read(ReleaseNotes.Own, _texts.Language)
        : [];

    public bool ShowsChanges => Changes.Count > 0;

    public string ChangesTitle => _texts[IsAvailable ? TextKey.UpdateChanges : TextKey.UpdateChangesNow];

    public bool IsDownloading => _step == UpdateStep.Downloading;

    public string DownloadTitle => _found is { } found ? _texts.With(TextKey.UpdateDownloading, found.Version) : string.Empty;

    public string DownloadAmount => _found is { } found ? _texts.With(TextKey.UpdateProgress, _percent, _texts.Size(found.Size)) : string.Empty;

    public double Ratio => _percent / 100.0;

    public bool ShowsCancel => _step is UpdateStep.Downloading or UpdateStep.Waiting;

    public bool IsWaiting => _step == UpdateStep.Waiting;

    public string ReadyText => !IsWaiting ? string.Empty : _texts.With(TextKey.UpdateReady, _found!.Version) + " " + _texts.With(
        _wait.Why switch
        {
            UpdateWait.Game => TextKey.WaitGame,
            UpdateWait.Save => TextKey.WaitSave,
            UpdateWait.World => TextKey.WaitWorld,
            UpdateWait.SaveCopy => TextKey.WaitSaveCopy,
            UpdateWait.Copy => TextKey.WaitCopy,
            UpdateWait.Send => TextKey.WaitSend,
            UpdateWait.Search => TextKey.WaitSearch,
            UpdateWait.Link => TextKey.WaitLink,
            UpdateWait.Site => TextKey.WaitSite,
            UpdateWait.Text => TextKey.WaitText,
            _ => TextKey.WaitBox,
        }, _wait.Name);

    public bool IsRestarting => _step == UpdateStep.Restarting;

    public bool HasFailed => _step == UpdateStep.Failed;

    public string FailureText => !HasFailed ? string.Empty : _texts[_failure switch
    {
        UpdateFailure.Search => TextKey.UpdateFailSearch,
        UpdateFailure.Match => TextKey.UpdateFailMatch,
        UpdateFailure.Space => TextKey.UpdateFailSpace,
        UpdateFailure.Replace => TextKey.UpdateFailReplace,
        _ => TextKey.UpdateFailNetwork,
    }] + " " + _texts.With(TextKey.UpdateStays, _session.Updater.Version);

    public bool IsNotInstalled => Step == UpdateStep.NotInstalled;

    // The note at the top of the library and of the screen that links the PC.

    public bool HasNote => HasUrgentNote || HasNews;

    /// <summary>What the person asked for is going on, or failed: it comes before every other note.</summary>
    public bool HasUrgentNote => _step is UpdateStep.Downloading or UpdateStep.Waiting or UpdateStep.Restarting
        || (HasFailed && _failure != UpdateFailure.Search);

    /// <summary>A new version, or that the app was updated: they wait for their turn.</summary>
    public bool HasNews => _showsDone || (IsAvailable && !_isLater);

    public string NoteText => _step switch
    {
        UpdateStep.Downloading => _texts.With(TextKey.UpdateNoteDownloading, _found!.Version, _percent),
        UpdateStep.Waiting => ReadyText,
        UpdateStep.Restarting => _texts[TextKey.UpdateClosing],
        UpdateStep.Failed when HasUrgentNote => FailureText,
        _ when _showsDone => _texts.With(TextKey.UpdateDone, _session.Updater.Version),
        UpdateStep.Available => _texts.With(TextKey.UpdateNote, _found!.Version),
        _ => string.Empty,
    };

    public bool IsNoteBad => HasUrgentNote && HasFailed;

    public bool IsNoteDone => !HasUrgentNote && _showsDone;

    public bool IsNoteInfo => !IsNoteBad && !IsNoteDone;

    public bool ShowsNoteUpdate => !HasUrgentNote && !_showsDone && IsAvailable;

    public bool ShowsNoteRetry => IsNoteBad;

    public bool ShowsNoteLater => ShowsNoteUpdate || IsNoteBad;

    public bool ShowsNoteCancel => ShowsCancel;

    public bool ShowsNoteDone => IsNoteDone;

    /// <summary>Only the start and the end of a download are said, not each percent.</summary>
    public Avalonia.Automation.AutomationLiveSetting NoteLive => IsDownloading
        ? Avalonia.Automation.AutomationLiveSetting.Off
        : Avalonia.Automation.AutomationLiveSetting.Polite;

    /// <summary>Tells what the last run left, and looks for a new version.</summary>
    public async Task OpenAsync()
    {
        if (!_session.Updater.IsInstalled)
        {
            return;
        }

        var current = SemanticVersion.Parse(_session.Updater.Version);
        if (_session.Settings.UpdatingTo is { } wanted)
        {
            _wasNotReplaced = SemanticVersion.TryParse(wanted, out var version) && current < version;
            await _session.SetUpdatingToAsync(null);
        }

        if (!SemanticVersion.TryParse(_session.Settings.KnownVersion ?? string.Empty, out var known))
        {
            await _session.SetKnownVersionAsync(_session.Updater.Version);
        }
        else if (current > known)
        {
            (_wasUpdated, _showsDone) = (true, true);
        }

        if (_wasNotReplaced)
        {
            (_step, _failure) = (UpdateStep.Failed, UpdateFailure.Replace);
        }

        Refresh();
        await CheckAsync(byHand: false);
    }

    /// <summary>The note that the app was updated is on the screen.</summary>
    public void DoneShown()
    {
        if (_showsDone && !_isDoneSeen)
        {
            _isDoneSeen = true;
            _ = _session.SetKnownVersionAsync(_session.Updater.Version);
        }
    }

    public void Dispose() => _closing.Cancel();

    private async Task CheckAsync(bool byHand)
    {
        if (Step is not (UpdateStep.Rest or UpdateStep.Available or UpdateStep.Failed))
        {
            return;
        }

        var before = _step;
        Show(UpdateStep.Checking);
        try
        {
            var found = await _session.Updater.CheckAsync(_closing.Token).WaitAsync(CheckLimit, _session.Clock, _closing.Token);
            (_found, _isNewest) = (found, found is null);
            await _session.SetLastUpdateCheckAsync();
            if (found is not null && _wasNotReplaced && !byHand)
            {
                (_failure, before) = (UpdateFailure.Replace, UpdateStep.Failed);
            }
            else
            {
                before = found is null ? UpdateStep.Rest : UpdateStep.Available;
            }

            Show(before);
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
            // The app is closing.
        }
        catch (Exception exception)
        {
            _session.Log.Write("Update.Check", exception);
            // At an opening without a connection nothing is said, only when it was last done.
            if (byHand)
            {
                (_failure, before) = (UpdateFailure.Search, UpdateStep.Failed);
            }

            Show(before);
        }
    }

    private async Task UpdateAsync()
    {
        if (Step is not (UpdateStep.Rest or UpdateStep.Available or UpdateStep.Failed))
        {
            return;
        }

        _wasNotReplaced = false;
        if (_found is null)
        {
            await CheckAsync(byHand: true);
        }

        if (_found is not { } version)
        {
            return;
        }

        using var work = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        _work = work;
        (_isLater, _showsDone, _percent) = (false, false, 0);
        Show(UpdateStep.Downloading);
        _announcer.Say(DownloadTitle);
        try
        {
            await DownloadAsync(version, work.Token);
            _announcer.Say(_texts.With(TextKey.UpdateDownloaded, version.Version));
            await RestartWhenSafeAsync(version, work.Token);
        }
        catch (OperationCanceledException) when (work.IsCancellationRequested)
        {
            await ForgetInstallingAsync();
            if (!_closing.IsCancellationRequested)
            {
                Show(UpdateStep.Available);
                _announcer.Say(_texts.With(TextKey.UpdateCancelled, _session.Updater.Version));
            }
        }
        catch (Exception exception)
        {
            _session.Log.Write("Update", exception);
            await ForgetInstallingAsync();
            _failure = (exception as UpdateException)?.Failure ?? UpdateFailure.Network;
            Show(UpdateStep.Failed);
        }
        finally
        {
            _work = null;
        }
    }

    private async Task DownloadAsync(NewVersion version, CancellationToken cancellationToken)
    {
        using var stall = new CancellationTokenSource(StallLimit, _session.Clock);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, stall.Token);
        var token = stop.Token;
        try
        {
            await _session.Updater.DownloadAsync(
                version,
                percent => _onUi(() =>
                {
                    // Late ones can come after it ended.
                    if (_step == UpdateStep.Downloading && !token.IsCancellationRequested)
                    {
                        stall.CancelAfter(StallLimit);
                        _percent = Math.Clamp(percent, _percent, 100);
                        Refresh();
                    }
                }),
                token).WaitAsync(token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new UpdateException(UpdateFailure.Network);
        }
    }

    private async Task RestartWhenSafeAsync(NewVersion version, CancellationToken cancellationToken)
    {
        do
        {
            while (await ReasonToWaitAsync() is { } reason)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _wait = reason;
                Show(UpdateStep.Waiting);
                await Task.Delay(LookEvery, _session.Clock, cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            // Before closing: afterwards there would be nobody to say it.
            if (!_session.Updater.CanReplace())
            {
                throw new UpdateException(UpdateFailure.Replace);
            }

            await _session.SetUpdatingToAsync(version.Version);
            cancellationToken.ThrowIfCancellationRequested();
            // A game can have been opened meanwhile, and then nothing is being installed yet.
            if (await ReasonToWaitAsync() is null)
            {
                break;
            }

            await ForgetInstallingAsync();
        }
        while (true);

        cancellationToken.ThrowIfCancellationRequested();
        _session.Updater.ApplyOnExit(
            version, _desktop.IsWindowHidden ? [.. _session.RestartArguments, "--background"] : _session.RestartArguments);
        Show(UpdateStep.Restarting);
        _desktop.Quit();
    }

    private async Task<(UpdateWait Why, string Name)?> ReasonToWaitAsync()
    {
        if (_unsaved() is { } box)
        {
            return (box, string.Empty);
        }

        // Read now: nothing is followed while paused or not linked.
        var open = await _session.Background.OpenNowAsync();
        if (open.Count > 0)
        {
            return (UpdateWait.Game, _session.Games.FirstOrDefault(game => open.Contains(game.Id))?.Title ?? string.Empty);
        }

        var background = _session.Background;
        if (background.Playing.Count > 0 || background.Checking.Count > 0)
        {
            return (UpdateWait.Save, string.Empty);
        }

        if (_session.Copies.Progress is { } copy)
        {
            var subject = _session.Copies.Subjects.FirstOrDefault(found => found.Subject == copy.Subject);
            return subject is null ? (UpdateWait.Copy, string.Empty)
                : (subject.Kind == CopyKind.Save ? UpdateWait.SaveCopy : UpdateWait.World, subject.Name);
        }

        if (background.IsBusy && background.Items.Any(item => item is { IsSave: true, IsHeld: false }))
        {
            return (UpdateWait.Send, string.Empty);
        }

        if (_session.Work != SessionWork.None)
        {
            return (UpdateWait.Search, string.Empty);
        }

        if (_session.Busy.IsExchanging || _session.IsSending || _session.Stores.IsReading || background.IsBusy)
        {
            return (UpdateWait.Site, string.Empty);
        }

        if (_unsaved() is { } since)
        {
            return (since, string.Empty);
        }

        return _hasText() ? (UpdateWait.Text, string.Empty) : null;
    }

    private Task ForgetInstallingAsync() =>
        _session.Settings.UpdatingTo is null ? Task.CompletedTask : _session.SetUpdatingToAsync(null);

    private void Cancel()
    {
        if (ShowsCancel)
        {
            _work?.Cancel();
        }
    }

    private void Later()
    {
        _isLater = true;
        if (HasFailed)
        {
            _step = _found is null ? UpdateStep.Rest : UpdateStep.Available;
        }

        Refresh();
        _announcer.Say(_texts[TextKey.UpdateLaterSaid]);
    }

    private void CloseDone()
    {
        DoneShown();
        _showsDone = false;
        Refresh();
    }

    private void Show(UpdateStep step)
    {
        _step = step;
        Refresh();
    }

    private void Refresh()
    {
        RaiseAll();
        Changed?.Invoke();
    }
}
