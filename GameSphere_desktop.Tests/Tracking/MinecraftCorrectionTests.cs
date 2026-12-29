using System.IO.Compression;
using GameSphere_desktop.Copies;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Tests.Discovery;
using GameSphere_desktop.Tests.ViewModels;

namespace GameSphere_desktop.Tests.Tracking;

/// <summary>The corrections of the review: worlds that change, sessions cut short and saves no longer wanted.</summary>
public sealed class MinecraftCorrectionTests
{
    private static string World(MinecraftDesk desk, string name, long seed = 1) =>
        desk.Files.World(".minecraft", name, name, seed);

    private static void Touch(MinecraftDesk desk, string world) =>
        File.SetLastWriteTimeUtc(Path.Combine(world, "level.dat"), desk.Played);

    /// <summary>A copy of a world left waiting because the folder of the copies is not there.</summary>
    private static async Task<(string World, string Folder)> WaitingCopyAsync(MinecraftDesk desk)
    {
        var mill = World(desk, "Mill");
        var folder = desk.Files.At("disk");
        desk.State.Settings = desk.State.Settings with { CopiesFolder = folder };
        await desk.PlayAsync(() => Touch(desk, mill));
        Assert.Equal(CopyWait.FolderMissing, Assert.Single(desk.Copies.Subjects).Waiting);
        return (mill, folder);
    }

    [Fact]
    public async Task A_waiting_copy_is_never_made_of_another_world_in_the_same_folder()
    {
        using var desk = await MinecraftDesk.CreateAsync();
        var (mill, folder) = await WaitingCopyAsync(desk);
        Directory.Delete(mill, recursive: true);
        World(desk, "Mill", seed: 2);
        Directory.CreateDirectory(folder);

        await desk.Copies.Retry();

        Assert.Empty(desk.Copies.Subjects);
        Assert.Empty(Directory.GetFiles(folder));
    }

    [Fact]
    public async Task While_the_seed_cannot_be_read_the_copy_waits_as_failed()
    {
        using var desk = await MinecraftDesk.CreateAsync();
        var (mill, folder) = await WaitingCopyAsync(desk);
        File.WriteAllText(Path.Combine(mill, "level.dat"), "half written");
        Directory.CreateDirectory(folder);

        await desk.Copies.Retry();

        var subject = Assert.Single(desk.Copies.Subjects);
        Assert.Equal((CopyWait.Failed, 0), (subject.Waiting, subject.Copies.Count));
    }

    [Fact]
    public async Task A_world_whose_level_is_never_read_is_still_copied()
    {
        using var desk = await MinecraftDesk.CreateAsync();
        var mill = World(desk, "Mill");
        File.WriteAllText(Path.Combine(mill, "level.dat"), "not NBT");

        await desk.PlayAsync(() => Touch(desk, mill));

        Assert.Single(Assert.Single(desk.Copies.Subjects).Copies);
    }

    [Fact]
    public void A_big_modded_world_with_a_million_small_tags_is_read()
    {
        using var files = new MinecraftFiles();
        var world = files.World(".minecraft", "big", "other", seed: 1);
        var data = new MemoryStream();
        void Text(string text)
        {
            data.Write([0, (byte)text.Length]);
            data.Write(System.Text.Encoding.ASCII.GetBytes(text));
        }

        void Tag(byte type, string name)
        {
            data.WriteByte(type);
            Text(name);
        }

        Tag(10, "");
        Tag(10, "Data");
        // A modded list and a modded compound, before what is wanted.
        Tag(9, "items");
        data.Write([10, 0x00, 0x0F, 0x42, 0x40]);
        for (var i = 0; i < 1_000_000; i++)
        {
            Tag(1, "c");
            data.Write([1, 0]);
        }

        Tag(10, "registry");
        for (var i = 0; i < 200_000; i++)
        {
            Tag(1, "b");
            data.WriteByte(1);
        }

        data.WriteByte(0);
        Tag(8, "LevelName");
        Text("Modded");
        data.Write([0, 0]);
        var level = Path.Combine(world, "level.dat");
        using (var gzip = new GZipStream(File.Create(level), CompressionMode.Compress))
        {
            gzip.Write(data.GetBuffer().AsSpan(0, (int)data.Length));
        }

        Assert.Equal("Modded", Assert.Single(new MinecraftWorlds(files.Folders, files.Log).Find(TestContext.Current.CancellationToken)).Name);
    }

    /// <summary>The app closes right after the game, before the wait for its files ends.</summary>
    private static async Task<string> CloseTheAppBeforeTheEndAsync(MinecraftDesk desk)
    {
        var mill = World(desk, "Mill");
        await desk.OpenAsync();
        desk.Files.Stats(mill, "me", desk.Played);
        for (var i = 0; i < 18; i++)
        {
            await desk.TickAsync();
        }

        desk.Programs.Running = [];
        for (var i = 0; i < 3; i++)
        {
            await desk.TickAsync();
        }

        desk.Work.Dispose();
        await TestDesk.Until(() => !desk.Work.IsBusy);
        Assert.Empty(desk.Uploads);
        Assert.Empty(desk.Copies.Subjects);
        return mill;
    }

