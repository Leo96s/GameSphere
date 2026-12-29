using System.IO.Compression;
using GameSphere_desktop.Copies;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Discovery;
using GameSphere_desktop.Tests.Sync;

namespace GameSphere_desktop.Tests.Copies;

/// <summary>Written from the contract of the copies, D1 to D6: nothing is lost or damaged.</summary>
public sealed class CopyIndependentTests : IDisposable
{
    private const long Unit = 1000;
    private readonly TemporaryData _data = new();
    private readonly MinecraftFiles _files = new();
    private readonly ManualClock _clock = new() { SkipsWaits = false };
    private readonly MemoryLog _log = new();
    private readonly LocalState _state;
    private long _free = long.MaxValue;
    private Action<CopyService> _onChange = _ => { };

    public CopyIndependentTests()
    {
        _state = new LocalState(_data.Folder, _log);
        _state.Merge([new FoundGame(MinecraftSource.Title, GameStore.Minecraft, _files.At(".minecraft"), null, null, false)]);
        Limits(3, 100_000);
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
        service.Changed += () => _onChange(service);
        return service;
    }

    private void Limits(int perItem, int max) =>
        _state.Settings = _state.Settings with { CopiesPerItem = perItem, CopiesMaxGb = max };

    private string World(string name, int size = 10)
    {
        var world = _files.World(".minecraft", name, name, seed: 1);
        var content = new byte[size];
        new Random(size).NextBytes(content);
        File.WriteAllBytes(Path.Combine(world, "a.mca"), content);
        File.WriteAllBytes(Path.Combine(world, "b.mca"), content);
        return world;
    }

    private CopyRequest Of(string world) =>
        new(Path.GetFileName(world), CopyKind.World, Game, Path.GetFileName(world), "Official", world);

    private async Task<CopySubject> CopyAsync(CopyService service, string world, bool advance = true)
    {
        if (advance)
        {
            _clock.Advance(TimeSpan.FromMinutes(1));
        }

        service.Request(Of(world));
        await service.Retry();
        return service.Subjects.Single(subject => subject.Subject == Path.GetFileName(world));
    }

    private static string PathOf(CopyEntry copy) => Path.Combine(copy.Folder, copy.FileName);

    private static string[] Zips(CopyService service) =>
        Directory.Exists(service.Folder) ? Directory.GetFiles(service.Folder) : [];

    // Every file and folder, with content and time.
    private static string[] Picture(string root) =>
    [
        .. Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
            .Select(path => Directory.Exists(path)
                ? Path.GetRelativePath(root, path) + "/"
                : $"{Path.GetRelativePath(root, path)} {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)))} {File.GetLastWriteTimeUtc(path).Ticks}"),
    ];

