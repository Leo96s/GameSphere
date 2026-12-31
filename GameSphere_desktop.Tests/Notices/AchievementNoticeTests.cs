using Avalonia.Headless.XUnit;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Notices;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.Views;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.Tracking;
using GameSphere_desktop.Views;
using GameSphere_desktop.Views.Controls;

namespace GameSphere_desktop.Tests.Notices;

/// <summary>What the notice of an achievement says, and its icon.</summary>
[Collection(nameof(TestDesk))]
public sealed class AchievementNoticeTests
{
    private static readonly LocalGame Dave = new(
        Guid.NewGuid(), "Dave the Diver", GameStore.Steam, "/games/dave", null, 2940, false, LocalGameStatus.InLibrary);

    private static UnlockedAchievement Goals(int id, AchievementDifficulty difficulty, int xp, long target) =>
        new(id, xp, "rl:goals", target, difficulty, id, 10);

    private static Notice NoticeOf(params UnlockedAchievement[] unlocked)
    {
        var shown = new List<Notice>();
        var clock = new ManualClock { SkipsWaits = false };
        using var board = new NoticeBoard(
            new Texts(Language.Portuguese), clock, new Collect(shown), () => new NoticeMoment(true, false, false, [Dave]),
            new MemoryLog(), action => action());
        board.Tell(new SessionSummary(Dave.Id, 60, unlocked));
        clock.Advance(TimeSpan.FromSeconds(3));
        return Assert.Single(shown);
    }

    [Fact]
    public void One_says_its_name_its_sentence_its_xp_and_has_its_icon()
    {
        var notice = NoticeOf(Goals(3, AchievementDifficulty.Hard, 250, 100));

        Assert.Equal(("Artilheiro III", "Marca 100 golos", "+250 XP", null), (notice.Title, notice.Body, notice.XpText, notice.More));
        Assert.Equal(new NoticeIcon("soccer-ball", AchievementDifficulty.Hard, null), notice.Icon);
        Assert.Equal("1 conquista em Dave the Diver", notice.Context);
    }

    [Fact]
    public void Several_say_the_hardest_and_how_many_more_with_all_the_xp()
    {
        var notice = NoticeOf(
            Goals(1, AchievementDifficulty.Easy, 50, 1), Goals(5, AchievementDifficulty.Epic, 600, 500),
            Goals(2, AchievementDifficulty.Medium, 100, 25));

        Assert.Equal(("Artilheiro V", "e mais 2", "+750 XP"), (notice.Title, notice.More, notice.XpText));
        Assert.Equal(AchievementDifficulty.Epic, notice.Icon!.Difficulty);
        Assert.Equal("3 conquistas em Dave the Diver", notice.Context);
    }

    [Fact]
    public void Of_those_as_hard_it_says_the_highest_goal()
    {
        var notice = NoticeOf(Goals(1, AchievementDifficulty.Easy, 50, 1), Goals(2, AchievementDifficulty.Easy, 50, 25));

        Assert.Equal(("Artilheiro II", "Marca 25 golos"), (notice.Title, notice.Body));
    }

    [Fact]
    public void An_official_one_has_the_name_and_the_image_of_steam()
    {
        var steam = new SiteSteamAchievement(
            new SiteText("Casa\u0007 cheia", "Full house"), new SiteText("Joga em todos", "Play all"),
            "https://shared.akamai.steamstatic.com/a.jpg", 3, false);

        var notice = NoticeOf(new UnlockedAchievement(9, 100, "steam", 1, AchievementDifficulty.Medium, 1, 1, steam));

        Assert.Equal(("Casa cheia", "Joga em todos"), (notice.Title, notice.Body));
        Assert.Equal("https://shared.akamai.steamstatic.com/a.jpg", notice.Icon!.IconUrl);
    }

    [Fact]
    public void A_server_of_before_that_only_says_the_xp_keeps_the_notice_of_before()
    {
        var notice = NoticeOf(new UnlockedAchievement(1, 100), new UnlockedAchievement(2, 50));

        Assert.Equal(("2 conquistas em Dave the Diver", "+150 XP"), (notice.Title, notice.XpText));
        Assert.Null(notice.Icon);
        Assert.Null(notice.More);
    }

    [Fact]
    public void A_difficulty_that_the_app_does_not_know_does_not_stop_the_answer()
    {
        var answer = System.Text.Json.JsonSerializer.Deserialize<SessionAnswer>(
            """{"unlocked":[{"id":1,"xp":50,"metric":"rl:goals","target":1,"difficulty":"mythic"},{"id":2,"xp":5,"difficulty":"godGamer"}]}""",
            System.Text.Json.JsonSerializerOptions.Web)!;

        Assert.Equal([null, AchievementDifficulty.GodGamer], answer.Unlocked.Select(found => found.Difficulty));
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_picture_for_the_system_is_a_file_with_the_symbol_even_when_the_image_fails(bool throws)
    {
        using var data = new TemporaryData();
        var pictures = new NoticePictures(
            data.Folder.FilePath("icons"),
            _ => throws ? Task.FromException<string?>(new IOException("No image.")) : Task.FromResult<string?>(null), new MemoryLog());

        var path = await pictures.FileAsync(
            new NoticeIcon("trophy", AchievementDifficulty.Epic, "https://shared.akamai.steamstatic.com/a.jpg"));

        Assert.NotNull(path);
        Assert.Equal([0x89, 0x50, 0x4E, 0x47], File.ReadAllBytes(path).Take(4));
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_window_shows_the_symbol_when_there_is_no_image(bool throws)
    {
        var clock = new ManualClock { SkipsWaits = false };
        var notifier = new WindowNotifier(
            new Texts(Language.Portuguese), clock, _ => { },
            _ => throws ? Task.FromException<string?>(new IOException("No image.")) : Task.FromResult<string?>(null));
        NoticeWindow? window = null;
        notifier.Shown += shown => window = shown;
        using var close = new CancellationTokenSource();
        var showing = notifier.ShowAsync(
            new Notice(NoticeKind.Earned, "Name", "Sentence", "+1 XP", null, 0)
            {
                Icon = new NoticeIcon("trophy", AchievementDifficulty.Epic, "https://shared.akamai.steamstatic.com/a.jpg"),
                More = "e mais 2",
            },
            close.Token);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        var icon = Assert.Single(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window!).OfType<AchievementIcon>());
        Assert.True(icon.IsEffectivelyVisible);
        Assert.False(icon.ShowsPicture);
        Assert.Equal("trophy", icon.Symbol);
        window!.Close();
        await showing;
    }

    private sealed class Collect(List<Notice> shown) : INotifier
    {
        public Task ShowAsync(Notice notice, CancellationToken close)
        {
            shown.Add(notice);
            return Task.CompletedTask;
        }
    }
}
