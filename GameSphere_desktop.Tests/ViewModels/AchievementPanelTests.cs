using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.Views;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>The panel of the achievements of a game, and the last ones of all the games.</summary>
[Collection(nameof(TestDesk))]
public sealed class AchievementPanelTests
{
    private static readonly DateTimeOffset Then = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private static SiteAchievement Done(int id, int daysAgo) =>
        new(id, "rl:goals", id, id * 10, AchievementDifficulty.Easy, 50, id * 10, AchievementState.Done, Then.AddDays(-daysAgo), null,
            Position: id, Positions: 40);

    private static SiteAchievement Todo(int id, long progress, long target = 100) =>
        new(id, "rl:saves", id, target, AchievementDifficulty.Medium, 100, progress,
            progress > 0 ? AchievementState.InProgress : AchievementState.Locked, null, null, Position: id, Positions: 40);

    private static SiteAchievement Secret(int id) =>
        new(id, "steam", 1, 1, AchievementDifficulty.Hard, 250, 0, AchievementState.Locked, null,
            new SiteSteamAchievement(null, null, null, 3, true), Position: 1, Positions: 1);

    private static void Many(FakeSite site)
    {
        site.Achievements.Clear();
        // Out of order, so that the order comes from the panel.
        site.Achievements.AddRange(Enumerable.Range(1, 14).Reverse().Select(id => Done(id, id)));
        site.Achievements.Add(Todo(21, 0));
        site.Achievements.Add(Todo(22, 90));
        site.Achievements.Add(Todo(23, 10));
        site.Achievements.Add(Secret(31));
        site.Achievements.Add(Secret(32));
    }

    private static Task<TestDesk> SheetAsync(Action<FakeSite> prepare) => SiteScreens.SceneAsync(
        async desk =>
        {
            desk.Texts.Language = Language.Portuguese;
            desk.Main.Library.OpenCard(desk.Main.Library.Cards.Single(card => card.Title == "Hades"));
            await TestDesk.Until(() => !desk.Session.Library.IsReadingGame);
        },
        prepare);

    private static List<int> Rows(GameSheetViewModel sheet) => [.. sheet.Lines.OfType<AchievementRow>().Select(row => row.Id)];

    private static void Choose(GameSheetViewModel sheet, string filter) => sheet.Filter = sheet.Filters.Single(found => found.Value == filter);

    [AvaloniaFact]
    public async Task Won_by_date_then_the_others_by_how_close_they_are_and_the_secret_ones_in_one_line()
    {
        using var desk = await SheetAsync(Many);
        var sheet = desk.Main.Library.Sheet;

        Assert.Equal([.. Enumerable.Range(1, 12), 22, 23, 21], Rows(sheet));
        Assert.Equal(["14", "3"], sheet.Lines.OfType<AchievementHeading>().Select(heading => heading.Count));
        var hidden = Assert.Single(sheet.Lines.OfType<AchievementHidden>());
        Assert.Contains("2", hidden.Text);
        Assert.IsType<AchievementHidden>(sheet.Lines[^1]);
        Assert.EndsWith("14 de 19 (74%) conquistas obtidas", sheet.Summary);
        Assert.Equal([1, 2, 3, 4, 5], sheet.Latest.Select(row => row.Id));
        Assert.Equal("+9", sheet.More);
    }

    [AvaloniaFact]
    public async Task Twelve_in_each_group_until_all_are_asked_for()
    {
        using var desk = await SheetAsync(Many);
        var sheet = desk.Main.Library.Sheet;
        var show = Assert.Single(sheet.Lines.OfType<AchievementShowAll>());
        Assert.Equal(("Mostrar as 14", 13), (show.Text, show.NextId));

        show.Command.Execute(null);

        Assert.Equal([.. Enumerable.Range(1, 14), 22, 23, 21], Rows(sheet));
        Assert.Empty(sheet.Lines.OfType<AchievementShowAll>());
    }

