using System.Diagnostics;
using System.Text;
using GameSphere_desktop.Startup;
using GameSphere_desktop.Tests.Sync;

namespace GameSphere_desktop.Tests.Startup;

/// <summary>Contract C2, C3 and C5, reading the entries as the desktop reads them.</summary>
public sealed class AutostartIndependentTests : IDisposable
{
    private readonly TemporaryData _data = new();

    public void Dispose() => _data.Dispose();

    private string Folder => _data.Folder.FilePath("autostart");

    private string Entry => Path.Combine(Folder, "GameSphere.desktop");

    public static TheoryData<string> Names => new(
        "plain.AppImage", "with space.AppImage", "do\"uble.AppImage", "sin'gle.AppImage", "100%.AppImage", "%f %U.AppImage",
        "$HOME.AppImage", "$(id).AppImage", "back\\slash.AppImage", "tick`id`.AppImage", "semi;colon&.AppImage",
        "a=b #c.AppImage", "ção (1).AppImage");

    [Theory]
    [MemberData(nameof(Names))]
    public void The_entry_read_by_the_specification_gives_back_the_path(string name)
    {
        var program = "/home/someone/Apps/" + name;

        new LinuxAutostart(Folder, program).TurnOn();

        // The real reader does not find a program with %, so there it is an argument of a fixed one.
        string[] before = name.Contains('%') ? ["/bin/sh", "-c", "exec \"$0\" \"$@\""] : [];
        Assert.Equal([.. before, program, "--background"], Arguments(Value("Exec")));
        Assert.Equal(program, Unescape(Value("TryExec")));
    }

    // The real reader of the desktop, when this PC has it, running a script of the test.
    [Theory]
    [MemberData(nameof(Names))]
    public async Task The_desktop_runs_exactly_that_file_in_the_background(string name)
    {
        Assert.SkipUnless(OperatingSystem.IsLinux() && File.Exists("/usr/bin/gio"), "Needs gio.");
        var folder = Directory.CreateDirectory(_data.Folder.FilePath("apps")).FullName;
        var program = Path.Combine(folder, name);
        var proof = _data.Folder.FilePath("proof");
        File.WriteAllText(program, $"#!/bin/sh\nprintf '%s|%s' \"$0\" \"$*\" > '{proof}'\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        new LinuxAutostart(Folder, program).TurnOn();
        using var gio = Process.Start(new ProcessStartInfo("/usr/bin/gio", ["launch", Entry])
        {
            RedirectStandardError = true,
        })!;
        var error = await gio.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await gio.WaitForExitAsync(TestContext.Current.CancellationToken);
        for (var i = 0; i < 300 && !(File.Exists(proof) && new FileInfo(proof).Length > 0); i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.True(File.Exists(proof), error);
        Assert.Equal($"{program}|--background", await File.ReadAllTextAsync(proof, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("/apps/a\nExec=other")]
    [InlineData("/apps/a\r")]
    [InlineData("/apps/a\tb")]
    public void A_path_that_would_add_lines_is_refused_and_nothing_is_written(string program)
    {
        Assert.Throws<IOException>(() => new LinuxAutostart(Folder, program).TurnOn());
        Assert.False(File.Exists(Entry));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("relative/config")]
    public void A_configuration_that_is_empty_or_relative_is_not_used(string? configured) =>
        Assert.Equal(Path.Combine("/home/someone", ".config", "autostart"), LinuxAutostart.Folder(configured, "/home/someone"));

    [Fact]
    public void A_folder_that_cannot_be_written_is_a_refusal_the_app_handles()
    {
        File.WriteAllText(Folder, "a file where the folder goes");

        var failed = Record.Exception(() => new LinuxAutostart(Folder, "/apps/a").TurnOn());

        Assert.True(failed is IOException or UnauthorizedAccessException, failed?.ToString());
    }

    [Fact]
    public void Turning_off_what_was_removed_outside_is_not_an_error()
    {
        var startup = new LinuxAutostart(Folder, "/apps/a");

        startup.TurnOff();

        Assert.Equal(AutostartState.Off, startup.Read());
    }

    [Fact]
    public void Repairing_keeps_the_path_in_the_group_that_is_read()
    {
        new LinuxAutostart(Folder, "/old/app").TurnOn();
        // Another group added by a tool of the desktop.
        File.AppendAllText(Entry, "\n[X-Extra Group]\nName=Extra\n");

        new LinuxAutostart(Folder, "/new/app").Repair();

        var main = File.ReadAllLines(Entry).TakeWhile(line => !line.StartsWith("[X-", StringComparison.Ordinal)).ToList();
        Assert.Contains("TryExec=/new/app", main);
        Assert.Contains("Exec=\"/new/app\" --background", main);
    }

    [Theory]
    [InlineData(0x02, AutostartState.On)]
    [InlineData(0x06, AutostartState.On)]
    [InlineData(0x03, AutostartState.TurnedOffOutside)]
    [InlineData(0x07, AutostartState.TurnedOffOutside)]
    public void Windows_reads_the_mark_and_repairing_never_takes_it(byte first, AutostartState state)
    {
        var registry = new Registry { Command = "\"C:\\Old\\GameSphere.exe\" --background", Approval = [first, 0, 0, 0] };
        var startup = new WindowsAutostart(registry, @"C:\Apps of 100% $one\GameSphere.exe");

        startup.Repair();

        Assert.Equal(state, startup.Read());
        Assert.NotNull(registry.Approval);
        Assert.Equal(
            state == AutostartState.On
                ? "\"C:\\Apps of 100% $one\\GameSphere.exe\" --background"
                : "\"C:\\Old\\GameSphere.exe\" --background",
            registry.Command);
    }

    private string Value(string key) =>
        Assert.Single(File.ReadAllText(Entry).Split('\n'), line => line.StartsWith(key + "=", StringComparison.Ordinal))[(key.Length + 1)..];

    // The escapes of every string value.
    private static string Unescape(string value)
    {
        var text = new StringBuilder();
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] == '\\')
            {
                Assert.True(++i < value.Length && value[i] == '\\', $"Unexpected escape in {value}");
            }

            text.Append(value[i]);
        }

        return text.ToString();
    }

    // The quoting rules of Exec, strict: a reserved character has to be escaped inside quotes.
    private static List<string> Arguments(string value)
    {
        var line = Unescape(value);
        var arguments = new List<string>();
        var current = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var character = line[i];
            if (character == '"')
            {
                quoted = !quoted;
            }
            else if (quoted && character == '\\')
            {
                Assert.Contains(line[++i], "\"`$\\");
                current.Append(line[i]);
            }
            else if (character == '%')
            {
                Assert.True(++i < line.Length && line[i] == '%', $"A field code in {line}");
                current.Append('%');
            }
            else if (!quoted && character == ' ')
            {
                arguments.Add(current.ToString());
                current.Clear();
            }
            else
            {
                Assert.False(quoted && character is '`' or '$', $"Not escaped in {line}");
                current.Append(character);
            }
        }

        arguments.Add(current.ToString());
        return arguments;
    }

    private sealed class Registry : IRunRegistry
    {
        public string? Command { get; set; }

        public byte[]? Approval { get; set; }

        public void SetCommand(string command) => Command = command;

        public void DeleteCommand() => Command = null;

        public void DeleteApproval() => Approval = null;
    }
}
