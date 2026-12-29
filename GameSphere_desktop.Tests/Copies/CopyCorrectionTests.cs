using System.Diagnostics;
using System.Reflection;
using GameSphere_desktop.Copies;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Discovery;
using GameSphere_desktop.Tests.Sync;

namespace GameSphere_desktop.Tests.Copies;

/// <summary>The corrections of the review of the copies.</summary>
public sealed class CopyCorrectionTests : IDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);
    private readonly TemporaryData _data = new();
    private readonly MinecraftFiles _files = new();
    private readonly ManualClock _clock = new() { SkipsWaits = false };
    private readonly MemoryLog _log = new();
    private readonly LocalState _state;
    private Action<CopyService> _onChange = _ => { };

    public CopyCorrectionTests()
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

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private CopyService Service()
    {
        var service = new CopyService(
            _data.Folder, _state, _files.Folders, _clock, _log, action => action(), _ => long.MaxValue, _files.At("temporary"));
        service.Changed += () => _onChange(service);
        return service;
    }

    private string World(string name, int size = 600_000)
    {
        var world = _files.World(".minecraft", name, name, seed: 1);
        File.WriteAllBytes(Path.Combine(world, "a.mca"), new byte[size]);
        return world;
    }

    private async Task<CopyEntry> CopyAsync(CopyService service, string world)
    {
        _clock.Advance(TimeSpan.FromMinutes(1));
        var name = Path.GetFileName(world);
        service.Request(new CopyRequest(name, CopyKind.World, Game, name, "Official", world));
        await service.Retry();
        return service.Subjects.Single(subject => subject.Subject == name).Copies[0].Copy;
    }

    private static string PathOf(CopyEntry copy) => Path.Combine(copy.Folder, copy.FileName);

    /// <summary>Runs once, in the thread that is copying, when the copy is under way.</summary>
    private void WhileCopying(Action<CopyService> step)
    {
        _onChange = service =>
        {
            if (service.Progress is { Percent: > 0 })
            {
                _onChange = _ => { };
                step(service);
            }
        };
    }

    [Fact]
    public async Task Saving_over_a_copy_is_refused_also_when_its_folder_is_reached_by_a_link()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Creating links needs a right that the machine may not have.");
        Directory.CreateDirectory(_files.At("real"));
        Directory.CreateSymbolicLink(_files.At("link"), _files.At("real"));
        _state.Settings = _state.Settings with { CopiesFolder = _files.At("link") };
        using var service = Service();
        var copy = await CopyAsync(service, World("Mill", 10));

        var answer = await service.SaveElsewhereAsync(copy.Id, _files.At("real/" + copy.FileName), null, Token);

        Assert.Equal(CopySaveAnswer.Refused, answer);
    }

    [Fact]
    public async Task A_new_request_for_another_file_stops_the_running_copy_and_is_copied_after_it()
    {
        using var service = Service();
        var (old, chosen) = (_files.Write("old.sav", new string('a', 600_000)), _files.Write("new.sav", "new"));
        WhileCopying(running =>
        {
            running.DropSaves(Game);
            running.Request(CopyRequest.OfSave(Game, "Celeste", chosen));
            _ = running.Retry();
        });
        service.Request(CopyRequest.OfSave(Game, "Celeste", old));

        await service.Retry();

        var subject = Assert.Single(service.Subjects);
        Assert.Null(subject.Waiting);
        Assert.EndsWith("/new.sav", Assert.Single(subject.Copies).Copy.From);
    }

    [Fact]
    public async Task Copies_of_one_big_save_never_take_the_only_copy_of_another_of_the_same_game()
    {
        using var service = Service();
        // The same file name in two slots.
        var (first, second) = (_files.Write("slot1/big.sav", "one"), _files.Write("slot2/big.sav", "two"));
        service.Request(CopyRequest.OfSave(Game, "Celeste", first));
        await service.Retry();

        for (var i = 0; i < 4; i++)
        {
            _clock.Advance(TimeSpan.FromMinutes(1));
            service.Request(CopyRequest.OfSave(Game, "Celeste", second));
            await service.Retry();
        }

        Assert.Equal(
            [("slot1/big.sav", 1), ("slot2/big.sav", 3)],
            service.Subjects.Select(subject => (subject.From!, subject.Copies.Count)).Order());
        Assert.True(service.IsOnly(service.Subjects.Single(subject => subject.From == "slot1/big.sav").Copies[0].Copy.Id));
    }

    [Fact]
    public async Task The_copy_stops_when_the_game_opens_even_if_nothing_else_tells()
    {
        using var service = Service();
        var isOpen = false;
        service.InUse = _ => isOpen;
        using var told = new ManualResetEventSlim();
        _onChange = running =>
        {
            if (isOpen)
            {
                told.Set();
                return;
            }

            if (running.Progress is not { Percent: > 0 })
            {
                return;
            }

            isOpen = true;
            var watch = Stopwatch.StartNew();
            while (!told.Wait(TimeSpan.FromMilliseconds(2), Token) && watch.Elapsed < Limit)
            {
                _clock.Advance(TimeSpan.FromSeconds(5));
            }
        };
        var world = World("Mill");
        service.Request(new CopyRequest("Mill", CopyKind.World, Game, "Mill", "Official", world));

        await service.Retry();

        var subject = Assert.Single(service.Subjects);
        Assert.Equal((CopyWait.Cancelled, 0), (subject.Waiting, subject.Copies.Count));
    }

    [Fact]
    public async Task During_a_copy_the_disk_is_not_asked_again_which_files_are_missing()
    {
        using var service = Service();
        var copy = await CopyAsync(service, World("Light", 10));
        var during = new List<bool>();
        bool IsMissing(CopyService running) =>
            running.Subjects.Single(subject => subject.Subject == "Light").Copies[0].IsMissing;
        WhileCopying(running =>
        {
            during.Add(IsMissing(running));
            File.Delete(PathOf(copy));
            during.Add(IsMissing(running));
        });

        await CopyAsync(service, World("Mill"));

        Assert.Equal([false, false], during);
        Assert.True(IsMissing(service));
    }

    [Fact]
    public async Task The_folders_are_read_at_the_start_without_holding_the_others()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "There are no named pipes in folders.");
        using var service = Service();
        Directory.CreateDirectory(service.Folder);
        var pipe = Path.Combine(service.Folder, "slow.zip");
        using (var make = Process.Start("mkfifo", [pipe]))
        {
            await make.WaitForExitAsync(Token);
        }

        var start = service.StartAsync();
        // Opens only when the other end is being read.
        var writer = await Task.Run(() => new FileStream(pipe, FileMode.Open, FileAccess.Write), Token).WaitAsync(Limit, Token);
        try
        {
            Assert.Empty(await Task.Run(() => service.Subjects, Token).WaitAsync(Limit, Token));
        }
        finally
        {
            await writer.DisposeAsync();
        }

        await start.WaitAsync(Limit, Token);
    }

    private sealed class Inline(Action<int> report) : IProgress<int>
    {
        public void Report(int value) => report(value);
    }

    [Fact]
    public async Task Closing_the_app_cancels_the_saving_elsewhere_and_leaves_no_temporary_file()
    {
        var service = Service();
        var copy = await CopyAsync(service, World("Mill"));
        Directory.CreateDirectory(_files.At("out"));
        var closing = (CancellationTokenSource)typeof(CopyService)
            .GetField("_closing", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(service)!;
        using var started = new ManualResetEventSlim();
        var save = service.SaveElsewhereAsync(copy.Id, _files.At("out/c.zip"), new Inline(_ =>
        {
            started.Set();
            SpinWait.SpinUntil(() => closing.IsCancellationRequested, Limit);
        }), Token);
        Assert.True(started.Wait(Limit, Token));

        service.Dispose();

        Assert.Empty(Directory.GetFiles(_files.At("out")));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => save);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_copy_stopped_by_unlinking_or_closing_the_app_waits(bool isClosing)
    {
        var service = Service();
        WhileCopying(running =>
        {
            if (isClosing)
            {
                running.Dispose();
            }
            else
            {
                running.CancelAll();
            }
        });
        var world = World("Mill");
        service.Request(new CopyRequest("Mill", CopyKind.World, Game, "Mill", "Official", world));

        await service.Retry();

        Assert.Equal(CopyWait.Waiting, Assert.Single(service.Subjects).Waiting);
    }

    [Fact]
    public async Task A_missing_copy_is_not_taken_off_while_its_folder_is_not_there()
    {
        using var service = Service();
        var disk = _files.At("disk");
        Directory.CreateDirectory(disk);
        _state.Settings = _state.Settings with { CopiesFolder = disk };
        var copy = await CopyAsync(service, World("Mill", 10));
        Directory.Move(disk, disk + "-unplugged");

        service.RemoveMissing(copy.Id);

        Assert.Single(Assert.Single(service.Subjects).Copies);
    }

    [Fact]
    public void Free_space_on_Windows_is_told_for_any_folder()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The call of Windows.");
        var freeSpace = typeof(CopyService).GetMethod("FreeSpace", BindingFlags.NonPublic | BindingFlags.Static)!
            .CreateDelegate<Func<string, long>>();

        Assert.True(freeSpace(_data.Folder.Path) > 0);
        // The same folder as a network one, when this PC shares its disks.
        var shared = $@"\\localhost\{_data.Folder.Path[0]}${_data.Folder.Path[2..]}";
        if (Directory.Exists(shared))
        {
            Assert.True(freeSpace(shared) > 0);
        }
    }
}
