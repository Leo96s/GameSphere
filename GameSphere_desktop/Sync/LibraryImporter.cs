using GameSphere_desktop.Storage;

namespace GameSphere_desktop.Sync;

/// <param name="New">Added to the library this time.</param>
/// <param name="Existing">Already in the library, seen this time.</param>
/// <param name="ToConfirm">All that wait for the person.</param>
/// <param name="Waiting">All that are still to be sent.</param>
/// <param name="Failure">What stopped the import, or null when it went to the end.</param>
/// <param name="RetryAfter">What the server asked to wait.</param>
public sealed record ImportSummary(
    int New, int Existing, int ToConfirm, int Waiting, ApiFailure? Failure = null, TimeSpan? RetryAfter = null);

public enum ChoiceKind
{
    Candidate,
    NameOnly,
    Skip,
}

/// <param name="Game">The <see cref="LocalGame.Id"/>.</param>
/// <param name="CatalogId">One of the candidates of the game. Only with <see cref="ChoiceKind.Candidate"/>.</param>
public sealed record Choice(Guid Game, ChoiceKind Kind, int? CatalogId = null);

/// <summary>Sends the games of this PC to the library. What cannot be sent stays waiting for the next time.</summary>
public sealed class LibraryImporter(GameSphereApi api, LocalState state, DeviceKey key, IErrorLog log)
{
    // The most that the server accepts.
    private const int MaxMinutes = 100_000 * 60;
    private readonly SemaphoreSlim _turn = new(1);