    [AvaloniaFact]
    public async Task What_does_not_fit_at_the_side_of_a_line_stays_at_its_right_edge()
    {
        var item = new SiteAchievement(
            1, "steam", 1, 1, AchievementDifficulty.Legendary, 1200, 1, AchievementState.Done, Then,
            new SiteSteamAchievement(new SiteText("Sem tocar no chão", "a"), new SiteText("Marca no ar", "b"), null, 1.8, false));
        using var desk = await SheetAsync(site =>
        {
            site.Achievements.Clear();
            site.Achievements.Add(item);
        });
        var row = Assert.Single(desk.Main.Library.Sheet.Lines.OfType<AchievementRow>());
        using var shown = new ShownView(new GameSphere_desktop.Views.AchievementRowView(), row, 900, 200);

        double RightOf(string part)
        {
            var text = shown.Visible<TextBlock>().Single(found => found.Text?.Contains(part, StringComparison.Ordinal) == true);
            return text.TranslatePoint(new Point(text.Bounds.Width, 0), shown.Window)!.Value.X;
        }

        Assert.Equal(RightOf("Desbloqueada"), RightOf("dos jogadores"), 1.0);
    }

    [AvaloniaTheory]
    [InlineData(1, 8, "13%")]
    [InlineData(199, 200, "99%")]
    [InlineData(3, 3, "100%")]
    public async Task The_percentage_is_that_of_the_site_and_is_whole_only_with_all_of_them(int won, int all, string expected)
    {
        using var desk = await SheetAsync(site =>
        {
            site.Achievements.Clear();
            site.Achievements.AddRange(Enumerable.Range(1, all).Select(id => id <= won ? Done(id, id) : Todo(id, 0)));
        });

        Assert.Contains($"({expected})", desk.Main.Library.Sheet.Summary);
    }

    [AvaloniaTheory]
    [InlineData("InProgress", new[] { 22, 23 }, 0)]
    [InlineData("Locked", new[] { 21 }, 1)]
    public async Task Each_filter_shows_its_own(string filter, int[] rows, int hidden)
    {
        using var desk = await SheetAsync(Many);
        var sheet = desk.Main.Library.Sheet;

        Choose(sheet, filter);

        Assert.Equal(rows, Rows(sheet));
        Assert.Equal(hidden, sheet.Lines.OfType<AchievementHidden>().Count());
    }

    [AvaloniaFact]
    public async Task The_button_of_the_latest_shows_the_won_ones()
    {
        using var desk = await SheetAsync(Many);
        var sheet = desk.Main.Library.Sheet;

        sheet.SeeDoneCommand.Execute(null);

        Assert.Equal("Done", sheet.Filter.Value);
        Assert.Equal(Enumerable.Range(1, 12), Rows(sheet));
    }

    [AvaloniaFact]
    public async Task A_row_says_the_name_the_sentence_and_when_and_the_reader_hears_state_and_difficulty()
    {
        using var desk = await SheetAsync(Many);
        var sheet = desk.Main.Library.Sheet;
        var rows = sheet.Lines.OfType<AchievementRow>().ToDictionary(row => row.Id);

        Assert.Equal(("Artilheiro I", "Marca 10 golos", "soccer-ball"), (rows[1].Name, rows[1].Task, rows[1].Symbol));
        Assert.StartsWith("Desbloqueada a ", rows[1].EarnedText);
        Assert.Contains(" às ", rows[1].EarnedText);
        Assert.Equal("90 / 100", rows[22].Progress);
        Assert.Null(rows[21].Progress);
        Assert.Contains("Por obter", rows[21].Description);
        Assert.Contains("Média", rows[21].Description);
        Assert.Contains("Desbloqueada", rows[1].Description);

        desk.Texts.Language = Language.English;
        Assert.Equal("Score 10 goals", sheet.Lines.OfType<AchievementRow>().First().Task);
    }

    private static SiteRecentAchievement Recent(int id, string game) => new(id, game, Done(id, id));

