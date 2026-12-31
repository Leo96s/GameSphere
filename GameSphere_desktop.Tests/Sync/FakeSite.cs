using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>The reads of an account, without a network.</summary>
internal sealed class FakeSite : ILibrarySite
{
    private static readonly DateTimeOffset Then = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly HashSet<int> _added = [];

    public List<SiteGame> Games { get; } = [];

    /// <summary>What a PC added to the account. The site lists each one from then on, until a test takes it out.</summary>
    public IReadOnlyDictionary<string, int> Added { get; set; } = new Dictionary<string, int>();

    public SiteAccount? Account { get; set; } = new("Rita", "Test");

    /// <summary>What was asked, in order.</summary>
    public List<string> Asked { get; } = [];

    /// <summary>Runs before each answer. A test holds it, or throws from it.</summary>
    public Func<string, Task> Before { get; set; } = _ => Task.CompletedTask;

    public int Xp { get; set; } = 100;

    public List<SiteAchievement> Achievements { get; } =
    [
        new(1, "hours", 1, 5, AchievementDifficulty.Easy, 50, 5, AchievementState.Done, Then, null),
        new(2, "hours", 2, 20, AchievementDifficulty.Medium, 100, 9, AchievementState.InProgress, null, null),
    ];

    public List<SiteRecentAchievement> Recent { get; } = [];

    public List<ServerSave> Saves { get; } = [new ServerSave(1, "slot.sav", 4, Then, 9, null)];

    public List<SiteMedal> Medals { get; } = [new("collector", "library", 1, 0, [5, 10])];

    public List<SiteGeneralAchievement> General { get; } = [new("games", 1, 1, 10, 30, [new SiteGoal(1, 1, 10)])];

    public static SiteGame Game(int id, string title = "Celeste", string? coverUrl = null) =>
        new(id, title, "About it.", ["platformer"], new DateOnly(2018, 1, 25), SiteCardColor.Sea, SiteGameStatus.Playing, 1, coverUrl,
            Then, Then, new SiteGameHours(60, null, []), null, false, null, new SiteCardProgress(1, 2, null));

    public async Task<LinkedPc> CheckAsync(CancellationToken cancellationToken)
    {
        await AskAsync("current");
        return new LinkedPc(1, "Sala") { Account = Account };
    }

    public async Task<SitePage> LibraryPageAsync(int page, CancellationToken cancellationToken)
    {
        await AskAsync($"page {page}");
        foreach (var (title, id) in Added.Where(game => _added.Add(game.Value) && Games.All(listed => listed.Id != game.Value)).ToList())
        {
            Games.Add(Game(id, title));
        }

        return new SitePage([.. Games.Skip((page - 1) * 48).Take(48)], Games.Count, page, 48);
    }

    public async Task<SiteGame> GameAsync(int gameId, CancellationToken cancellationToken)
    {
        await AskAsync($"game {gameId}");
        return Games.FirstOrDefault(game => game.Id == gameId) ?? throw new ApiException(ApiFailure.Rejected, "game_not_found");
    }

    public async Task<SiteGameAchievements> AchievementsAsync(int gameId, CancellationToken cancellationToken)
    {
        await AskAsync($"achievements {gameId}");
        return new SiteGameAchievements(Achievements.Count, Achievements.Count(found => found.State == AchievementState.Done), [.. Achievements]);
    }

    public async Task<IReadOnlyList<SiteRecentAchievement>> RecentAchievementsAsync(CancellationToken cancellationToken)
    {
        await AskAsync("recent");
        return [.. Recent];
    }

    public async Task<IReadOnlyList<ServerSave>> SavesAsync(int gameId, CancellationToken cancellationToken)
    {
        await AskAsync($"saves {gameId}");
        return [.. Saves];
    }

    public async Task<IReadOnlyList<SiteGeneralAchievement>> GeneralAchievementsAsync(CancellationToken cancellationToken)
    {
        await AskAsync("general");
        return [.. General];
    }

    public async Task<IReadOnlyList<SiteMedal>> MedalsAsync(CancellationToken cancellationToken)
    {
        await AskAsync("medals");
        return [.. Medals];
    }

    public async Task<SiteProgress> ProgressAsync(CancellationToken cancellationToken)
    {
        await AskAsync("progress");
        return new SiteProgress(Xp, 2, 10, 50, 1);
    }

    public async Task<byte[]> OwnCoverAsync(string coverUrl, CancellationToken cancellationToken)
    {
        await AskAsync($"cover {coverUrl}");
        return [1, 2, 3];
    }

    private Task AskAsync(string what)
    {
        lock (Asked)
        {
            Asked.Add(what);
        }

        return Before(what);
    }
}
