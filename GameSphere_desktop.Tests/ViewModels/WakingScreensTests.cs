using Avalonia.Headless.XUnit;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>What the app does and says while the server wakes.</summary>
[Collection(nameof(TestDesk))]
public sealed class WakingScreensTests
{
    // A library that fails as a sleeping server does, until the server answers.
    private static async Task<TestDesk> AsleepAsync(TemporaryData data)
    {
        using (var first = new TestDesk(data))
        {
            first.Server.Site.Games.Add(FakeSite.Game(1));
            await first.Session.StartAsync();
            await TestDesk.Until(() => first.Session.Library.Library is not null);
        }

        var desk = new TestDesk(data, wakes: true);
        desk.Server.Site.Games.Add(FakeSite.Game(1));
        desk.Server.Site.Before = _ =>
        {
            if (desk.ServerStatus != 503)
            {
                return Task.CompletedTask;
            }

            desk.Wake!.Failed();
            return Task.FromException(new ApiException(ApiFailure.Server, status: 503));
        };
        await desk.Main.StartAsync();
        await TestDesk.Until(() => desk.Session.Library is { Failure: not null, IsReading: false });
        return desk;
    }

    [AvaloniaFact]
    public async Task The_kept_library_stays_with_a_calm_note_and_is_read_as_soon_as_the_server_answers()
    {
        using var data = new TemporaryData();
        using var desk = await AsleepAsync(data);
        var library = desk.Main.Library;

        Assert.True(desk.Session.IsWaking);
        Assert.StartsWith("O servidor está a acordar. Esta é a biblioteca de ", library.SiteNote);
        Assert.False(library.IsSiteNoteWarning);
        Assert.False(library.HasNote);
        Assert.NotEmpty(library.Cards);
        // Only the warm-up is waited for: the library has no time of its own.
        Assert.DoesNotContain(TimeSpan.FromMinutes(1), desk.Clock.Waits);

        desk.ServerStatus = 204;
        desk.Clock.Advance(TimeSpan.FromSeconds(5));

        await TestDesk.Until(() => desk.Session.Library.Failure is null);
        Assert.False(library.HasSiteNote);
    }

    [AvaloniaFact]
    public async Task After_two_minutes_it_is_the_usual_note_and_the_usual_pace()
    {
        using var data = new TemporaryData();
        using var desk = await AsleepAsync(data);

        foreach (var seconds in new[] { 5, 5, 10, 10, 30, 30, 30 })
        {
            desk.Clock.Advance(TimeSpan.FromSeconds(seconds));
            var asked = desk.Probes.Requests.Count;
            await TestDesk.Until(() => desk.Probes.Requests.Count >= asked);
        }

        await TestDesk.Until(() => !desk.Session.IsWaking && desk.Clock.Waits.Contains(TimeSpan.FromMinutes(1)));
        Assert.Equal(7, desk.Probes.Requests.Count);
        Assert.Equal("Não conseguimos atualizar a lista. Estás a ver a versão anterior.", desk.Main.Library.SiteNote);
        Assert.True(desk.Main.Library.IsSiteNoteWarning);
    }
}
