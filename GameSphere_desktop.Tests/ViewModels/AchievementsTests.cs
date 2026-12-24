using Avalonia.Headless.XUnit;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>Achievements and medals, with the same sums as the page of the site.</summary>
[Collection(nameof(TestDesk))]
public sealed class AchievementsTests
{
    private static SiteMedal Medal(string id, string group, long value, int tier, params int[] goals) => new(id, group, value, tier, goals);

    internal static void Fill(FakeSite site)
    {
        site.Medals.Clear();
        site.Medals.AddRange(
        [
            Medal("games", "library", 7, 1, 5, 15, 40),
            Medal("finished", "library", 0, 0, 1, 5),
            Medal("hours", "hours", 180, 1, 50, 200, 1000),
            Medal("actionHours", "genres", 30, 0, 100, 200),
            Medal("action", "genres", 7, 1, 3, 8),
            Medal("games100h", "dedication", 1, 1, 1, 5),
            Medal("level", "achievements", 1, 0, 5, 10),
            Medal("brandNew", "brandGroup", 2, 0, 4),
        ]);
        site.General.Clear();
        site.General.Add(new SiteGeneralAchievement(
            "games", 12, 2, 100, 400,
            [new SiteGoal(5, 1, 50), new SiteGoal(10, 2, 50), new SiteGoal(200, 6, 600), new SiteGoal(300, 6, 600)]));
    }

    internal static async Task<TestDesk> StartedAsync(Action<FakeSite>? prepare = null, Texts? texts = null, TemporaryData? data = null)
    {
        var desk = new TestDesk(data, texts);
        Fill(desk.Server.Site);
        prepare?.Invoke(desk.Server.Site);
        await desk.Session.StartAsync();
        await TestDesk.Until(() => !desk.Session.Library.IsReading);
        return desk;
    }

    private static AchievementsViewModel Screen(TestDesk desk, Action? back = null) => new(desk.Session, desk.Texts, back ?? (() => { }));

    [AvaloniaFact]
    public async Task Almost_earned_is_one_of_each_group_with_the_closest_first()
    {
        using var desk = await StartedAsync();
        var screen = Screen(desk);

        // hours 180/200, action 7/8, games100h 1/5 (games 7/15 and level 1 are behind or left out).
        Assert.Equal(["hours", "action", "brandNew"], screen.Closest.Select(row => row.Id));
        Assert.Equal("4 de 8 ganhas.", screen.Summary);
    }

    [AvaloniaTheory]
    [InlineData(Language.Portuguese, "Conta-horas", "Bronze. 180 horas jogadas", "Próxima: prata, com 200", "Ação: horas")]
    [InlineData(Language.English, "Hour counter", "Bronze. 180 hours played", "Next: silver, at 200", "Action hours")]
    public async Task Names_values_and_next_goals_are_those_of_the_site(
        Language language, string name, string line, string next, string genreHours)
    {
        using var desk = await StartedAsync(texts: new Texts(language));
        var screen = Screen(desk);
        var rows = screen.Groups.SelectMany(group => group.Medals).ToDictionary(row => row.Id);

        Assert.Equal((name, line, next), (rows["hours"].Name, rows["hours"].Line, rows["hours"].NextText));
        Assert.Equal(genreHours, rows["actionHours"].Name);
        // A medal that the app does not know yet shows with its id and number.
        Assert.Equal("brandNew", rows["brandNew"].Name);
        Assert.EndsWith(". 2", rows["brandNew"].Line);
        Assert.Equal(["library", "hours", "dedication", "achievements", "genres", "other"], screen.Groups.Select(group => group.Id));
    }

    [AvaloniaFact]
    public async Task A_general_achievement_has_xp_and_each_goal_with_its_difficulty()
    {
        using var desk = await StartedAsync();
        var row = Assert.Single(Screen(desk).General);

        Assert.Equal(("Jogos jogados", "Prata. 12 jogos jogados", "100 / 400 XP"), (row.Name, row.Line, row.Xp));
        Assert.Equal("Próxima meta: 200, a caminho de épico", row.NextText);
        Assert.Equal("Ver as 4 metas", row.DetailsText);
        Assert.Equal(
            [(true, AchievementDifficulty.Easy, "+50 XP"), (true, AchievementDifficulty.Easy, "+50 XP"),
                (false, AchievementDifficulty.Epic, "600 XP"), (false, AchievementDifficulty.Epic, "600 XP")],
            row.Details.Select(goal => (goal.IsEarned, goal.Difficulty!.Value, goal.Xp)));
    }

