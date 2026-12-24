using GameSphere_desktop.Discovery;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.Tracking;
using GameSphere_desktop.Tracking;

namespace GameSphere_desktop.Tests.Saves;

/// <summary>Risks B1 to B4: links, copies of the queue and a queue that cannot be read.</summary>
public sealed class SafetyAcceptanceTests
{
    private const string Private = "private-content-of-another-file";

    private static string Secret(BackgroundDesk desk)
    {
        var path = Path.Combine(desk.Data.Folder.Path, "secret.sav");
        File.WriteAllText(path, Private);
        return path;
    }

    private static void Link(Action create)
    {
        try
        {
            create();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("This system does not allow creating links.");
        }
    }

    private static void AssertNothingPrivateSent(BackgroundDesk desk) =>
        Assert.DoesNotContain(desk.Uploads, upload => upload.Body.Contains(Private));

    private static async Task PlayAsync(BackgroundDesk desk, Action play)
    {
        await desk.OpenAsync();
        play();
        await desk.CloseAsync();
    }

    [Fact]
    public async Task A_chosen_save_replaced_by_a_link_is_not_sent()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        await PlayAsync(desk, () => desk.WriteSave("slot.sav", "progress"));
        var secret = Secret(desk);

        await PlayAsync(desk, () =>
        {
            File.Delete(desk.SavePath("slot.sav"));
            Link(() => File.CreateSymbolicLink(desk.SavePath("slot.sav"), secret));
        });

        Assert.Single(desk.Uploads);
        AssertNothingPrivateSent(desk);
    }

    [Fact]
    public async Task A_folder_of_the_chosen_save_replaced_by_a_link_is_not_followed()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        Directory.CreateDirectory(desk.SavePath("profile"));
        await PlayAsync(desk, () => desk.WriteSave(Path.Combine("profile", "slot.sav"), "progress"));
        var outside = Path.Combine(desk.Data.Folder.Path, "outside");
        Directory.CreateDirectory(outside);

        await PlayAsync(desk, () =>
        {
            Directory.Delete(desk.SavePath("profile"), recursive: true);
            Link(() => Directory.CreateSymbolicLink(desk.SavePath("profile"), outside));
            File.WriteAllText(Path.Combine(outside, "slot.sav"), Private);
        });

        Assert.Single(desk.Uploads);
        AssertNothingPrivateSent(desk);
    }

    [Fact]
    public async Task A_save_folder_replaced_by_a_link_while_the_game_is_open_sends_nothing()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        var folder = desk.SavePath("own");
        Directory.CreateDirectory(folder);
        desk.Folders.Folders[0] = new SaveFolder(folder, true);
        var outside = Path.Combine(desk.Data.Folder.Path, "outside");
        Directory.CreateDirectory(outside);

        await PlayAsync(desk, () =>
        {
            Directory.Delete(folder);
            Link(() => Directory.CreateSymbolicLink(folder, outside));
            File.WriteAllText(Path.Combine(outside, "slot.sav"), Private);
        });

        AssertNothingPrivateSent(desk);
    }

    [Fact]
    public async Task A_link_chosen_by_the_person_is_refused()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        var secret = Secret(desk);
        Link(() => File.CreateSymbolicLink(desk.SavePath("picked.sav"), secret));

        var answer = await desk.Work.AnswerAsync(desk.Game.Id, new SaveChoice(SaveChoiceKind.File, desk.SavePath("picked.sav")));
        await desk.IdleAsync();

        Assert.Equal(SaveAnswer.NotAllowed, answer);
        Assert.Empty(desk.Uploads);
        Assert.Null(desk.Game.SaveChoice);
    }

    [Fact]
    public async Task The_queue_and_its_copies_are_only_for_the_owner_also_after_replacing_a_copy()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows has no Unix modes.");
            return;
        }

        using var desk = await BackgroundDesk.CreateAsync();
        desk.Site = _ => throw new HttpRequestException(HttpRequestError.ConnectionError);
        await PlayAsync(desk, () => desk.WriteSave("slot.sav", "first"));
        await PlayAsync(desk, () => desk.WriteSave("slot.sav", "second one"));

        var copies = desk.Data.Folder.FilePath("saves-pending");
        var copy = Assert.Single(Directory.GetFiles(copies));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(copies));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(copy));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(desk.Data.Folder.FilePath("outbox.json")));
        Assert.NotEqual("slot.sav", Path.GetFileName(copy));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{\"version\":1,\"sessions\":[{\"key\":")]
    [InlineData("{\"version\":1,\"sessions\":null,\"saves\":[],\"reports\":[]}")]
    [InlineData("{\"version\":1,\"sessions\":[null],\"saves\":[],\"reports\":[]}")]
    [InlineData("{\"version\":1,\"sessions\":[],\"saves\":[{\"copy\":\"../kept.txt\",\"fileName\":\"a\",\"hash\":\"b\"}],\"reports\":[]}")]
    [InlineData("{\"version\":1,\"sessions\":[],\"saves\":[{\"copy\":\"..\",\"fileName\":\"a\",\"hash\":\"b\"}],\"reports\":[]}")]
    public void A_broken_queue_is_set_aside_and_touches_nothing_else(string content)
    {
        using var data = new TemporaryData();
        File.WriteAllText(data.Folder.FilePath("kept.txt"), "kept");
        File.WriteAllText(data.Folder.FilePath("outbox.json"), content);

        var outbox = new Outbox(data.Folder, new MemoryLog());
        if (content.Contains("\"copy\":\"..\""))
        {
            // Whatever is made of it, dropping everything must stay inside the folder of the copies.
            outbox.Clear();
        }
        else
        {
            Assert.True(File.Exists(data.Folder.FilePath("outbox.json.bad")));
        }

        Assert.Equal(0, outbox.PendingCount);
        Assert.Equal("kept", File.ReadAllText(data.Folder.FilePath("kept.txt")));
    }
}
