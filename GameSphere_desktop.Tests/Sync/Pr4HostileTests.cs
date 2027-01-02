using System.Text.Json;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>Answers and kept files that cannot be trusted.</summary>
public sealed class Pr4HostileTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static GameSphereApi Answering(string json) =>
        new(new FakeHandler(_ => FakeHandler.Json(json)), ServerAddress.Default, () => "gsd_a", new ManualClock());

    [Fact]
    public async Task The_id_of_a_medal_the_app_does_not_know_cannot_reorder_or_break_the_text_shown()
    {
        var json = JsonSerializer.Serialize(
            new[] { new { id = "new\u202e\nmedal", group = "library", value = 1, tier = 0, goals = new[] { 5 } } }, TestJson.Plain);

        IReadOnlyList<SiteMedal> read;
        try
        {
            read = await Answering(json).MedalsAsync(Token);
        }
        catch (ApiException)
        {
            return;
        }

        var id = Assert.Single(read).Id;
        Assert.False(id.Contains('\u202e') || id.Contains('\n'), "The id is shown as the name of the medal.");
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{"version":1,"value":null}""")]
    [InlineData("""{"version":1,"value":{"readAt":"x"}}""")]
    [InlineData("""{"version":1,"value":{"progress":{"level":-1},"games":[],"medals":[],"general":[]}}""")]
    public void A_broken_copy_gives_nothing_and_does_not_throw(string content)
    {
        using var data = new TemporaryData();
        var root = Directory.CreateDirectory(data.Folder.FilePath("library-cache")).FullName;
        File.WriteAllText(Path.Combine(root, "library.json"), content);
        File.WriteAllText(Path.Combine(root, "game-1.json"), content);
        var cache = new LibraryCache(data.Folder, new MemoryLog());

        Assert.Null(cache.Load());
        Assert.Null(cache.LoadGame(1));
    }
}
