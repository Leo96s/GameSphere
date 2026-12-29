using System.IO.Compression;
using GameSphere_desktop.Copies;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Discovery;
using GameSphere_desktop.Tests.Sync;

namespace GameSphere_desktop.Tests.Copies;

public sealed class CopyServiceTests : IDisposable
{
    private const long Unit = 1000;
    private readonly TemporaryData _data = new();
    private readonly MinecraftFiles _files = new();
    private readonly ManualClock _clock = new() { SkipsWaits = false };
    private readonly MemoryLog _log = new();
    private readonly LocalState _state;
    private long _free = long.MaxValue;
    private Action _onChange = () => { };

    public CopyServiceTests()
    {
        _state = new LocalState(_data.Folder, _log);
        _state.Merge([new FoundGame(MinecraftSource.Title, GameStore.Minecraft, _files.At(".minecraft"), null, null, false)]);
    }

    public void Dispose()
    {
        _data.Dispose();
        _files.Dispose();
    }

    private Guid Game => _state.Games[0].Id;

    private CopyService Service()
    {
        var service = new CopyService(
            _data.Folder, _state, _files.Folders, _clock, _log, action => action(), _ => _free,
            _files.At("temporary"), bytesPerGb: Unit);
        service.Changed += () => _onChange();
        return service;
    }

    private string World(string name, int size = 10)
    {
        var world = _files.World(".minecraft", name, name, seed: 1);
        Directory.CreateDirectory(Path.Combine(world, "datapacks"));
        var content = new byte[size];
        new Random(size).NextBytes(content);
        File.WriteAllBytes(Path.Combine(world, "region.mca"), content);
        return world;
    }

    private async Task<CopySubject?> CopyAsync(CopyService service, string world)
    {
        _clock.Advance(TimeSpan.FromMinutes(1));
        var name = Path.GetFileName(world);
        service.Request(new CopyRequest(name, CopyKind.World, Game, name, "Official", world));
        await service.Retry();
        return service.Subjects.SingleOrDefault(subject => subject.Subject == name);
    }

    private void Limits(int perItem, int max)
        => _state.Settings = _state.Settings with { CopiesPerItem = perItem, CopiesMaxGb = max };

    private string[] InFolder(CopyService service) =>
        Directory.Exists(service.Folder) ? Directory.GetFiles(service.Folder) : [];

