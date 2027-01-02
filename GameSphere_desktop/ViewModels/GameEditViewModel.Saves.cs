using System.Collections.ObjectModel;
using System.Security.Cryptography;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>A version of a save, with what can be done with it.</summary>
public sealed record VersionRow(
    int Id, string Version, string Date, string FileName, string Size, string Reader, bool IsNewest, string DownloadName,
    string DeleteName, AsyncCommand DownloadCommand, Command DeleteCommand);

public sealed partial class GameEditViewModel
{
    private const long Gigabyte = 1024L * 1024 * 1024;
    private readonly Dictionary<int, (AsyncCommand Download, Command Delete)> _versionCommands = [];
    private IReadOnlyList<ServerSave> _saves = [];
    private SiteStorage? _storage;
    private (int Game, int Reads) _storageRead;
    private bool _isFull;
    private readonly Dictionary<int, GameWork> _works = [];
    private Func<string>? _sendError;
    private int? _downloadAgain;
    private Func<string>? _downloadError;

    public ObservableCollection<VersionRow> Versions { get; } = [];

    public AsyncCommand SendSaveCommand => Current.SendSave;

    public AsyncCommand RetrySendCommand => Current.RetrySend;

    public AsyncCommand DownloadAgainCommand => Current.DownloadAgain;

    public bool HasStorage => _storage is not null;

    public string SpaceUsed => _storage is { } storage
        ? _texts.With(TextKey.SpaceUsedOf, Space(storage.UsedBytes), Space(storage.QuotaBytes))
        : string.Empty;

    public double SpaceRatio => _storage is { } storage ? Math.Min(1, (double)storage.UsedBytes / storage.QuotaBytes) : 0;

    public bool IsFull => _isFull || _storage is { } storage && storage.UsedBytes >= storage.QuotaBytes;

    public bool CanSend => CanReachSite && !IsFull;

    public bool IsSending => Current.Sending is not null;

    public string SendingText => Current is { Sending: { } name } work ? _texts.With(TextKey.SendingSave, name, work.Percent) : string.Empty;

    public double SendingRatio => Current.Percent / 100.0;

    public string? SendError => _sendError?.Invoke();

    public bool HasSendError => _sendError is not null;

    public bool CanRetrySend => Current.File is not null && CanSend;

    public string? DownloadError => _downloadError?.Invoke();

    public bool HasDownloadError => _downloadError is not null;

    public bool CanDownloadAgain => _downloadAgain is not null;

    private GameWork Current => WorkOf(GameId);

    // Each game has its commands, so that what runs for one leaves the others free.
    private GameWork WorkOf(int gameId)
    {
        if (_works.TryGetValue(gameId, out var found))
        {
            return found;
        }

        GameWork work = null!;
        work = new GameWork
        {
            SendSave = new AsyncCommand(async () =>
            {
                var id = GameId;
                if (CanSend && !IsRefused(id) && await _desktop.PickFileAsync(_texts[TextKey.ChooseSave]) is { } path && id == GameId)
                {
                    await SendAsync(path);
                }
            }),
            RetrySend = new AsyncCommand(() => work.File is { } path ? SendAsync(path) : Task.CompletedTask),
            DownloadAgain = new AsyncCommand(() => _downloadAgain is { } save ? DownloadAsync(save) : Task.CompletedTask),
            SaveReview = new AsyncCommand(SaveReviewAsync),
            SaveHours = new AsyncCommand(SaveHoursAsync),
            HoursFile = new AsyncCommand(ImportHoursAsync),
            Picture = new AsyncCommand(ChoosePictureAsync),
        };
        return _works[gameId] = work;
    }

    private void ResetSaves()
    {
        (_saves, _storage, _isFull, _storageRead, _sendError) = ([], null, false, default, null);
        (_downloadAgain, _downloadError) = (null, null);
        _versionCommands.Clear();
        Versions.Clear();
    }

