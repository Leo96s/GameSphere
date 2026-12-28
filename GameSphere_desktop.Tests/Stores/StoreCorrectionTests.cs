using Avalonia.Headless.XUnit;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Stores;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.ViewModels;

namespace GameSphere_desktop.Tests.Stores;

/// <summary>What the review of the Epic hours found.</summary>
[Collection(nameof(TestDesk))]
public sealed class StoreCorrectionTests
{
    private static async Task<TestDesk> LinkedAsync()
    {
        var desk = new TestDesk().With(new FoundGame("Hades", GameStore.Heroic, "/pc/home/games/hades", null, null, false)
        {
            Heroic = new HeroicGame(HeroicRunner.Legendary, "Sugar"),
        });
        desk.Heroic.SignIn(desk.Clock.GetUtcNow().AddDays(30));
        desk.Heroic.Library(("alan", "Alan Wake", false), ("gris", "GRIS", false));
        desk.EpicAnswer = () => FakeHandler.Json(
            """[{"artifactId":"Sugar","totalTime":600},{"artifactId":"alan","totalTime":87000},{"artifactId":"gris","totalTime":14400}]""");
        await desk.ImportAsync();
        await IdleAsync(desk);
        Assert.Equal(EpicLinkResult.Linked, await desk.Session.Stores.LinkEpicAsync());
        await IdleAsync(desk);
        return desk;
    }

    private static Task IdleAsync(TestDesk desk) => TestDesk.Until(() => !desk.Session.Stores.IsReading && !desk.Session.IsSending);

    private static async Task<TestDesk> GamesAsync()
    {
        var desk = await LinkedAsync();
        desk.Main.ShowEpicGames();
        await TestDesk.Until(() => !desk.Main.EpicGames.IsLoading);
        desk.Main.EpicGames.PickAllCommand.Execute(null);
        return desk;
    }

    private static Task Lost(string what, string start) => what.StartsWith(start, StringComparison.Ordinal)
        ? Task.FromException(new ApiException(ApiFailure.Offline))
        : Task.CompletedTask;

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_import_whose_answer_was_lost_still_gets_its_epic_hours(bool isMatched)
    {
        using var desk = await LinkedAsync();
        var hours = desk.Server.Hours;
        // The site accepted it before the answer was lost.
        hours.Before = what =>
        {
            if (what.StartsWith("import ", StringComparison.Ordinal))
            {
                hours.Library["Alan Wake"] = 700;
            }

            return Lost(what, "import ");
        };
        EpicPick[] picks = [new("alan", "Alan Wake", 1450)];
        Assert.Equal(ApiFailure.Offline, (await desk.Session.Stores.BringAsync(picks)).Failure);
        hours.Before = _ => Task.CompletedTask;
        if (isMatched)
        {
            hours.Matches["Alan Wake"] = new MatchedGame(700, null, []);
        }

        var result = await desk.Session.Stores.BringAsync(picks);

        Assert.Null(result.Failure);
        Assert.Equal(1450, hours.Hours[(700, "epic")]);
    }

    [AvaloniaFact]
    public async Task A_game_that_was_already_in_the_library_is_not_paired()
    {
        using var desk = await LinkedAsync();
        var hours = desk.Server.Hours;
        hours.Matches["Alan Wake"] = new MatchedGame(700, null, []);
        hours.Before = what => Lost(what, "match ");
        EpicPick[] picks = [new("alan", "Alan Wake", 1450)];
        await desk.Session.Stores.BringAsync(picks);
        hours.Before = _ => Task.CompletedTask;

        await desk.Session.Stores.BringAsync(picks);

        Assert.DoesNotContain(hours.Hours.Keys, key => key.Game == 700);
    }

    [AvaloniaFact]
    public async Task When_only_the_hours_failed_the_games_are_added_and_the_page_is_left()
    {
        using var desk = await GamesAsync();
        desk.Server.Hours.Before = what => Lost(what, "put ");

        await desk.Main.EpicGames.JoinCommand.RunAsync();

        Assert.Same(desk.Main.Library, desk.Main.Screen);
        Assert.Equal(desk.Texts.With(TextKey.EpicAdded, desk.Texts.Games(2)), desk.Main.Announcer.Text);
    }

    [AvaloniaFact]
    public async Task An_error_is_never_shown_as_an_empty_page()
    {
        using var desk = await GamesAsync();
        desk.Server.Hours.Before = what => Lost(what, "match ");

        await desk.Main.EpicGames.JoinCommand.RunAsync();

        Assert.True(desk.Main.EpicGames.HasError);
        Assert.False(desk.Main.EpicGames.IsEmpty);
    }

    [AvaloniaTheory]
    [InlineData("steam")]
    [InlineData("put ")]
    public async Task A_run_that_could_not_finish_is_tried_again_in_10_minutes(string failing)
    {
        using var desk = await LinkedAsync();
        desk.Clock.Advance(TimeSpan.FromMinutes(11));
        await IdleAsync(desk);
        desk.Heroic.Played(FakeHeroic.Native, ("Sugar", 500));
        desk.EpicAnswer = () => FakeHandler.Json("""[{"artifactId":"Sugar","totalTime":6000}]""");
        desk.Server.Hours.Before = what => Lost(what, failing);
        await desk.Session.Stores.UpdateAsync();
        await IdleAsync(desk);
        var reads = Reads(desk);
        desk.Server.Hours.Before = _ => Task.CompletedTask;

        desk.Clock.Advance(TimeSpan.FromMinutes(10));

        await TestDesk.Until(() => Reads(desk) == reads + 1);
        await IdleAsync(desk);
        desk.Clock.Advance(TimeSpan.FromHours(1));
        await IdleAsync(desk);
        Assert.Equal(reads + 1, Reads(desk));
    }

    [AvaloniaFact]
    public async Task Updating_too_soon_after_a_failure_does_not_say_the_hours_were_read()
    {
        using var desk = await LinkedAsync();
        desk.Clock.Advance(TimeSpan.FromMinutes(11));
        await IdleAsync(desk);
        desk.Server.Hours.Before = what => Lost(what, "steam");
        await desk.Session.Stores.UpdateAsync();
        await IdleAsync(desk);

        await desk.Main.Preferences.UpdateHoursCommand.RunAsync();

        var moment = desk.Texts.MomentInline(
            TimeZoneInfo.ConvertTime(desk.Session.Stores.State.AskedAt!.Value, desk.Clock.LocalTimeZone), desk.Clock.GetLocalNow());
        Assert.Equal(desk.Texts.With(TextKey.HoursTriedRecently, moment), desk.Main.Announcer.Text);
    }

    [Theory]
    [InlineData(Language.Portuguese, "Jogaste {0} sem a app aberta. O total subiu.", "outro PC")]
    [InlineData(Language.English, "You played {0} without the app open. The total went up.", "another PC")]
    public void The_note_is_neutral_and_unlinking_says_about_other_pcs(Language language, string note, string otherPc)
    {
        var texts = new Texts(language);

        Assert.Equal(note, texts[TextKey.HoursCaughtUp]);
        Assert.Contains(otherPc, texts[TextKey.EpicCutBody]);
    }

    private static int Reads(TestDesk desk) => desk.Server.Hours.Asked.Count(what => what == "steam");
}
