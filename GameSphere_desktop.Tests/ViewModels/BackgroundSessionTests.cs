using Avalonia.Headless.XUnit;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.ViewModels;

[Collection(nameof(TestDesk))]
public sealed class BackgroundSessionTests
{
    private static void Queue(TestDesk desk) =>
        desk.Outbox.Record(Guid.NewGuid(), Guid.NewGuid(), desk.Clock.GetUtcNow(), 3, isOpen: false);

    [AvaloniaFact]
    public async Task Unlinking_here_deletes_what_waited()
    {
        using var desk = new TestDesk();
        await desk.StartAsync();
        Queue(desk);
        Assert.Equal(1, desk.Session.Background.PendingCount);

        Assert.Null(await desk.Session.UnlinkAsync());

        Assert.Equal(0, desk.Session.Background.PendingCount);
    }

    [AvaloniaFact]
    public async Task Unlinked_on_the_site_keeps_what_waited_and_holds_it()
    {
        using var desk = new TestDesk(prepare: state => { });
        desk.Server.OnCheck = new ApiException(ApiFailure.Unauthorized);
        Queue(desk);

        await desk.Main.StartAsync();
        await TestDesk.Until(() => !desk.Session.IsLinked);

        Assert.Equal((1, 1), (desk.Session.Background.PendingCount, desk.Session.Background.HeldCount));
    }

    [AvaloniaFact]
    public async Task What_waited_before_a_new_link_is_held()
    {
        using var desk = new TestDesk(isLinked: false);
        await desk.Main.StartAsync();
        Queue(desk);

        await desk.Link.LinkCommand.RunAsync();

        Assert.Equal(1, desk.Session.Background.HeldCount);
    }
}
