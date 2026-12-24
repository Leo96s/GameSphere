using GameSphere_desktop.Saves;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;

namespace GameSphere_desktop.Tests.Tracking;

/// <summary>What the screens read of the work in the background.</summary>
public sealed class ScreenDataTests
{
    [Fact]
    public async Task What_a_session_won_and_the_date_of_its_save_are_kept()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        desk.Site = request => request.Method == HttpMethod.Put ? BackgroundDesk.Sent((1, 100), (2, 50)) : null;
        desk.WriteSave("one.sav", "before");
        await desk.OpenAsync();
        await desk.PlayAsync(65);
        desk.WriteSave("one.sav", "after the game");

        await desk.CloseAsync();

        Assert.Equal((2, 150), (desk.Game.LastSession!.Achievements, desk.Game.LastSession.Xp));
        Assert.NotNull(desk.Game.SaveSentAt);
        Assert.Empty(desk.Work.Pending);
        Assert.Empty(desk.Work.Checking);
    }

    [Fact]
    public async Task A_chosen_save_that_did_not_change_is_noted()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        desk.WriteSave("one.sav", "same");
        Assert.Equal(GameSphere_desktop.Tracking.SaveAnswer.Kept,
            await desk.Work.AnswerAsync(desk.Game.Id, new SaveChoice(SaveChoiceKind.File, desk.SavePath("one.sav"))));
        await desk.IdleAsync();
        await desk.OpenAsync();
        await desk.PlayAsync(65);

        await desk.CloseAsync();

        Assert.True(desk.Game.LastSession!.IsSaveUnchanged);
    }

    [Fact]
    public async Task What_waits_without_connection_is_listed_with_why()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        desk.Site = _ => throw new HttpRequestException("No connection.");
        await desk.OpenAsync();
        await desk.PlayAsync(125);

        await desk.CloseAsync();

        var waiting = Assert.Single(desk.Work.Pending);
        Assert.Equal((2, 0, false), (waiting.Minutes, waiting.Saves, waiting.IsHeld));
        Assert.Equal(ApiFailure.Offline, desk.Work.Failure);
    }
}