    private void ShowSaves(GameSnapshot? snapshot, bool isSavesTab)
    {
        _saves = snapshot?.Saves ?? [];
        Versions.SyncTo([.. _saves.Select((save, index) =>
        {
            var version = save.Version.ToString(_texts.Culture);
            var commands = CommandsOf(save.Id);
            var row = new VersionRow(
                save.Id, "v" + version, _texts.Date(TimeZoneInfo.ConvertTime(save.UploadedAt, _session.Clock.LocalTimeZone)),
                save.FileName, _texts.Size(save.SizeBytes),
                save.Reader is null ? _texts[TextKey.ReaderMissing] : MetricNames.Reader(save.Reader, _texts.Language), index == 0,
                _texts.With(TextKey.DownloadVersion, version), _texts.With(TextKey.DeleteVersion, version), commands.Download,
                commands.Delete);
            // The one of before stays, so that its buttons keep the keyboard.
            return Versions.FirstOrDefault(found => found == row) ?? row;
        })]);
        if (isSavesTab && _storageRead != (GameId, _session.Library.Reads))
        {
            _storageRead = (GameId, _session.Library.Reads);
            _ = ReadStorageAsync();
        }
    }

    private async Task ReadStorageAsync()
    {
        if (await _session.Changes.ReadAsync((site, token) => site.StorageAsync(token)) is { } storage)
        {
            (_storage, _isFull) = (storage, false);
            RaiseAll();
        }
    }

    private (AsyncCommand Download, Command Delete) CommandsOf(int saveId) => _versionCommands.TryGetValue(saveId, out var found)
        ? found
        : _versionCommands[saveId] = (new AsyncCommand(() => DownloadAsync(saveId)), new Command(() => AskToDelete(saveId)));

    private string Space(long bytes) => bytes >= Gigabyte
        ? (bytes / (double)Gigabyte).ToString("#,0.#", _texts.Culture) + " GB"
        : _texts.Size(bytes);

    private async Task SendAsync(string path)
    {
        if (!CanSend || IsRefused(GameId))
        {
            return;
        }

        var (gameId, title, work) = (GameId, _game!.Title, Current);
        (work.File, _sendError) = (path, null);
        var (content, flaw, modifiedAt) = await Task.Run(() => Read(path));
        if (content is null)
        {
            var why = flaw == SaveFlaw.Empty ? TextKey.FileEmpty : GameDetailViewModel.Why(flaw);
            work.File = null;
            ShowSendError(gameId, title, () => _texts[why]);
            return;
        }

        if (IsRefused(gameId))
        {
            return;
        }

        var name = OutboxSender.NameToSend(Path.GetFileName(path));
        var hash = Convert.ToHexStringLower(SHA256.HashData(content));
        (work.Sending, work.Percent) = (name, 0);
        var progress = new Progress<double>(share =>
        {
            if (work.Sending is not null)
            {
                work.Percent = (int)(share * 100);
                Raise(nameof(SendingText));
                Raise(nameof(SendingRatio));
            }
        });
        RaiseAll();

        // Read just before sending: what the page shows can be old.
        var listed = await ListAsync(gameId);
        var earlier = work.Unknown is { } unknown && unknown.Hash == hash ? unknown : null;
        ApiException? failure = null;
        var (result, won) = (Arrival.Arrived, 0);
        if (earlier is not null && listed is null)
        {
            result = Arrival.Unknown;
        }
        else if (earlier?.Known is not { } known || !IsNewIn(listed!, known))
        {
            var outcome = await _session.Changes.RunAsync(
                gameId, (site, token) => site.SendSaveAsync(gameId, name, content, progress, token, modifiedAt));
            if (outcome is null)
            {
                work.Sending = null;
                RaiseAll();
                return;
            }

            (failure, won) = (outcome.Failure, outcome.Answer?.Unlocked.Count ?? 0);
            if (failure is not null)
            {
                var before = listed?.Select(save => save.Id).ToHashSet();
                var after = IsUncertain(failure) ? await ListAsync(gameId) : null;
                result = !IsUncertain(failure) ? Arrival.NotArrived
                    : before is null || after is null ? Arrival.Unknown
                    : IsNewIn(after, before) ? Arrival.Arrived
                    : Arrival.NotArrived;
                if (result == Arrival.Unknown)
                {
                    earlier = new(hash, before);
                }
            }
        }

        work.Sending = null;
        work.Unknown = result == Arrival.Unknown ? earlier : null;
        if (result == Arrival.Arrived)
        {
            work.File = null;
            await _session.NoteSaveSentAsync(gameId, hash);
            _session.Library.Invalidate();
            Tell(gameId, title, won > 0
                ? $"{_texts[TextKey.SaveStored]} {_texts.Count(won, TextKey.NewAchievementsOne, TextKey.NewAchievementsMany)}"
                : _texts[TextKey.SaveStored]);
        }
        else if (result == Arrival.Unknown)
        {
            _session.Library.Invalidate();
            ShowSendError(gameId, title, () => _texts[TextKey.SendSaveUnknown]);
        }
        else if (failure is not null)
        {
            _isFull |= failure.Code == "storage_full";
            var why = failure is { Code: null, Kind: ApiFailure.Server or ApiFailure.Offline }
                ? () => _texts[TextKey.SendSaveFailed]
                : Why(failure, isChange: false);
            ShowSendError(gameId, title, why);
        }

        RaiseAll();

        bool IsNewIn(IReadOnlyList<ServerSave> versions, IReadOnlySet<int> than) =>
            versions.Any(save => !than.Contains(save.Id) && save.FileName == name && save.SizeBytes == content.Length);
    }

