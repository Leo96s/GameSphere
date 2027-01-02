using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>The changes of an account, without a network. It changes the games of a <see cref="FakeSite"/>.</summary>
internal sealed class FakeEditSite(FakeSite site) : IEditSite
{
    /// <summary>What was asked, in order.</summary>
    public List<string> Asked { get; } = [];

    /// <summary>Runs before each answer. A test holds it, or throws from it.</summary>
    public Func<string, Task> Before { get; set; } = _ => Task.CompletedTask;

    public SiteStorage Storage { get; set; } = new(214L * 1024 * 1024, 1024L * 1024 * 1024, []);

    public byte[] Content { get; set; } = [1, 2, 3, 4];

    public Task<SiteGame> SetStatusAsync(int gameId, SiteGameStatus status, CancellationToken cancellationToken, DateTimeOffset? changedAt = null, TimeSpan? correction = null) =>
        ChangeAsync($"status {gameId} {status}", gameId, game => game with { Status = status });

    public Task<SiteGame> SetColourAsync(int gameId, SiteCardColor colour, CancellationToken cancellationToken, DateTimeOffset? changedAt = null, TimeSpan? correction = null) =>
        ChangeAsync($"colour {gameId} {colour}", gameId, game => game with { CardColor = colour });

    public Task<SiteGame> SaveReviewAsync(int gameId, int score, string text, CancellationToken cancellationToken, DateTimeOffset? changedAt = null, TimeSpan? correction = null) =>
        ChangeAsync($"review {gameId} {score} {text}", gameId,
            game => game with { Review = new SiteReview(score, text, DateTimeOffset.UnixEpoch) });

    public Task<SiteGame> DeleteReviewAsync(int gameId, CancellationToken cancellationToken, DateTimeOffset? changedAt = null, TimeSpan? correction = null) =>
        ChangeAsync($"delete review {gameId}", gameId, game => game with { Review = null });

    public Task<SiteGame> SetHoursAsync(int gameId, int minutes, CancellationToken cancellationToken, DateTimeOffset? changedAt = null, TimeSpan? correction = null) =>
        ChangeAsync($"hours {gameId} {minutes}", gameId, game => Hours(game, SitePlayTimeSource.Manual, minutes));

    public Task<SiteGame> SelectHoursAsync(int gameId, SitePlayTimeSource source, CancellationToken cancellationToken, DateTimeOffset? changedAt = null, TimeSpan? correction = null) =>
        ChangeAsync($"source {gameId} {source}", gameId, game => game with
        {
            PlayTime = game.PlayTime with
            {
                SelectedSource = source, Minutes = game.PlayTime.Sources.First(found => found.Source == source).Minutes,
            },
        });

    public Task<SiteGame> ChooseSteamGameAsync(int gameId, int appId, CancellationToken cancellationToken) =>
        ChangeAsync($"steam game {gameId} {appId}", gameId, game => Hours(game, SitePlayTimeSource.Steam, 600));

    public Task<SiteGame> ImportHoursAsync(int gameId, string fileName, byte[] content, CancellationToken cancellationToken) =>
        ChangeAsync($"import {gameId} {fileName}", gameId, game => Hours(game, SitePlayTimeSource.File, 2700));

    public Task<SiteGame> SetCoverAsync(int gameId, string fileName, byte[] content, CancellationToken cancellationToken) =>
        ChangeAsync($"cover {gameId} {fileName}", gameId, game => game with
        {
            HasOwnCover = true, CoverUrl = $"/library/{gameId}/cover/0123456789abcdef0123456789abcdef",
        });

    public async Task RemoveGameAsync(int gameId, CancellationToken cancellationToken)
    {
        await AskAsync($"remove {gameId}");
        site.Games.RemoveAll(game => game.Id == gameId);
    }

    public async Task<UploadedSave> SendSaveAsync(
        int gameId, string fileName, byte[] content, IProgress<double>? progress, CancellationToken cancellationToken, DateTimeOffset? modifiedAt = null)
    {
        await AskAsync($"send {gameId} {fileName}");
        progress?.Report(1);
        var id = 100 + site.Saves.Count;
        site.Saves.Insert(0, new ServerSave(site.Saves.Count + 1, fileName, content.Length, DateTimeOffset.UnixEpoch, id));
        return new UploadedSave([new UnlockedAchievement(1, 50)]);
    }

    public async Task<IReadOnlyList<ServerSave>> SavesAsync(int gameId, CancellationToken cancellationToken)
    {
        await AskAsync($"saves {gameId}");
        return [.. site.Saves];
    }

    public async Task<byte[]> SaveContentAsync(int gameId, int saveId, CancellationToken cancellationToken)
    {
        await AskAsync($"content {gameId} {saveId}");
        return Content;
    }

    public async Task DeleteSaveAsync(int gameId, int saveId, CancellationToken cancellationToken)
    {
        await AskAsync($"delete save {gameId} {saveId}");
        site.Saves.RemoveAll(save => save.Id == saveId);
    }

    public async Task<SiteStorage> StorageAsync(CancellationToken cancellationToken)
    {
        await AskAsync("storage");
        return Storage;
    }

    private static SiteGame Hours(SiteGame game, SitePlayTimeSource source, int minutes) => game with
    {
        PlayTime = new SiteGameHours(minutes, source,
        [
            .. game.PlayTime.Sources.Where(found => found.Source != source),
            new SitePlayTimeRecord(source, minutes, DateTimeOffset.UnixEpoch),
        ]),
    };

    private async Task<SiteGame> ChangeAsync(string what, int gameId, Func<SiteGame, SiteGame> change)
    {
        await AskAsync(what);
        var index = site.Games.FindIndex(game => game.Id == gameId);
        if (index < 0)
        {
            throw new ApiException(ApiFailure.Rejected, "game_not_found", status: 404);
        }

        site.Games[index] = change(site.Games[index]);
        return site.Games[index] with { Progress = null };
    }

    private Task AskAsync(string what)
    {
        lock (Asked)
        {
            Asked.Add(what);
        }

        return Before(what);
    }

    public async Task<CareerAnswer> WriteCareerAsync(int gameId, CareerTotals totals, CancellationToken cancellationToken)
    {
        await AskAsync($"career {gameId}");
        return new CareerAnswer(site.Games.First(game => game.Id == gameId).RocketLeague!);
    }
}
