using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Tracking;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>Criteria 190 and 195: the date of the file goes with the save, and an unknown measure has a general name.</summary>
public sealed class FileDateTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_upload_takes_the_date_of_the_file_only_when_there_is_one()
    {
        var handler = new FakeHandler(_ => FakeHandler.Json("""{"unlocked":[]}"""));
        var api = new GameSphereApi(handler, ServerAddress.Default, () => "gsd_a", new ManualClock());

        await api.UploadSaveAsync(3, "slot.sav", "data"u8.ToArray(), new DateTimeOffset(2020, 1, 2, 3, 4, 5, TimeSpan.Zero), Token);
        await api.UploadSaveAsync(3, "slot.sav", "data"u8.ToArray(), Token);

        Assert.Contains("name=modifiedAt", handler.Requests[0].Body);
        Assert.Contains("2020-01-02T03:04:05", handler.Requests[0].Body);
        Assert.DoesNotContain("modifiedAt", handler.Requests[1].Body);
    }

    [Theory]
    [InlineData(Language.Portuguese, "Outra medida")]
    [InlineData(Language.English, "Other measure")]
    public void A_measure_that_the_app_does_not_know_has_a_general_name(Language language, string name)
    {
        Assert.Equal(name, Name("brandNew", language));
        Assert.Equal(name, Name("auto:brandNew:things", language));
    }

    // The names are internal to the app.
    private static object? Name(string metric, Language language) => typeof(GameSphereApi).Assembly
        .GetType("GameSphere_desktop.Localization.MetricNames", throwOnError: true)!.GetMethod("Of")!.Invoke(null, [metric, language]);

    [Fact]
    public void The_queue_keeps_the_date_and_still_reads_one_without_it()
    {
        using var data = new TemporaryData();
        var written = new DateTimeOffset(2020, 1, 2, 3, 4, 5, TimeSpan.Zero);
        File.WriteAllText(data.Folder.FilePath("outbox.json"), $$"""
            {"version":1,"sessions":[],"reports":[],"saves":[{"id":"{{Guid.NewGuid()}}","game":"{{Guid.NewGuid()}}",
            "fileName":"old.sav","copy":"old","hash":"a","takenAt":"2020-01-01T00:00:00+00:00"}]}
            """);
        var outbox = new Outbox(data.Folder, new MemoryLog());
        Assert.Null(Assert.Single(outbox.Saves).ModifiedAt);

        outbox.QueueSave(Guid.NewGuid(), "new.sav", "new"u8.ToArray(), written, null, null, modifiedAt: written);

        Assert.Equal([null, written], new Outbox(data.Folder, new MemoryLog()).Saves.Select(save => save.ModifiedAt));
    }
}

/// <summary>The date sent is the one of the moment of the content, not one read later.</summary>
public sealed class FileDateMomentTests
{
    [Fact]
    public async Task A_file_written_again_while_it_is_copied_keeps_the_date_of_what_was_read()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        var written = DateTime.UtcNow.AddMinutes(3);
        desk.Site = request => request.Method == HttpMethod.Post ? FakeHandler.Error(503, "down") : null;
        desk.WriteCopy = (path, content) =>
        {
            File.SetLastWriteTimeUtc(desk.SavePath("slot.sav"), written.AddMinutes(10));
            File.WriteAllBytes(path, content);
        };
        desk.Start();

        await desk.OpenAsync();
        desk.WriteSave("slot.sav", "played");
        File.SetLastWriteTimeUtc(desk.SavePath("slot.sav"), written);
        await desk.CloseAsync();

        Assert.Equal(written, Assert.Single(desk.Outbox.Saves).ModifiedAt!.Value.UtcDateTime, TimeSpan.FromSeconds(1));
    }
}
