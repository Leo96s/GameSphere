using System.Globalization;
using GameSphere_desktop.Tests.Tracking;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>Contract of PR 8B: the upload carries the date of the file on the disk, also after it waited in the queue.</summary>
public sealed class FileDateIndependentTests
{
    [Fact]
    public async Task A_save_sent_after_playing_carries_the_date_of_the_file()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        var written = DateTime.UtcNow.AddMinutes(3);

        await desk.OpenAsync();
        desk.WriteSave("slot.sav", "played");
        File.SetLastWriteTimeUtc(desk.SavePath("slot.sav"), written);
        await desk.CloseAsync();

        Assert.Contains("name=modifiedAt", Assert.Single(desk.Uploads).Body);
        Assert.Contains(written.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture), desk.Uploads[0].Body);
    }

    [Fact]
    public async Task A_save_that_waited_keeps_the_date_of_the_content_that_was_queued()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        var written = DateTime.UtcNow.AddMinutes(3);
        desk.Site = request => request.Method == HttpMethod.Post ? FakeHandler.Error(503, "down") : null;

        await desk.OpenAsync();
        desk.WriteSave("slot.sav", "played");
        File.SetLastWriteTimeUtc(desk.SavePath("slot.sav"), written);
        await desk.CloseAsync();

        var queued = Assert.Single(desk.Outbox.Saves);
        Assert.Equal(written, queued.ModifiedAt!.Value.UtcDateTime, TimeSpan.FromSeconds(1));
    }
}
