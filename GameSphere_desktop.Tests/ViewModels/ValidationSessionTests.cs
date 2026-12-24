using Avalonia.Headless.XUnit;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>What the person does with the games that wait to be validated.</summary>
[Collection(nameof(TestDesk))]
public sealed class ValidationSessionTests
{
    private static async Task<TestDesk> FoundAsync(params string[] titles)
    {
        var desk = new TestDesk();
        desk.Finder.Games.AddRange(titles.Select(title => TestDesk.Game(title, store: GameStore.Folder, asks: true)));
        await desk.ImportAsync();
        return desk;
    }

    [AvaloniaFact]
    public async Task Several_are_confirmed_at_once_with_the_name_put_right()
    {
        using var desk = new TestDesk();
        desk.Library.Known("Split Fiction", 5);
        desk.Finder.Games.AddRange([TestDesk.Game("SplitFiction_v2", store: GameStore.Folder, asks: true),
            TestDesk.Game("Unknown", store: GameStore.Folder, asks: true), TestDesk.Game("Later", store: GameStore.Folder, asks: true)]);
        await desk.ImportAsync();
        Assert.Equal(3, desk.Session.ToValidate.Count);
        Assert.Empty(desk.Library.Handler.Requests);

        await desk.Session.ValidateAsync(
            [new Validation(desk.Kept("SplitFiction_v2").Id, "  Split Fiction "), new Validation(desk.Kept("Unknown").Id, "Unknown")]);

        Assert.Equal(["Split Fiction", "Unknown"], desk.Library.SentTitles(FakeLibrary.Match));
        Assert.Equal(["Split Fiction"], desk.Library.SentTitles(FakeLibrary.Import));
        Assert.Equal(LocalGameStatus.InLibrary, desk.Kept("Split Fiction").Status);
        // The question that already exists.
        Assert.Equal(LocalGameStatus.ToConfirm, desk.Kept("Unknown").Status);
        Assert.Equal("Later", Assert.Single(desk.Session.ToValidate).Title);
    }

    [AvaloniaFact]
    public async Task A_name_with_nothing_to_show_confirms_nothing()
    {
        using var desk = await FoundAsync("One", "Two");

        await Assert.ThrowsAsync<ArgumentException>(() => desk.Session.ValidateAsync(
            [new Validation(desk.Kept("One").Id, "One"), new Validation(desk.Kept("Two").Id, "  ")]));

        Assert.Equal(2, desk.Session.ToValidate.Count);
        Assert.Empty(desk.Library.Handler.Requests);
    }

    [AvaloniaFact]
    public async Task What_is_not_a_game_is_not_asked_again_and_can_come_back()
    {
        using var desk = await FoundAsync("Vortex");
        var id = desk.Kept("Vortex").Id;

        await desk.Session.RejectAsync([id]);
        await desk.Session.SearchAsync();

        Assert.Empty(desk.Session.ToValidate);
        Assert.Equal(LocalGameStatus.Skipped, desk.Kept("Vortex").Status);
        Assert.Equal(LocalGameStatus.Skipped, new LocalState(desk.Data.Folder, desk.Log).Games.Single().Status);

        await desk.Session.AskAgainAsync(id);

        Assert.Equal(LocalGameStatus.ToValidate, desk.Kept("Vortex").Status);
        Assert.Empty(desk.Library.Handler.Requests);
    }

    [AvaloniaFact]
    public async Task Without_a_connection_the_confirmation_is_kept_and_sent_later()
    {
        using var desk = await FoundAsync("Game");
        desk.Library.Known("Game", 5);
        desk.Library.Before = _ => TestDesk.Offline();

        await desk.Session.ValidateAsync([new Validation(desk.Kept("Game").Id, "Game")]);

        var kept = new LocalState(desk.Data.Folder, desk.Log).Games.Single();
        Assert.Equal((LocalGameStatus.Waiting, true), (kept.Status, kept.IsValidated));
    }
}
