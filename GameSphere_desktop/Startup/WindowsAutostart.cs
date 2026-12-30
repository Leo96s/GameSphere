using System.Runtime.Versioning;
using System.Security;
using Microsoft.Win32;

namespace GameSphere_desktop.Startup;

/// <summary>The values of the person in the registry that start programs.</summary>
public interface IRunRegistry
{
    /// <summary>The command in <c>Run</c>, or null.</summary>
    string? Command { get; }

    /// <summary>What Windows keeps apart, in <c>StartupApproved\Run</c>, when it is turned off in the Task Manager.</summary>
    byte[]? Approval { get; }

    void SetCommand(string command);

    void DeleteCommand();

    void DeleteApproval();
}

/// <param name="program">The executable in the root of the installation, which stays when the version changes.</param>
public sealed class WindowsAutostart(IRunRegistry registry, string program) : IAutostart
{
    private string Command => $"\"{program}\" --background";

    public AutostartState Read() => registry.Command is null ? AutostartState.Off
        // The first byte is even while enabled and odd while disabled.
        : registry.Approval is [var first, ..] && (first & 1) == 1 ? AutostartState.TurnedOffOutside
        : AutostartState.On;

    public void TurnOn()
    {
        registry.SetCommand(Command);
        registry.DeleteApproval();
    }

    public void TurnOff() => registry.DeleteCommand();

    public void Repair()
    {
        if (Read() == AutostartState.On && registry.Command != Command)
        {
            registry.SetCommand(Command);
        }
    }
}

/// <param name="root">Where <c>Run</c> is, under the person's key. Another one only in tests.</param>
[SupportedOSPlatform("windows")]
public sealed class RunRegistry(string root = @"Software\Microsoft\Windows\CurrentVersion") : IRunRegistry
{
    private const string Name = "GameSphere";

    private string Run => root + @"\Run";

    private string Approved => root + @"\Explorer\StartupApproved\Run";

    public string? Command => Value(Run) as string;

    public byte[]? Approval => Value(Approved) as byte[];

    public void SetCommand(string command) => Allowed(() =>
    {
        using var key = Registry.CurrentUser.CreateSubKey(Run);
        key.SetValue(Name, command, RegistryValueKind.String);
    });

    public void DeleteCommand() => Delete(Run);

    public void DeleteApproval() => Delete(Approved);

    private static object? Value(string path)
    {
        object? value = null;
        Allowed(() =>
        {
            using var key = Registry.CurrentUser.OpenSubKey(path);
            value = key?.GetValue(Name);
        });
        return value;
    }

    private static void Delete(string path) => Allowed(() =>
    {
        using var key = Registry.CurrentUser.OpenSubKey(path, writable: true);
        key?.DeleteValue(Name, throwOnMissingValue: false);
    });

    // As the other refusals of the system.
    private static void Allowed(Action action)
    {
        try
        {
            action();
        }
        catch (SecurityException exception)
        {
            throw new UnauthorizedAccessException(exception.Message, exception);
        }
    }
}