    [Fact]
    public async Task The_extracted_copy_is_equal_to_the_world()
    {
        using var service = Service();
        var world = World("Aldeia São João 🏡", 400_000);
        Directory.CreateDirectory(Path.Combine(world, "vazia", "mais vazia"));
        Directory.CreateDirectory(Path.Combine(world, ".escondida"));
        File.WriteAllText(Path.Combine(world, ".escondida", "ção ü 名.txt"), "olá");
        File.WriteAllBytes(Path.Combine(world, "nada.dat"), []);
        var before = Picture(_files.At(".minecraft"));

        var copy = Assert.Single((await CopyAsync(service, world)).Copies).Copy;
        var out_ = _files.At("extracted");
        ZipFile.ExtractToDirectory(PathOf(copy), out_);

        static string[] Without(string[] picture) => [.. picture.Select(line => line.EndsWith('/') ? line : line[..line.LastIndexOf(' ')])];
        Assert.Equal(Without(Picture(world)), Without(Picture(Path.Combine(out_, Path.GetFileName(world)))));
        // D1 and D6: the app never writes in the game.
        Assert.Equal(before, Picture(_files.At(".minecraft")));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    public async Task The_extracted_files_keep_their_time(int month)
    {
        using var service = Service();
        var world = World("Mill");
        var written = new DateTime(2026, month, 15, 12, 30, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(Path.Combine(world, "a.mca"), written);

        var copy = Assert.Single((await CopyAsync(service, world)).Copies).Copy;
        ZipFile.ExtractToDirectory(PathOf(copy), _files.At("extracted"));

        var extracted = File.GetLastWriteTimeUtc(_files.At("extracted/Mill/a.mca"));
        Assert.InRange((extracted - written).Duration(), TimeSpan.Zero, TimeSpan.FromSeconds(2));
    }

    [Theory]
    [InlineData("modified")]
    [InlineData("deleted")]
    [InlineData("appeared empty folder")]
    public async Task A_world_that_changes_during_the_copy_gives_no_copy(string how)
    {
        using var service = Service();
        var world = World("Mill", 400_000);
        await CopyAsync(service, world);
        var isDone = false;
        _onChange = found =>
        {
            if (isDone || found.Progress is not { Percent: > 0 })
            {
                return;
            }

            isDone = true;
            if (how == "modified")
            {
                File.AppendAllText(Path.Combine(world, "a.mca"), "x");
            }
            else if (how == "deleted")
            {
                File.Delete(Path.Combine(world, "level.dat"));
            }
            else
            {
                Directory.CreateDirectory(Path.Combine(world, "new"));
            }
        };

        var subject = await CopyAsync(service, world);

        Assert.True(isDone);
        Assert.Equal((CopyWait.Failed, 1, 1), (subject.Waiting, subject.Copies.Count, Zips(service).Length));
    }

    [Fact]
    public async Task A_zip_damaged_before_it_is_read_back_never_counts()
    {
        using var service = Service();
        Limits(1, 100_000);
        var world = World("Mill", 600_000);
        var good = Assert.Single((await CopyAsync(service, world)).Copies).Copy;
        var isDone = false;
        _onChange = found =>
        {
            // Past the half, it is being read back.
            if (isDone || found.Progress is not { Percent: > 55 })
            {
                return;
            }

            isDone = true;
            var temporary = Directory.GetFiles(found.Folder, "*.tmp").Single();
            using var file = new FileStream(temporary, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
            file.Position = file.Length * 3 / 4;
            file.Write(new byte[64]);
        };

        var subject = await CopyAsync(service, world);

        Assert.True(isDone);
        Assert.Equal(CopyWait.Failed, subject.Waiting);
        Assert.Equal(good.Id, Assert.Single(subject.Copies).Copy.Id);
        Assert.Equal([PathOf(good)], Zips(service));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(60)]
    public async Task Cancelled_while_writing_or_reading_back_leaves_only_the_earlier_copy(int at)
    {
        using var service = Service();
        Limits(1, 100_000);
        var world = World("Mill", 600_000);
        var good = Assert.Single((await CopyAsync(service, world)).Copies).Copy;
        _onChange = found =>
        {
            if (found.Progress is { } progress && progress.Percent >= at)
            {
                found.Cancel(Game);
            }
        };

        var subject = await CopyAsync(service, world);

        Assert.Equal((CopyWait.Cancelled, good.Id), (subject.Waiting, Assert.Single(subject.Copies).Copy.Id));
        Assert.Equal([PathOf(good)], Zips(service));
    }

    [Fact]
    public async Task Closing_the_app_in_the_middle_leaves_it_waiting_for_the_next_start()
    {
        var world = World("Mill", 600_000);
        CopyService first = Service();
        _onChange = found =>
        {
            if (found.Progress is { Percent: > 0 })
            {
                found.Dispose();
            }
        };
        _clock.Advance(TimeSpan.FromMinutes(1));
        first.Request(Of(world));
        await first.Retry();
        Assert.Empty(Zips(first));
        _onChange = _ => { };

        using var second = Service();
        Assert.Equal(CopyWait.Waiting, Assert.Single(second.Subjects).Waiting);
        await second.StartAsync();

        var subject = Assert.Single(second.Subjects);
        Assert.Null(subject.Waiting);
        Assert.Single(subject.Copies);
    }

    [Fact]
    public async Task One_byte_short_of_the_size_plus_500_MB_is_no_space_and_nothing_is_deleted()
    {
        using var service = Service();
        Limits(1, 100_000);
        var world = World("Mill", 1000);
        var good = Assert.Single((await CopyAsync(service, world)).Copies).Copy;
        var size = Directory.GetFiles(world).Sum(file => new FileInfo(file).Length);
        _free = size + (500L * 1024 * 1024) - 1;

        var subject = await CopyAsync(service, world);
        Assert.Equal((CopyWait.NoSpace, good.Id), (subject.Waiting, Assert.Single(subject.Copies).Copy.Id));

        _free++;
        await service.Retry();
        Assert.NotEqual(good.Id, Assert.Single(Assert.Single(service.Subjects).Copies).Copy.Id);
    }

    [Fact]
    public async Task Lower_and_higher_limits_keep_the_newest_and_never_the_last_of_a_world()
    {
        using var service = Service();
        Limits(5, 100_000);
        var (mill, light) = (World("Mill", 2000), World("Light", 2000));
        for (var i = 0; i < 4; i++)
        {
            await CopyAsync(service, mill);
        }

        await CopyAsync(service, light);

        Limits(1, 100_000);
        var newest = await CopyAsync(service, mill);
        Assert.Equal(_clock.GetUtcNow(), Assert.Single(newest.Copies).Copy.TakenAt);
        Assert.Equal(2, Zips(service).Length);

        // Room for less than one of each: nothing at all is deleted.
        Limits(3, 1);
        var third = await CopyAsync(service, World("Third", 2000));
        Assert.Equal((CopyWait.NoSpace, 0), (third.Waiting, third.Copies.Count));
        Assert.Equal(2, Zips(service).Length);

        Limits(3, 100_000);
        await service.Retry();
        Assert.Equal(3, Zips(service).Length);
    }

    [Fact]
    public async Task Copies_with_the_same_date_keep_the_new_one_and_the_right_number()
    {
        using var service = Service();
        Limits(2, 100_000);
        var world = World("Mill");
        var ids = new List<Guid>();
        for (var i = 0; i < 4; i++)
        {
            var subject = await CopyAsync(service, world, advance: false);
            var added = subject.Copies.Select(row => row.Copy.Id).Except(ids).ToList();
            ids.AddRange(added);
            Assert.Single(added);
            Assert.Equal(Math.Min(i + 1, 2), subject.Copies.Count);
        }

        Assert.Equal(2, Zips(service).Length);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("""{"version":1,"copies":[""")]
    [InlineData("""{"version":9,"copies":[],"waiting":[]}""")]
    [InlineData("""{"version":1,"copies":[null],"waiting":[]}""")]
    [InlineData("""{"version":1,"copies":[{"id":"00000000-0000-0000-0000-000000000001","subject":"s","kind":"world","game":"00000000-0000-0000-0000-000000000001","name":"n","folder":"FOLDER","fileName":"../victim.txt","bytes":1,"takenAt":"2026-01-01T00:00:00Z"}],"waiting":[]}""")]
    public async Task Any_bad_index_is_set_aside_and_deletes_nothing_outside(string index)
    {
        using (var first = Service())
        {
            await CopyAsync(first, World("Mill"));
        }

        var victim = _data.Folder.FilePath("victim.txt");
        File.WriteAllText(victim, "keep");
        File.WriteAllText(_data.Folder.FilePath("copies.json"),
            index.Replace("FOLDER", _data.Folder.FilePath("copies").Replace("\\", "\\\\")));

        using var service = Service();
        await service.StartAsync();
        var subject = Assert.Single(service.Subjects);
        Assert.Equal("Mill", subject.Name);
        await service.DeleteAsync(Guid.Parse("00000000-0000-0000-0000-000000000001"));

        Assert.True(File.Exists(victim));
        Assert.Single(Zips(service));
    }

    [Fact]
    public async Task A_folder_that_is_missing_keeps_its_entries_and_a_new_folder_keeps_the_old_copies()
    {
        using var service = Service();
        var world = World("Mill");
        var disk = _files.At("disk");
        Directory.CreateDirectory(disk);
        _state.Settings = _state.Settings with { CopiesFolder = disk };
        var copy = Assert.Single((await CopyAsync(service, world)).Copies).Copy;

        Directory.Move(disk, disk + "-unplugged");
        Assert.False(await service.DeleteAsync(copy.Id));
        await service.StartAsync();
        Assert.Single(Assert.Single(service.Subjects).Copies);

        Directory.Move(disk + "-unplugged", disk);
        _state.Settings = _state.Settings with { CopiesFolder = null };
        var both = await CopyAsync(service, world);
        Assert.Equal(2, both.Copies.Count);
        Assert.All(both.Copies, row => Assert.False(row.IsMissing));
    }

    [Fact]
    public async Task Saving_elsewhere_never_goes_over_a_copy_a_world_or_a_game_and_a_cancel_leaves_nothing()
    {
        using var service = Service();
        var (mill, light) = (World("Mill", 600_000), World("Light"));
        var older = Assert.Single((await CopyAsync(service, mill)).Copies).Copy;
        var copy = (await CopyAsync(service, mill)).Copies[0].Copy;
        var game = _files.At("games/Other");
        Directory.CreateDirectory(game);
        _state.Merge([new FoundGame("Other", GameStore.Folder, game, null, null, false)]);
        var token = TestContext.Current.CancellationToken;
        var before = Picture(_files.At(".minecraft"));

        Assert.Equal(CopySaveAnswer.Refused, await service.SaveElsewhereAsync(copy.Id, PathOf(older), null, token));
        Assert.Equal(CopySaveAnswer.Refused, await service.SaveElsewhereAsync(copy.Id, Path.Combine(light, "level.dat"), null, token));
        Assert.Equal(CopySaveAnswer.Refused, await service.SaveElsewhereAsync(copy.Id, Path.Combine(game, "c.zip"), null, token));
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(_files.At("shortcut"), light);
            Assert.Equal(CopySaveAnswer.Refused, await service.SaveElsewhereAsync(copy.Id, _files.At("shortcut/c.zip"), null, token));
        }

        Directory.CreateDirectory(_files.At("out"));
        File.WriteAllText(_files.At("out/mine.zip"), "keep");
        using var stop = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.SaveElsewhereAsync(copy.Id, _files.At("out/mine.zip"), new Stopper(stop), stop.Token));

        Assert.Equal("keep", File.ReadAllText(_files.At("out/mine.zip")));
        Assert.Single(Directory.GetFiles(_files.At("out")));
        Assert.Equal(before, Picture(_files.At(".minecraft")));
        Assert.Empty(Directory.GetFiles(game));
        Assert.Equal(2, Zips(service).Length);
    }

    // Progress<T> would be late; this one stops at the first block.
    private sealed class Stopper(CancellationTokenSource stop) : IProgress<int>
    {
        public void Report(int value) => stop.Cancel();
    }

    [Fact]
    public async Task A_removed_game_stops_its_copy_and_keeps_the_ones_made()
    {
        using var service = Service();
        var world = World("Mill", 600_000);
        await CopyAsync(service, world);
        _onChange = found =>
        {
            if (found.Progress is { Percent: > 0 })
            {
                _onChange = _ => { };
                found.Forget(Game);
            }
        };

        var subject = await CopyAsync(service, world);

        Assert.Null(subject.Waiting);
        Assert.Single(subject.Copies);
        Assert.Single(Zips(service));
    }
}