    private Task<IReadOnlyList<ServerSave>?> ListAsync(int gameId) =>
        _session.Changes.ReadAsync((site, token) => site.SavesAsync(gameId, token));

    private void ShowSendError(int gameId, string title, Func<string> why)
    {
        if (gameId == GameId)
        {
            _sendError = why;
            RaiseAll();
        }
        else
        {
            Tell(gameId, title, why());
        }
    }

    private static (byte[]? Content, SaveFlaw Flaw, DateTimeOffset? ModifiedAt) Read(string path)
    {
        try
        {
            var flaw = SaveRules.Check(path);
            if (flaw != SaveFlaw.None)
            {
                return (null, flaw, null);
            }

            var content = SaveRules.Read(path, out flaw, out var modifiedAt);
            return (content, flaw, modifiedAt);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return (null, SaveFlaw.Unreadable, null);
        }
    }

    private async Task DownloadAsync(int saveId)
    {
        var gameId = GameId;
        if (!CanReachSite || IsRefused(gameId) || _saves.FirstOrDefault(save => save.Id == saveId) is not { } save)
        {
            return;
        }

        var title = _game!.Title;
        (_downloadAgain, _downloadError) = (null, null);
        RaiseAll();
        // From the choice of the file until it is written.
        using var working = _session.Busy.InWindow();
        if (await _desktop.SaveFileAsync(_texts[TextKey.KeepSaveTitle], SuggestedName(save.FileName)) is not { } path
            || gameId != GameId)
        {
            return;
        }

        if (await IsOfTheGameAsync(path, gameId, title))
        {
            Refuse(gameId, title, TextKey.DownloadOverGame, saveId);
            return;
        }

        if (IsRefused(gameId))
        {
            return;
        }

        var outcome = await _session.Changes.RunAsync(gameId, (site, token) => site.SaveContentAsync(gameId, saveId, token));
        if (outcome is { Failure: { } failure })
        {
            Tell(gameId, title, Why(failure, isChange: false)());
        }
        else if (outcome is { Answer: { } content })
        {
            // Again, because the folders can have changed while it came.
            if (await IsOfTheGameAsync(path, gameId, title))
            {
                Refuse(gameId, title, TextKey.DownloadOverGame, saveId);
            }
            else if (await Task.Run(() => Write(path, content)))
            {
                Tell(gameId, title, _texts[TextKey.SaveKept]);
            }
            else
            {
                Refuse(gameId, title, TextKey.DownloadNotWritten, saveId);
            }
        }
    }

    private Task<bool> IsOfTheGameAsync(string path, int gameId, string title)
    {
        var games = _session.Games;
        return Task.Run(() => SaveDestination.IsOfTheGame(path, games, gameId, title));
    }

