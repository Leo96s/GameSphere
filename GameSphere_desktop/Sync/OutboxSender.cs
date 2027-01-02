using GameSphere_desktop.Storage;

namespace GameSphere_desktop.Sync;

/// <param name="Failure">What stopped the round, or null when it went to the end.</param>
/// <param name="RetryAfter">What the server asked to wait.</param>
/// <param name="Delivered">The server accepted something, so what it says of the account can have changed.</param>
public sealed record SendSummary(ApiFailure? Failure = null, TimeSpan? RetryAfter = null, bool Delivered = false);

/// <summary>Sends what waits in the <see cref="Outbox"/>. What the server refuses never stops the rest.</summary>
public sealed class OutboxSender(GameSphereApi api, LocalState state, Outbox outbox, DeviceKey key, IErrorLog log)
{
    private const string GameNotFound = "game_not_found";
    private readonly SemaphoreSlim _turn = new(1);
    // Of the round that has the turn.
    private bool _delivered;
    // A failure of one change that did not stop the round.
    private ApiException? _passed;
    // A change made from here on keeps what the clock needed then.
    private readonly bool _isWired = Wire(api, outbox);

    private static bool Wire(GameSphereApi api, Outbox outbox)
    {
        outbox.KnownCorrection = () => api.KnownCorrection;
        return true;
    }

    public async Task<SendSummary> RunAsync(CancellationToken cancellationToken)
    {
        await _turn.WaitAsync(cancellationToken);
        try
        {
            _delivered = false;
            _passed = null;
            foreach (var game in state.Games.Where(game => game.Status is LocalGameStatus.Skipped or LocalGameStatus.ToValidate))
            {
                outbox.DropGame(game.Id);
            }

            await SendChangesAsync(cancellationToken);

            foreach (var session in outbox.Sessions.Where(session => !session.IsHeld && session.Minutes > session.SentMinutes))
            {
                await SendAsync(session, cancellationToken);
            }

            foreach (var save in outbox.Saves.Where(save => !save.IsHeld))
            {
                await SendAsync(save, cancellationToken);
            }

            foreach (var match in outbox.Matches.Where(match => !match.IsHeld))
            {
                await SendAsync(match, cancellationToken);
            }

            return new SendSummary(_passed?.Kind, _passed?.RetryAfter, _delivered);
        }
        catch (ApiException exception)
        {
            log.Write("OutboxSender", exception);
            if (exception.Kind == ApiFailure.Unauthorized)
            {
                await ForgetKeyAsync();
            }

            return new SendSummary(exception.Kind, exception.RetryAfter, _delivered);
        }
        finally
        {
            _turn.Release();
        }
    }

    // Before the rest, in the order they were made, which is that of the queue and not of the clock.
    private async Task SendChangesAsync(CancellationToken cancellationToken)
    {
        var changes = outbox.Changes.Where(change => !change.IsHeld).ToList();
        foreach (var change in changes)
        {
            try
            {
                if (await ChangeSending.SendAsync(api, outbox, change.GameId, change.Field, notesRefusal: true, cancellationToken) is { } answer)
                {
                    _delivered = true;
                    outbox.Tell(answer);
                }
            }
            catch (ApiException exception) when (IsAboutItem(exception))
            {
                log.Write("OutboxSender.Change", exception);
                // The site has something else: it is read again.
                _delivered = true;
            }
            // The server is awake and fails at this one: the others still go.
            catch (ApiException exception) when (exception.Kind == ApiFailure.Server && exception.Status is not (502 or 503 or 504))
            {
                log.Write("OutboxSender.Change", exception);
                _passed = exception;
            }
        }
    }

    /// <summary>The game of the server, or null while this one is not in the library.</summary>
    private int? GameId(Guid game) => state.Games.FirstOrDefault(found => found.Id == game)?.GameId;

    // Only these say something about the item. The others stop the round.
    private static bool IsAboutItem(ApiException exception) => exception.Kind == ApiFailure.Rejected;

    private async Task SendAsync(PendingSession session, CancellationToken cancellationToken)
    {
        if (GameId(session.Game) is not { } gameId)
        {
            return;
        }

        try
        {
            // The same for every report of the session.
            if (session.Correction is not { } correction)
            {
                correction = await api.ClockAsync(session.StartedAt, cancellationToken);
                outbox.StampSession(session.Key, correction);
            }

            var answer = await api.ReportSessionAsync(
                gameId, session.Key, session.StartedAt + correction, session.Minutes, cancellationToken);
            _delivered = true;
            outbox.Accept(session.Key, session.Minutes, answer.Unlocked, answer.PlayTime?.Minutes);
            Note(session.Game, game => game.SessionRefusal is null ? game : game with { SessionRefusal = null });
        }
        catch (ApiException exception) when (IsAboutItem(exception))
        {
            log.Write("OutboxSender.Session", exception);
            if (exception.Code == GameNotFound)
            {
                // Removed on the site.
                outbox.DropGame(session.Game);
                foreach (var change in outbox.Changes.Where(change => !change.IsHeld && change.GameId == gameId))
                {
                    outbox.ChangeRefused(change, GameNotFound, isTold: true);
                }

                outbox.DropChanges(gameId, keepsLost: true);
                Note(session.Game, game => game with { SessionRefusal = GameNotFound });
            }
            else if (exception.Code == "session_invalid")
            {
                outbox.DropSession(session.Key);
                Note(session.Game, game => game with { SessionRefusal = exception.Code });
            }
        }
    }

