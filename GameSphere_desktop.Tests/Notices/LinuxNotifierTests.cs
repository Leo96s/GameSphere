using System.Collections.Concurrent;
using System.Diagnostics;
using GameSphere_desktop.Notices;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.Tracking;
using Tmds.DBus.Protocol;

namespace GameSphere_desktop.Tests.Notices;

/// <summary>Against a false service in a bus of the test, so that nothing is shown to anyone.</summary>
public sealed class LinuxNotifierTests
{
    private static readonly Notice Shown = new(NoticeKind.Earned, "Title", "Body", "+1 XP", null, -1);

    [Fact]
    public async Task It_only_ends_when_the_service_closes_that_notice()
    {
        using var service = await FakeNotifications.StartAsync();
        var clock = new ManualClock { SkipsWaits = false };

        var showing = new LinuxNotifier(service.Address, new MemoryLog(), clock).ShowAsync(Shown, TestContext.Current.CancellationToken);
        await TestWait.Until(() => service.Notified > 0);
        service.Close(FakeNotifications.Id + 1);
        await Task.Delay(100, TestContext.Current.CancellationToken);

        Assert.False(showing.IsCompleted);
        service.Close(FakeNotifications.Id);
        await showing.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Empty(service.Closed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task It_closes_the_notice_that_is_cancelled_or_stays_too_long(bool isCancelled)
    {
        using var service = await FakeNotifications.StartAsync();
        var clock = new ManualClock { SkipsWaits = false };
        using var close = new CancellationTokenSource();

        var showing = new LinuxNotifier(service.Address, new MemoryLog(), clock).ShowAsync(Shown, close.Token);
        await TestWait.Until(() => service.Notified > 0);
        if (isCancelled)
        {
            await close.CancelAsync();
        }
        else
        {
            await TestWait.Until(() => clock.Waits.Count > 0);
            Assert.True(clock.Waits[^1] > TimeSpan.FromSeconds(10));
            clock.Advance(clock.Waits[^1]);
        }

        await showing.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal([FakeNotifications.Id], service.Closed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_notice_goes_with_its_icon_and_also_when_the_icon_fails(bool fails)
    {
        using var service = await FakeNotifications.StartAsync();
        var clock = new ManualClock { SkipsWaits = false };
        using var close = new CancellationTokenSource();
        var notice = Shown with
        {
            Icon = new NoticeIcon("star", GameSphere_desktop.Sync.AchievementDifficulty.Easy, null),
            More = "and 2 more", Context = "3 achievements",
        };
        var notifier = new LinuxNotifier(
            service.Address, new MemoryLog(), clock,
            _ => fails ? Task.FromException<string?>(new InvalidOperationException("No picture.")) : Task.FromResult<string?>("/tmp/a.png"));

        var showing = notifier.ShowAsync(notice, close.Token);
        await TestWait.Until(() => service.Notified > 0);
        await close.CancelAsync();
        await showing.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.Equal((fails ? "" : "/tmp/a.png", "Title", "+1 XP. Body. and 2 more. 3 achievements"), service.Said);
    }

    /// <summary>A private bus with no services to start, and the service of notifications of the test on it.</summary>
    private sealed class FakeNotifications : IPathMethodHandler, IDisposable
    {
        public const uint Id = 7;
        private const string Name = "org.freedesktop.Notifications";
        private readonly TemporaryData _data = new();
        private Process? _daemon;
        private DBusConnection? _bus;
        private int _notified;

        public string Address { get; private set; } = string.Empty;

        public int Notified => Volatile.Read(ref _notified);

        public ConcurrentQueue<uint> Closed { get; } = new();

        /// <summary>The icon, the title and the body of the last notice.</summary>
        public (string Icon, string Title, string Body) Said { get; private set; }

        public string Path => "/org/freedesktop/Notifications";

        public bool HandlesChildPaths => false;

        public static async Task<FakeNotifications> StartAsync()
        {
            if (!OperatingSystem.IsLinux() || !File.Exists("/usr/bin/dbus-daemon"))
            {
                Assert.Skip("There is no D-Bus here.");
            }

            var service = new FakeNotifications();
            var config = service._data.Folder.FilePath("bus.conf");
            File.WriteAllText(config, """
                <busconfig>
                  <type>session</type>
                  <listen>unix:tmpdir=/tmp</listen>
                  <policy context="default">
                    <allow send_destination="*" eavesdrop="true"/>
                    <allow eavesdrop="true"/>
                    <allow own="*"/>
                  </policy>
                </busconfig>
                """);
            service._daemon = Process.Start(new ProcessStartInfo("/usr/bin/dbus-daemon")
            {
                ArgumentList = { "--config-file=" + config, "--nofork", "--print-address" },
                RedirectStandardOutput = true,
            })!;
            service.Address = (await service._daemon.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken))!;
            service._bus = new DBusConnection(service.Address);
            await service._bus.ConnectAsync();
            service._bus.AddMethodHandler(service);
            await service._bus.RequestNameAsync(Name, RequestNameOptions.None);
            return service;
        }

        public void Close(uint id)
        {
            var writer = _bus!.GetMessageWriter();
            writer.WriteSignalHeader(null, Path, Name, "NotificationClosed", "uu");
            writer.WriteUInt32(id);
            writer.WriteUInt32(2);
            _bus.TrySendMessage(writer.CreateMessage());
            writer.Dispose();
        }

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            var member = context.Request.MemberAsString;
            if (member == "CloseNotification")
            {
                Closed.Enqueue(context.Request.GetBodyReader().ReadUInt32());
            }

            if (member == "Notify")
            {
                var reader = context.Request.GetBodyReader();
                reader.ReadString();
                reader.ReadUInt32();
                Said = (reader.ReadString(), reader.ReadString(), reader.ReadString());
            }

            var writer = context.CreateReplyWriter(member switch { "GetCapabilities" => "as", "Notify" => "u", _ => null });
            if (member == "GetCapabilities")
            {
                writer.WriteArray(new[] { "body" });
            }
            else if (member == "Notify")
            {
                writer.WriteUInt32(Id);
            }

            context.Reply(writer.CreateMessage());
            writer.Dispose();
            if (member == "Notify")
            {
                Interlocked.Increment(ref _notified);
            }

            return ValueTask.CompletedTask;
        }

        public void Dispose()
        {
            _bus?.Dispose();
            if (_daemon is not null)
            {
                _daemon.Kill();
                _daemon.WaitForExit();
                _daemon.Dispose();
            }

            _data.Dispose();
        }
    }
}
