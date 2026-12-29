using GameSphere_desktop.Saves;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Tracking;

/// <summary>Saves over 50 MB stay on the PC and only the hours go.</summary>
public sealed class BigSaveTests
{
    [Fact]
    public async Task A_followed_save_that_grows_past_50_MB_is_copied_and_the_hours_still_go()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        await desk.OpenAsync();
        desk.WriteSave("slot.sav", "small");
        await desk.PlayAsync(90);
        await desk.CloseAsync();
        var sent = desk.Uploads.Count;
        Assert.Equal(1, sent);

        await desk.OpenAsync();
        desk.Enlarge("slot.sav");
        await desk.PlayAsync(90);
        await desk.CloseAsync();

        Assert.Equal((sent, SaveFlaw.TooLarge), (desk.Uploads.Count, desk.Game.SaveProblem));
        var copy = Assert.Single(Assert.Single(desk.Copies.Subjects).Copies);
        Assert.StartsWith($"save:{desk.Game.Id:N}:", copy.Copy.Subject);
        Assert.Equal(2, desk.Sessions.Select(request => request.Path).Distinct().Count());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_big_likely_save_is_asked_about_and_never_taken_by_itself(bool hasSmallOne)
    {
        using var desk = await BackgroundDesk.CreateAsync();
        await desk.OpenAsync();
        desk.Enlarge("big.sav");
        // Neither a file with no sign of being a save, nor one that starts as a program.
        desk.Enlarge("world.dat");
        desk.Enlarge("setup.sav");
        using (var file = new FileStream(desk.SavePath("setup.sav"), FileMode.Open, FileAccess.Write))
        {
            file.Write("MZ"u8);
        }

        if (hasSmallOne)
        {
            desk.WriteSave("small.sav", "small");
        }

        await desk.PlayAsync(90);
        await desk.CloseAsync();

        Assert.Empty(desk.Uploads);
        Assert.Empty(desk.Copies.Subjects);
        Assert.Null(desk.Game.SaveChoice);
        string[] expected = hasSmallOne ? ["big.sav", "small.sav"] : ["big.sav"];
        Assert.Equal(expected, Assert.Single(desk.Work.Questions).Candidates.Select(found => Path.GetFileName(found.Path)).Order());
        Assert.NotEmpty(desk.Sessions);

        var answer = await desk.Work.AnswerAsync(desk.Game.Id, new SaveChoice(SaveChoiceKind.File, desk.SavePath("big.sav")));
        await desk.IdleAsync();

        Assert.Equal(GameSphere_desktop.Tracking.SaveAnswer.Kept, answer);
        Assert.Single(Assert.Single(desk.Copies.Subjects).Copies);
        Assert.Empty(desk.Uploads);
    }
}