    [AvaloniaFact]
    public async Task The_last_ones_of_all_the_games_are_read_and_kept_for_without_a_connection()
    {
        using var data = new TemporaryData();
        using (await AchievementsTests.StartedAsync(site => site.Recent.AddRange([Recent(1, "Hades"), Recent(2, "Celeste")]), data: data))
        {
        }

        using var desk = await AchievementsTests.StartedAsync(
            site => site.Before = _ => Task.FromException(new ApiException(ApiFailure.Offline)), data: data);
        var screen = new AchievementsViewModel(desk.Session, desk.Texts, () => { });

        Assert.Equal([("Artilheiro I", "Hades"), ("Artilheiro II", "Celeste")], screen.Recent.Select(row => (row.Name, row.GameTitle!)));
        Assert.False(screen.IsNoRecent);
        Assert.False(screen.IsRecentMissing);
    }

    [AvaloniaFact]
    public async Task With_none_it_says_so()
    {
        using var desk = await AchievementsTests.StartedAsync();
        var screen = new AchievementsViewModel(desk.Session, desk.Texts, () => { });

        Assert.Empty(screen.Recent);
        Assert.True(screen.IsNoRecent);
        Assert.False(screen.IsRecentMissing);
    }

    [AvaloniaFact]
    public async Task When_only_they_fail_the_medals_still_show_and_it_says_so()
    {
        using var desk = await AchievementsTests.StartedAsync(site => site.Before = what => what == "recent"
            ? Task.FromException(new ApiException(ApiFailure.Server))
            : Task.CompletedTask);
        var screen = new AchievementsViewModel(desk.Session, desk.Texts, () => { });

        Assert.True(screen.HasData);
        Assert.NotEmpty(screen.Groups);
        Assert.True(screen.IsRecentMissing);
        Assert.False(screen.IsNoRecent);
    }

    [Fact]
    public void A_cache_of_before_has_no_positions_and_no_last_ones()
    {
        const string Kept = """
            {"version":1,"value":{"readAt":"2026-12-01T00:00:00Z","account":null,
             "progress":{"xp":0,"level":0,"xpInLevel":0,"xpForNextLevel":1,"completed":0},"games":[],"medals":[],"general":[]}}
            """;
        const string Old = """
            {"id":1,"metric":"rl:goals","tier":3,"target":100,"difficulty":"easy","xp":50,"progress":100,"state":"done",
             "earnedAt":null,"steam":null}
            """;
        using var data = new TemporaryData();
        Directory.CreateDirectory(data.Folder.FilePath("library-cache"));
        File.WriteAllText(Path.Combine(data.Folder.FilePath("library-cache"), "library.json"), Kept);

        var library = new LibraryCache(data.Folder, new MemoryLog()).Load();
        var achievement = JsonSerializer.Deserialize<SiteAchievement>(Old, JsonSerializerOptions.Web)!;

        Assert.NotNull(library);
        Assert.Null(library.Recent);
        Assert.Equal((0, 0), (achievement.Position, achievement.Positions));
        Assert.Equal("Artilheiro", AchievementLooks.Of(
            new Texts(Language.Portuguese), achievement.Metric, achievement.Target, achievement.Position, achievement.Positions).Name);
    }

    [Fact]
    public async Task The_last_ones_are_asked_to_the_site()
    {
        const string Answer = """
            [{"gameId":7,"gameTitle":"Hades","achievement":{"id":1,"metric":"rl:goals","tier":1,"target":1,"difficulty":"easy","xp":50,
              "progress":1,"state":"done","earnedAt":"2026-12-01T00:00:00Z","position":2,"positions":5,"steam":null,"source":null}}]
            """;
        var handler = new FakeHandler(_ => FakeHandler.Json(Answer));
        var api = new GameSphereApi(handler, ServerAddress.Default, () => "gsd_a", new ManualClock());

        var found = Assert.Single(await api.RecentAchievementsAsync(TestContext.Current.CancellationToken));

        Assert.Equal("/api/library/achievements/recent", Assert.Single(handler.Requests).Uri.PathAndQuery);
        Assert.Equal((7, "Hades", 2, 5), (found.GameId, found.GameTitle, found.Achievement.Position, found.Achievement.Positions));
    }
}