    [Fact]
    public async Task A_session_left_without_its_end_is_finished_on_the_next_start_once()
    {
        using var desk = await MinecraftDesk.CreateAsync();
        await CloseTheAppBeforeTheEndAsync(desk);
        var minutes = desk.Game.LastSession!.Minutes;

        desk.Start();
        await desk.TickAsync();
        await desk.IdleAsync();

        Assert.Single(desk.Uploads);
        Assert.Single(Assert.Single(desk.Copies.Subjects).Copies);
        Assert.Equal(minutes, desk.Game.LastSession!.Minutes);

        desk.Start();
        await desk.TickAsync();
        await desk.IdleAsync();

        Assert.Single(desk.Uploads);
        Assert.Single(Assert.Single(desk.Copies.Subjects).Copies);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Unlinking_or_removing_the_game_forgets_the_session_left(bool isRemoved)
    {
        using var desk = await MinecraftDesk.CreateAsync();
        await CloseTheAppBeforeTheEndAsync(desk);
        if (isRemoved)
        {
            desk.Work.Forget(desk.Game.Id);
        }
        else
        {
            desk.Work.Clear();
        }

        desk.Start();
        await desk.TickAsync();
        await desk.IdleAsync();

        Assert.Empty(desk.Uploads);
        Assert.Empty(desk.Copies.Subjects);
    }

    [Fact]
    public async Task Files_that_never_settle_are_copied_and_the_statistics_wait_for_the_next_start()
    {
        using var desk = await MinecraftDesk.CreateAsync();
        var mill = World(desk, "Mill");
        await desk.OpenAsync();
        desk.Files.Stats(mill, "me", desk.Played);
        desk.Programs.Running = [];
        for (var i = 0; i < 3; i++)
        {
            await desk.TickAsync();
        }

        var written = desk.Played;
        await TestDesk.Until(() =>
        {
            written = written.AddSeconds(1);
            File.SetLastWriteTimeUtc(Path.Combine(mill, "level.dat"), written);
            desk.Clock.Advance(TimeSpan.FromSeconds(1));
            return !desk.Work.IsBusy && desk.Copies.Subjects.Count > 0;
        });
        await desk.IdleAsync();

        Assert.Empty(desk.Uploads);
        Assert.Single(desk.Copies.Subjects);

        desk.Start();
        await desk.TickAsync();
        await desk.IdleAsync();

        Assert.Single(desk.Uploads);
    }

    private static async Task<string> AskAsync(MinecraftDesk desk)
    {
        var mill = World(desk, "Mill");
        await desk.PlayAsync(() =>
        {
            desk.Files.Stats(mill, "a", desk.Played);
            desk.Files.Stats(mill, "b", desk.Played);
        });
        Assert.NotNull(desk.Work.PlayerQuestion);
        return mill;
    }

    [Fact]
    public async Task A_new_world_in_the_same_folder_never_takes_the_old_answer()
    {
        using var desk = await MinecraftDesk.CreateAsync();
        var mill = await AskAsync(desk);
        Directory.Delete(mill, recursive: true);
        desk.Files.Stats(World(desk, "Mill", seed: 2), "a");

        await desk.Work.AnswerPlayerAsync(desk.Game.Id, "a");
        await desk.IdleAsync();

        Assert.Empty(desk.Uploads);
        Assert.Null(desk.Work.PlayerQuestion);
    }

    [Fact]
    public async Task At_the_start_a_question_of_a_deleted_world_goes_and_that_of_an_unplugged_disk_stays()
    {
        using var desk = await MinecraftDesk.CreateAsync();
        var mill = await AskAsync(desk);
        var saves = Path.GetDirectoryName(mill)!;
        Directory.Move(saves, saves + "-unplugged");

        desk.Start();
        await desk.TickAsync();
        Assert.NotNull(desk.Work.PlayerQuestion);

        Directory.Move(saves + "-unplugged", saves);
        Directory.Delete(mill, recursive: true);
        desk.Start();
        await desk.TickAsync();

        Assert.Null(desk.Work.PlayerQuestion);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("other.sav")]
    public async Task A_big_copy_that_waits_is_dropped_when_the_choice_changes(string? other)
    {
        using var desk = await BackgroundDesk.CreateAsync();
        desk.State.Settings = desk.State.Settings with { CopiesFolder = desk.SavePath("unplugged") };
        desk.Enlarge("big.sav");
        await desk.Work.AnswerAsync(desk.Game.Id, new SaveChoice(SaveChoiceKind.File, desk.SavePath("big.sav")));
        await desk.IdleAsync();
        Assert.Single(desk.Copies.Subjects);
        if (other is not null)
        {
            desk.WriteSave(other, "small");
        }

        await desk.Work.AnswerAsync(desk.Game.Id, other is null
            ? new SaveChoice(SaveChoiceKind.None, null)
            : new SaveChoice(SaveChoiceKind.File, desk.SavePath(other)));
        await desk.IdleAsync();

        Assert.Empty(desk.Copies.Subjects);
    }
}
