using GameSphere_desktop.Startup;
using GameSphere_desktop.Tests.Sync;

namespace GameSphere_desktop.Tests.Startup;

/// <summary>Contract C2, C3, C5 and F5, in a temporary folder and a false registry.</summary>
public sealed class AutostartTests : IDisposable
{
    private readonly TemporaryData _data = new();

    private string Folder => _data.Folder.FilePath("autostart");

    private string Entry => Path.Combine(Folder, "GameSphere.desktop");

    public void Dispose() => _data.Dispose();

    [Fact]
    public void The_folder_follows_the_configuration_of_the_person()
    {
        var home = Path.GetTempPath();
        var other = Path.Combine(home, "config");

        Assert.Equal(Path.Combine(other, "autostart"), LinuxAutostart.Folder(other, home));
        Assert.Equal(Path.Combine(home, ".config", "autostart"), LinuxAutostart.Folder(null, home));
        Assert.Equal(Path.Combine(home, ".config", "autostart"), LinuxAutostart.Folder("relative", home));
    }

    [Fact]
    public void The_entry_opens_the_package_in_the_background_and_does_nothing_without_it()
    {
        var system = new LinuxAutostart(Folder, "/opt/My Games/Game\"Sphere$.AppImage");
        Assert.Equal(AutostartState.Off, system.Read());

        system.TurnOn();

        var lines = File.ReadAllLines(Entry);
        Assert.Contains("Exec=\"/opt/My Games/Game\\\\\"Sphere\\\\$.AppImage\" --background", lines);
        Assert.Contains("TryExec=/opt/My Games/Game\"Sphere$.AppImage", lines);
        Assert.Equal(AutostartState.On, system.Read());

        system.TurnOff();

        Assert.False(File.Exists(Entry));
    }

    [Theory]
    [InlineData("Hidden=true")]
    [InlineData("X-GNOME-Autostart-enabled=false")]
    public void One_turned_off_in_the_desktop_stays_off_until_the_person_turns_it_on(string line)
    {
        var system = new LinuxAutostart(Folder, "/opt/GameSphere.AppImage");
        system.TurnOn();
        File.AppendAllText(Entry, line + "\n");
        var written = File.ReadAllText(Entry);

        new LinuxAutostart(Folder, "/moved/GameSphere.AppImage").Repair();

        Assert.Equal(written, File.ReadAllText(Entry));
        Assert.Equal(AutostartState.TurnedOffOutside, system.Read());
        system.TurnOn();
        Assert.Equal(AutostartState.On, system.Read());
    }

    [Fact]
    public void A_package_that_moved_is_pointed_at_again_and_the_rest_stays()
    {
        new LinuxAutostart(Folder, "/opt/GameSphere.AppImage").TurnOn();
        File.AppendAllText(Entry, "X-Added=1\n");

        new LinuxAutostart(Folder, "/moved/GameSphere.AppImage").Repair();

        var lines = File.ReadAllLines(Entry);
        Assert.Contains("Exec=\"/moved/GameSphere.AppImage\" --background", lines);
        Assert.Contains("TryExec=/moved/GameSphere.AppImage", lines);
        Assert.Contains("X-Added=1", lines);
        Assert.DoesNotContain(lines, found => found.Contains("/opt/", StringComparison.Ordinal));
    }

    [Fact]
    public void Repairing_never_turns_it_on()
    {
        new LinuxAutostart(Folder, "/opt/GameSphere.AppImage").Repair();
        var registry = new FakeRegistry();
        new WindowsAutostart(registry, @"C:\App\GameSphere.exe").Repair();

        Assert.False(File.Exists(Entry));
        Assert.Null(registry.Command);
    }

    [Fact]
    public void Windows_runs_the_stable_executable_quoted()
    {
        var registry = new FakeRegistry();
        var system = new WindowsAutostart(registry, @"C:\Users\A B\AppData\Local\GameSphereApp\GameSphere.exe");

        system.TurnOn();

        Assert.Equal("\"C:\\Users\\A B\\AppData\\Local\\GameSphereApp\\GameSphere.exe\" --background", registry.Command);
        Assert.Equal(AutostartState.On, system.Read());
        system.TurnOff();
        Assert.Equal(AutostartState.Off, system.Read());
    }

    [Fact]
    public void Off_in_the_task_manager_shows_as_off_and_only_the_person_takes_the_mark()
    {
        var registry = new FakeRegistry { Command = "\"old\" --background", Approval = [3, 0, 0, 0] };
        var system = new WindowsAutostart(registry, "new");

        system.Repair();

        Assert.Equal(AutostartState.TurnedOffOutside, system.Read());
        Assert.Equal("\"old\" --background", registry.Command);
        Assert.NotNull(registry.Approval);

        system.TurnOn();

        Assert.Equal(AutostartState.On, system.Read());
        Assert.Null(registry.Approval);
    }

    [Fact]
    public void An_entry_that_was_deleted_is_only_off()
    {
        var registry = new FakeRegistry { Approval = [3] };

        Assert.Equal(AutostartState.Off, new WindowsAutostart(registry, "app").Read());
    }

    [Fact]
    public void The_registry_keeps_what_was_written_and_the_mark_apart()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The registry of Windows.");
            return;
        }

        // Never the real Run: a key of this test only.
        var root = @"Software\GameSphereTests\" + Guid.NewGuid().ToString("N");
        try
        {
            var registry = new RunRegistry(root);
            var system = new WindowsAutostart(registry, @"C:\App\GameSphere.exe");
            system.TurnOff();
            Assert.Equal(AutostartState.Off, system.Read());

            system.TurnOn();
            using (var mark = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(root + @"\Explorer\StartupApproved\Run"))
            {
                mark.SetValue("GameSphere", new byte[] { 3, 0, 0, 0 }, Microsoft.Win32.RegistryValueKind.Binary);
            }

            Assert.Equal(AutostartState.TurnedOffOutside, system.Read());

            system.TurnOn();

            Assert.Equal(AutostartState.On, system.Read());
            Assert.Null(registry.Approval);
        }
        finally
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false);
        }
    }

    private sealed class FakeRegistry : IRunRegistry
    {
        public string? Command { get; set; }

        public byte[]? Approval { get; set; }

        public void SetCommand(string command) => Command = command;

        public void DeleteCommand() => Command = null;

        public void DeleteApproval() => Approval = null;
    }
}