    private async Task SendAsync(PendingMatch match, CancellationToken cancellationToken)
    {
        if (GameId(match.Game) is not { } gameId)
        {
            return;
        }

        try
        {
            var answer = await api.ReportMatchAsync(gameId, match.Result, cancellationToken);
            _delivered = true;
            outbox.AcceptMatch(match, answer.Unlocked);
        }
        catch (ApiException exception) when (IsAboutItem(exception))
        {
            log.Write("OutboxSender.Match", exception);
            if (exception.Code == GameNotFound)
            {
                outbox.DropGame(match.Game);
            }
            else if (exception.Code is "match_invalid" or "not_rocket_league")
            {
                outbox.DropMatch(match.Result.Key);
            }
        }
    }

    private async Task SendAsync(PendingSave save, CancellationToken cancellationToken)
    {
        // It can have been replaced or dropped in the meantime.
        if (GameId(save.Game) is not { } gameId || outbox.Saves.All(found => found.Id != save.Id))
        {
            return;
        }

        byte[] content;
        try
        {
            content = await File.ReadAllBytesAsync(outbox.CopyPath(save), cancellationToken);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            log.Write("OutboxSender.Copy", exception);
            outbox.DropSave(save.Id);
            return;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Write("OutboxSender.Copy", exception);
            return;
        }

        var name = NameToSend(save.FileName);
        try
        {
            if (save.MayHaveArrived
                && await HasArrivedAsync(gameId, name, content.Length, save.TakenAt, save.World is not null, cancellationToken))
            {
                Accepted(save, []);
                return;
            }

            await UploadAsync(save, gameId, name, content, cancellationToken);
        }
        catch (ApiException exception) when (IsAboutItem(exception))
        {
            log.Write("OutboxSender.Save", exception);
            var code = exception.Code ?? (exception.Status == 413 ? "save_too_large" : null);
            if (code == GameNotFound)
            {
                outbox.DropGame(save.Game);
            }
            else if (code is "save_other_game" or "save_type" or "save_empty" or "save_too_large" or "storage_full")
            {
                outbox.DropSave(save.Id);
            }
            else
            {
                return;
            }

            Note(save.Game, game => game with { SaveRefusal = code });
        }
    }

    // Only what the sending itself says can tell that the server did not get it.
    private async Task UploadAsync(PendingSave save, int gameId, string name, byte[] content, CancellationToken cancellationToken)
    {
        // Noted before, so that it is also known if the app ends in the middle.
        outbox.MarkTried(save.Id, true);
        try
        {
            var answer = await api.UploadSaveAsync(gameId, name, content, save.ModifiedAt, cancellationToken);
            Accepted(save, answer.Unlocked);
        }
        catch (ApiException exception) when (exception.NeverSent || exception.Kind is ApiFailure.Limited or ApiFailure.Rejected)
        {
            outbox.MarkTried(save.Id, false);
            throw;
        }
    }

    private async Task<bool> HasArrivedAsync(
        int gameId, string name, long size, DateTimeOffset takenAt, bool isOfWorld, CancellationToken cancellationToken)
    {
        var versions = await api.SavesAsync(gameId, cancellationToken);
        // The worlds of a game share its versions, so that of one can be anywhere.
        return (isOfWorld ? versions : versions.OrderByDescending(version => version.Version).Take(1))
            // The date of a version is of the clock of the site.
            .Any(version => version.FileName == name && version.SizeBytes == size
                && version.UploadedAt > takenAt + (api.KnownCorrection ?? TimeSpan.Zero));
    }

    private void Accepted(PendingSave save, IReadOnlyList<UnlockedAchievement> unlocked)
    {
        _delivered = true;
        outbox.Delivered(save.Id, unlocked);
        Note(save.Game, game => save.World is not { } world
            ? game with { SaveHash = save.Hash, SaveSentAt = save.TakenAt, SaveRefusal = null }
            : game with
            {
                WorldHashes = new Dictionary<string, string>(game.WorldHashes ?? new Dictionary<string, string>()) { [world] = save.Hash },
                SaveSentAt = save.TakenAt,
                SaveRefusal = null,
            });
    }

    // What a header can carry, and what the server would keep.
    internal static string NameToSend(string name)
    {
        var clean = string.Concat(name.Select(letter => char.IsControl(letter) || letter is '"' or '\\' ? '_' : letter)).Trim();
        return clean.Trim('.').Length == 0 ? "save" : clean.Length <= 200 ? clean : clean[^200..].Trim();
    }

    private void Note(Guid id, Func<LocalGame, LocalGame> change)
    {
        state.Update(id, change);
        try
        {
            state.Save();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Write("OutboxSender.State", exception);
        }
    }

    private async Task ForgetKeyAsync()
    {
        try
        {
            await key.DeleteAsync();
        }
        catch (KeyStoreException exception)
        {
            // It is no longer used, and the server does not accept it.
            log.Write("OutboxSender.Key", exception);
        }
    }
}