    private void Refuse(int gameId, string title, TextKey why, int saveId)
    {
        if (gameId != GameId)
        {
            Tell(gameId, title, _texts[why]);
            return;
        }

        (_downloadAgain, _downloadError) = (saveId, () => _texts[why]);
        RaiseAll();
    }

    // Written next to it and then moved, so that a failure in the middle leaves what was there.
    private static bool Write(string path, byte[] content)
    {
        var part = $"{path}.{Guid.NewGuid():N}.part";
        try
        {
            try
            {
                File.WriteAllBytes(part, content);
                File.Move(part, path, overwrite: true);
                return true;
            }
            finally
            {
                File.Delete(part);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // The name comes from the site, and only its last part is used.
    private static string SuggestedName(string name)
    {
        var last = name[(name.LastIndexOfAny(['/', '\\']) + 1)..];
        var wrong = Path.GetInvalidFileNameChars().Concat(['<', '>', ':', '"', '|', '?', '*']).ToHashSet();
        var clean = string.Concat(last.Select(letter => wrong.Contains(letter) || char.IsControl(letter) ? '_' : letter)).Trim().Trim('.');
        return clean.Length == 0 ? "save" : clean;
    }

    private void AskToDelete(int saveId)
    {
        if (!CanReachSite || _saves.FirstOrDefault(save => save.Id == saveId) is not { } save)
        {
            return;
        }

        var (gameId, title) = (GameId, _game!.Title);
        _ask(new DialogViewModel(
            () => _texts.With(TextKey.VersionDeleteTitle, save.Version), () => _texts[TextKey.VersionDeleteBody],
            () => _texts[TextKey.VersionDelete], () => _texts[TextKey.Cancel], () => Task.CompletedTask)
        {
            IsDangerous = true,
            IsDelete = true,
            BusyText = () => _texts[TextKey.RemovingNow],
            RetryText = () => _texts[TextKey.TryAgain],
            Attempt = async () =>
            {
                if (IsBusy(gameId))
                {
                    return () => _texts[TextKey.ChangeBusy];
                }

                var outcome = await _session.Changes.RunAsync(gameId, async (site, token) =>
                {
                    await site.DeleteSaveAsync(gameId, saveId, token);
                    return true;
                });
                if (outcome is { Failure: { } failure })
                {
                    return Why(failure);
                }

                if (outcome is not null)
                {
                    _session.Library.RemoveSave(gameId, saveId);
                    _session.Library.Invalidate();
                    Tell(gameId, title, _texts[TextKey.VersionDeleted]);
                }

                return null;
            },
        });
    }

    private enum Arrival
    {
        Arrived,
        NotArrived,
        Unknown,
    }

    private sealed record ReviewDraft(int? Score, string Text, Func<string>? Error);

    private sealed record TimeDraft(string Hours, string Minutes, Func<string>? Error);

    /// <param name="Known">The versions that the site had before the sending, or null when they could not be read.</param>
    private sealed record UnknownUpload(string Hash, IReadOnlySet<int>? Known);

    // What is being done for one game, and what failed there. Kept while the PC is linked, so that leaving its page loses nothing.
    private sealed class GameWork
    {
        public required AsyncCommand SendSave { get; init; }
        public required AsyncCommand RetrySend { get; init; }
        public required AsyncCommand DownloadAgain { get; init; }
        public required AsyncCommand SaveReview { get; init; }
        public required AsyncCommand SaveHours { get; init; }
        public required AsyncCommand HoursFile { get; init; }
        public required AsyncCommand Picture { get; init; }

        // Chosen and not yet saved.
        public SiteGameStatus? Status { get; set; }
        public SiteCardColor? Colour { get; set; }
        public SitePlayTimeSource? Source { get; set; }

        public bool IsSavingReview { get; set; }
        public bool IsSavingHours { get; set; }
        public ReviewDraft? Review { get; set; }
        public TimeDraft? Time { get; set; }

        // The name of the file being sent, how much of it went, and the last one chosen, to try it again.
        public string? Sending { get; set; }
        public int Percent { get; set; }
        public string? File { get; set; }
        public UnknownUpload? Unknown { get; set; }
    }
}