    [Fact]
    public async Task A_copy_has_every_file_and_the_empty_folders_and_only_the_owner_reads_it()
    {
        using var service = Service();
        Limits(3, 100);
        var world = World("Mill");

        var copy = Assert.Single((await CopyAsync(service, world))!.Copies).Copy;

        var path = Path.Combine(copy.Folder, copy.FileName);
        using var zip = ZipFile.OpenRead(path);
        Assert.Equal(["Mill/datapacks/", "Mill/level.dat", "Mill/region.mca"], zip.Entries.Select(entry => entry.FullName).Order(StringComparer.Ordinal));
        Assert.Equal([path], InFolder(service));
        Assert.Equal(new FileInfo(path).Length, service.UsedBytes);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
        }
    }

    [Fact]
    public async Task A_link_in_a_world_or_a_file_that_changes_meanwhile_fails_the_copy()
    {
        using var service = Service();
        Limits(3, 100);
        var changing = World("Changing", 500);
        var isChanged = false;
        _onChange = () =>
        {
            if (!isChanged && service.Progress is { Percent: > 0 })
            {
                isChanged = true;
                File.WriteAllText(Path.Combine(changing, "new.dat"), "appeared");
            }
        };

        Assert.Equal((CopyWait.Failed, 0), ((await CopyAsync(service, changing))!.Waiting, InFolder(service).Length));

        Assert.SkipWhen(OperatingSystem.IsWindows(), "Creating links needs a right that the machine may not have.");
        var linked = World("Linked");
        File.CreateSymbolicLink(Path.Combine(linked, "out"), _files.Write("secret.txt", "private"));
        var subject = (await CopyAsync(service, linked))!;

        Assert.Equal((CopyWait.Failed, 0), (subject.Waiting, subject.Copies.Count));
    }

    [Fact]
    public async Task A_cancelled_copy_waits_and_the_earlier_one_stays()
    {
        using var service = Service();
        Limits(3, 100);
        var world = World("Mill", 500);
        await CopyAsync(service, world);
        _onChange = () =>
        {
            if (service.Progress is { Percent: > 0 })
            {
                service.CancelAll();
            }
        };

        var subject = await CopyAsync(service, world);

        Assert.Equal((CopyWait.Waiting, 1, 1), (subject!.Waiting, subject.Copies.Count, InFolder(service).Length));
        _onChange = () => { };
        await service.Retry();
        Assert.Equal(2, Assert.Single(service.Subjects).Copies.Count);
    }

    [Fact]
    public async Task The_oldest_give_their_place_and_an_only_copy_is_never_deleted()
    {
        using var service = Service();
        Limits(2, 100);
        var (mill, light) = (World("Mill", 1000), World("Light", 1000));
        await CopyAsync(service, mill);
        await CopyAsync(service, mill);
        var two = (await CopyAsync(service, mill))!;
        Assert.Equal(2, two.Copies.Count);

        // Room for two copies only: the older one of the mill goes.
        Limits(3, (int)(service.UsedBytes * 1.1 / Unit) + 1);
        Assert.Single((await CopyAsync(service, light))!.Copies);
        Assert.Equal(2, InFolder(service).Length);

        // No room for a third world, and each of the others has only one.
        var third = (await CopyAsync(service, World("Third", 1000)))!;

        Assert.Equal((CopyWait.NoSpace, 0), (third.Waiting, third.Copies.Count));
        Assert.Equal(2, InFolder(service).Length);
        Assert.All(service.Subjects.Where(subject => subject.Subject != "Third"),
            subject => Assert.True(service.IsOnly(Assert.Single(subject.Copies).Copy.Id)));
    }

    [Fact]
    public async Task Without_room_in_the_disk_or_without_the_folder_it_waits()
    {
        using var service = Service();
        Limits(3, 100);
        var world = World("Mill");
        _free = 500L * 1024 * 1024;
        Assert.Equal(CopyWait.NoSpace, (await CopyAsync(service, world))!.Waiting);

        _free = long.MaxValue;
        _state.Settings = _state.Settings with { CopiesFolder = _files.At("unplugged") };
        Assert.Equal(CopyWait.FolderMissing, (await CopyAsync(service, world))!.Waiting);
        Assert.True(service.IsFolderMissing);

        Directory.CreateDirectory(_files.At("unplugged"));
        await service.Retry();
        Assert.Single(Assert.Single(service.Subjects).Copies);
    }

    [Fact]
    public async Task An_open_game_is_not_copied()
    {
        using var service = Service();
        Limits(3, 100);
        service.InUse = _ => true;

        var subject = await CopyAsync(service, World("Mill"));

        Assert.Equal((CopyWait.Waiting, 0), (subject!.Waiting, subject.Copies.Count));
    }

    [Fact]
    public async Task With_a_bad_index_the_copies_are_found_again_and_leftovers_are_deleted()
    {
        Limits(3, 100);
        using (var first = Service())
        {
            await CopyAsync(first, World("Mill"));
            File.WriteAllText(Path.Combine(first.Folder, "left.gscopy.tmp"), "half");
        }

        File.WriteAllText(_data.Folder.FilePath("copies.json"), "{ bad");
        using var service = Service();
        await service.StartAsync();

        var subject = Assert.Single(service.Subjects);
        Assert.Equal(("Mill", "Mill", CopyKind.World), (subject.Subject, subject.Name, subject.Kind));
        Assert.Single(InFolder(service));
        Assert.True(File.Exists(_data.Folder.FilePath("copies.json.bad")));
    }

    [Fact]
    public async Task A_missing_file_can_be_taken_off_and_a_copy_deleted()
    {
        using var service = Service();
        Limits(3, 100);
        var world = World("Mill");
        await CopyAsync(service, world);
        var copies = (await CopyAsync(service, world))!.Copies;
        File.Delete(Path.Combine(copies[1].Copy.Folder, copies[1].Copy.FileName));

        Assert.True(Assert.Single(service.Subjects).Copies[1].IsMissing);
        Assert.True(service.IsOnly(copies[0].Copy.Id));
        service.RemoveMissing(copies[1].Copy.Id);
        Assert.Single(Assert.Single(service.Subjects).Copies);
        Assert.True(await service.DeleteAsync(copies[0].Copy.Id));

        Assert.Empty(service.Subjects);
        Assert.Empty(InFolder(service));
    }

    [Fact]
    public async Task A_copy_is_saved_elsewhere_but_never_inside_a_world()
    {
        using var service = Service();
        Limits(3, 100);
        var world = World("Mill");
        var copy = Assert.Single((await CopyAsync(service, world))!.Copies).Copy;
        Directory.CreateDirectory(_files.At("out"));
        var token = TestContext.Current.CancellationToken;

        Assert.Equal(CopySaveAnswer.Refused, await service.SaveElsewhereAsync(copy.Id, Path.Combine(world, "data", "..", "c.zip"), null, token));
        Assert.Equal(CopySaveAnswer.Refused, await service.SaveElsewhereAsync(copy.Id, _files.At(".minecraft/c.zip"), null, token));
        Assert.Equal(CopySaveAnswer.Saved, await service.SaveElsewhereAsync(copy.Id, _files.At("out/c.zip"), null, token));

        Assert.Equal(copy.Bytes, new FileInfo(_files.At("out/c.zip")).Length);
        Assert.Equal([_files.At("out/c.zip")], Directory.GetFiles(_files.At("out")));
        Assert.False(File.Exists(_files.At(".minecraft/c.zip")));
    }

    [Fact]
    public void A_folder_for_copies_cannot_be_in_the_game_or_be_temporary()
    {
        using var service = Service();
        var world = World("Mill");
        Directory.CreateDirectory(_files.At("temporary/x"));
        Directory.CreateDirectory(_files.At("fine"));

        Assert.Equal(CopyFolderAnswer.Refused, service.CheckFolder(world));
        Assert.Equal(CopyFolderAnswer.Refused, service.CheckFolder(_files.At(".minecraft")));
        Assert.Equal(CopyFolderAnswer.Refused, service.CheckFolder(_files.At("temporary/x")));
        Assert.Equal(CopyFolderAnswer.Missing, service.CheckFolder(_files.At("none")));
        Assert.Equal(CopyFolderAnswer.Kept, service.CheckFolder(_files.At("fine")));
    }

    [Fact]
    public void An_old_file_of_settings_has_the_usual_limits()
    {
        File.WriteAllText(_data.Folder.FilePath("state.json"),
            """{"version":1,"settings":{"language":"pt","address":"http://localhost:8080","folders":[]},"games":[]}""");

        var settings = new LocalState(_data.Folder, _log).Settings;

        Assert.Equal((null, 3, 10), (settings.CopiesFolder, settings.CopiesPerItem, settings.CopiesMaxGb));
    }
}