    /// <summary>Sends everything that waits. When the PC was unlinked, the key is deleted.</summary>
    public async Task<ImportSummary> RunAsync(CancellationToken cancellationToken)
    {
        await _turn.WaitAsync(cancellationToken);
        try
        {
            state.Save();
            var counts = new Counts();
            ApiException? failure = null;
            try
            {
                await SendAsync(counts, cancellationToken);
            }
            catch (ApiException exception)
            {
                log.Write("LibraryImporter", exception);
                failure = exception;
                if (exception.Kind == ApiFailure.Unauthorized)
                {
                    await ForgetKeyAsync();
                }
            }

            var games = state.Games;
            return new ImportSummary(
                counts.New, counts.Existing,
                games.Count(game => game.Status == LocalGameStatus.ToConfirm), games.Count(game => game.Status == LocalGameStatus.Waiting),
                failure?.Kind, failure?.RetryAfter);
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>Keeps the choices, even without a connection, and sends them.</summary>
    /// <exception cref="ArgumentException">A choice is not possible. None is kept.</exception>
    public async Task<ImportSummary> ConfirmAsync(IReadOnlyList<Choice> choices, CancellationToken cancellationToken)
    {
        var games = state.Games.ToDictionary(game => game.Id);
        if (choices.Any(choice => !games.TryGetValue(choice.Game, out var game) || !IsPossible(choice, game)))
        {
            throw new ArgumentException("A choice does not belong to its game.", nameof(choices));
        }

        foreach (var choice in choices)
        {
            state.Update(choice.Game, game => Decide(game, choice));
        }

        state.Save();
        return await RunAsync(cancellationToken);
    }

    private static bool IsPossible(Choice choice, LocalGame game) => choice.Kind == ChoiceKind.Candidate
        ? game.Candidates.Any(candidate => candidate.CatalogId == choice.CatalogId)
        : choice.CatalogId is null;

    private static LocalGame Decide(LocalGame game, Choice choice) => game.Status == LocalGameStatus.InLibrary || game.IsRemoved ? game : game with
    {
        Status = choice.Kind == ChoiceKind.Skip ? LocalGameStatus.Skipped : LocalGameStatus.Waiting,
        IsDecided = choice.Kind != ChoiceKind.Skip,
        CatalogId = choice.CatalogId,
        CoverUrl = game.Candidates.FirstOrDefault(candidate => candidate.CatalogId == choice.CatalogId)?.CoverUrl,
    };

    private async Task SendAsync(Counts counts, CancellationToken cancellationToken)
    {
        var waiting = state.Games.Where(game => game.Status == LocalGameStatus.Waiting).ToList();
        var ready = waiting.Where(game => game.IsDecided).Select(game => new Ready(game, game.CatalogId, game.CoverUrl)).ToList();
        foreach (var group in waiting.Where(game => !game.IsDecided).Chunk(GameSphereApi.MaxMatched))
        {
            await SplitAsync(group, async part => ready.AddRange(await MatchAsync(part, cancellationToken)), game => Refuse(game, []));
            // Sent along the way, so that a failure in the middle loses little.
            while (ready.Count >= GameSphereApi.MaxImported)
            {
                await SendFirstAsync();
            }
        }

        while (ready.Count > 0)
        {
            await SendFirstAsync();
        }

        async Task SendFirstAsync()
        {
            var group = ready.Take(GameSphereApi.MaxImported).ToList();
            await SplitAsync(group, part => ImportAsync(part, counts, cancellationToken), item => Refuse(item.Game, item.Game.Candidates));
            ready.RemoveRange(0, group.Count);
        }
    }

    /// <summary>Asks what the games are. The ones without doubt are returned, and the others stay for the person.</summary>
    private async Task<IReadOnlyList<Ready>> MatchAsync(IReadOnlyList<LocalGame> games, CancellationToken cancellationToken)
    {
        var answers = await api.MatchAsync([.. games.Select(game => new GameToMatch(game.Title, game.SteamAppId))], cancellationToken);
        var ready = new List<Ready>();
        foreach (var (game, answer) in games.Zip(answers))
        {
            if (answer.GameId is not null || (answer.Match is not null && !game.NeedsConfirmation))
            {
                ready.Add(new Ready(game, answer.Match?.CatalogId, answer.Match?.CoverUrl));
            }
            else
            {
                AskPerson(game, answer.Match is null ? answer.Candidates
                    : [answer.Match, .. answer.Candidates.Where(candidate => candidate.CatalogId != answer.Match.CatalogId)]);
            }
        }

        state.Save();
        return ready;
    }

    private async Task ImportAsync(IReadOnlyList<Ready> items, Counts counts, CancellationToken cancellationToken)
    {
        var answers = await api.ImportAsync(
            [.. items.Select(item => new GameToImport(
                item.Game.Title, item.CatalogId, item.Game.SteamAppId, item.Game.Minutes is > 0 and <= MaxMinutes ? item.Game.Minutes : null))],
            cancellationToken);
        foreach (var (item, answer) in items.Zip(answers))
        {
            // Unless the person removed it while this was being sent.
            state.Update(item.Game.Id, game => game.IsRemoved ? game : game with
            {
                Status = LocalGameStatus.InLibrary, GameId = answer.GameId, IsNew = answer.IsNew, CoverUrl = item.CoverUrl,
            });
            counts.Add(answer.IsNew);
        }

        state.Save();
    }

    private void AskPerson(LocalGame asked, IReadOnlyList<CatalogMatch> candidates)
    {
        // Unless the person decided in the meantime.
        state.Update(asked.Id, game => game.Status == LocalGameStatus.Waiting && game.IsDecided == asked.IsDecided
            ? game with { Status = LocalGameStatus.ToConfirm, Candidates = candidates, IsDecided = false, CatalogId = null, CoverUrl = null }
            : game);
    }

    private void Refuse(LocalGame refused, IReadOnlyList<CatalogMatch> candidates)
    {
        AskPerson(refused, candidates);
        state.Save();
    }

    /// <summary>The server refuses a whole group because of one game, so the group is halved until only that one is left out.</summary>
    private static async Task SplitAsync<T>(IReadOnlyList<T> group, Func<IReadOnlyList<T>, Task> send, Action<T> refuse)
    {
        try
        {
            await send(group);
            return;
        }
        catch (ApiException exception) when (exception.Status == 400)
        {
            if (group.Count == 1)
            {
                refuse(group[0]);
                return;
            }
        }

        var half = group.Count / 2;
        await SplitAsync([.. group.Take(half)], send, refuse);
        await SplitAsync([.. group.Skip(half)], send, refuse);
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
            log.Write("LibraryImporter.Key", exception);
        }
    }

    private sealed record Ready(LocalGame Game, int? CatalogId, string? CoverUrl);

    private sealed class Counts
    {
        public int New { get; private set; }

        public int Existing { get; private set; }

        public void Add(bool isNew)
        {
            if (isNew)
            {
                New++;
            }
            else
            {
                Existing++;
            }
        }
    }
}