    [AvaloniaFact]
    public async Task The_group_and_the_state_filter_the_medals_and_count_what_they_show()
    {
        using var desk = await StartedAsync();
        var screen = Screen(desk);
        Assert.Equal(["Todas 8", "Ganhas 4", "Por ganhar 4"], screen.States.Select(state => state.Text));

        screen.SelectedGroup = screen.GroupOptions.Single(group => group.Id == "library");
        Assert.Equal(["Todas 2", "Ganhas 1", "Por ganhar 1"], screen.States.Select(state => state.Text));

        screen.States[2].IsChosen = true;
        Assert.Equal("finished", Assert.Single(Assert.Single(screen.Groups).Medals).Id);

        screen.SelectedGroup = screen.GroupOptions.Single(group => group.Id == "hours");
        Assert.Empty(screen.Groups);
        Assert.True(screen.IsNoneInFilter);
    }

    [AvaloniaFact]
    public async Task With_nothing_earned_it_says_so_and_still_shows_what_there_is_to_earn()
    {
        var backs = 0;
        using var desk = await StartedAsync(site =>
        {
            site.Medals.Clear();
            site.Medals.Add(Medal("games", "library", 0, 0, 5));
        });
        var screen = Screen(desk, () => backs++);

        Assert.True(screen.IsNothingEarned);
        Assert.Single(screen.Groups);
        screen.BackCommand.Execute(null);
        Assert.Equal(1, backs);
    }

    [AvaloniaFact]
    public async Task Loading_failure_and_retry()
    {
        var held = new TaskCompletionSource();
        var desk = new TestDesk();
        using var _ = desk;
        desk.Server.Site.Before = _ => held.Task;
        await desk.Session.StartAsync();
        var screen = Screen(desk);
        Assert.Equal((true, false, false), (screen.IsLoading, screen.IsFailed, screen.HasData));

        held.SetException(new ApiException(ApiFailure.Offline));
        await TestDesk.Until(() => !desk.Session.Library.IsReading);
        Assert.Equal((false, true, false), (screen.IsLoading, screen.IsFailed, screen.HasData));

        desk.Server.Site.Before = _ => Task.CompletedTask;
        await screen.RetryCommand.RunAsync();
        await TestDesk.Until(() => screen.HasData);
        Assert.False(screen.IsFailed);
    }

    [AvaloniaFact]
    public async Task Offline_shows_the_kept_ones_with_their_date()
    {
        using var data = new TemporaryData();
        using (await StartedAsync(data: data))
        {
        }

        using var desk = await StartedAsync(
            site => site.Before = _ => Task.FromException(new ApiException(ApiFailure.Offline)), data: data);
        var screen = Screen(desk);

        Assert.True(screen.HasData);
        Assert.StartsWith("Sem ligação. Estas são as conquistas de ", screen.NoteText);
    }

    [AvaloniaFact]
    public async Task Without_general_achievements_it_says_they_did_not_arrive()
    {
        using var desk = await StartedAsync(site => site.General.Clear());

        Assert.True(Screen(desk).IsGeneralMissing);
    }

    [AvaloniaFact]
    public async Task A_new_reading_keeps_what_was_open_and_the_language_changes_everything()
    {
        using var desk = await StartedAsync();
        var screen = Screen(desk);
        var row = screen.General[0];
        row.IsOpen = true;

        desk.Server.Site.Xp = 200;
        await desk.Session.Library.RefreshAsync();
        desk.Texts.Language = Language.English;

        Assert.Same(row, screen.General[0]);
        Assert.True(row.IsOpen);
        Assert.Equal(("Games played", "See the 4 goals"), (row.Name, row.DetailsText));
        Assert.Equal("Library", screen.GroupOptions[1].Name);
    }
}
