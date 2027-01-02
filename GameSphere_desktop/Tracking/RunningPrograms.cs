using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace GameSphere_desktop.Tracking;

/// <param name="Arguments">
/// Those of the program, already without anything secret: see <see cref="ProgramArguments.Kept"/>. On Windows only those of
/// java.
/// </param>
public sealed record RunningProgram(int Id, string? Path, IReadOnlyList<string> Arguments)
{
    /// <summary>Where a java program is working. Only on Linux.</summary>
    public string? WorkingFolder { get; init; }
}

public interface IRunningPrograms
{
    IReadOnlyList<RunningProgram> Current();
}

/// <summary>
/// The programs open in this PC: only where they are and their arguments (on Windows, only those of java). Never their
/// memory, environment or windows. A program that cannot be seen is skipped, without noting it.
/// </summary>
public sealed class SystemPrograms(string procFolder = "/proc") : IRunningPrograms
{
    // PROCESS_QUERY_LIMITED_INFORMATION, the least that tells where a program is.
    private const uint QueryLimited = 0x1000;
    private const int MaxPathLength = 32_767;
    private const int UsualPathLength = 512;
    private const int InsufficientBuffer = 122;
    private const string Deleted = " (deleted)";

    public IReadOnlyList<RunningProgram> Current() => OperatingSystem.IsWindows() ? OnWindows() : FromProc();

    private List<RunningProgram> FromProc()
    {
        var programs = new List<RunningProgram>();
        foreach (var folder in Directory.EnumerateDirectories(procFolder))
        {
            if (!int.TryParse(Path.GetFileName(folder), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            {
                continue;
            }

            var arguments = Attempt(() => Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(folder, "cmdline")))
                .Split('\0', StringSplitOptions.RemoveEmptyEntries)) ?? [];
            var path = Attempt(() => new FileInfo(Path.Combine(folder, "exe")).LinkTarget);
            if (path?.EndsWith(Deleted, StringComparison.Ordinal) == true)
            {
                path = path[..^Deleted.Length];
            }

            if (path is not null || arguments.Length > 0)
            {
                // Before anything else sees them, because Minecraft has the token of the account in its arguments.
                var isJava = ProgramArguments.IsJava(path, arguments);
                programs.Add(new RunningProgram(id, path, ProgramArguments.Kept(isJava, arguments))
                {
                    WorkingFolder = isJava ? Attempt(() => new FileInfo(Path.Combine(folder, "cwd")).LinkTarget) : null,
                });
            }
        }

        return programs;
    }

    private static T? Attempt<T>(Func<T?> read)
        where T : class
    {
        try
        {
            return read();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // It ended, or belongs to someone else.
            return null;
        }
    }

    private static List<RunningProgram> OnWindows()
    {
        var programs = new List<RunningProgram>();
        // One for all: nearly every path is short.
        var buffer = new char[UsualPathLength];
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                if (PathOf(process.Id, ref buffer) is { } path)
                {
                    var arguments = ProgramArguments.IsJava(path, [])
                        ? ProgramArguments.Kept(isJava: true, WindowsCommandLine.Of(process.Id))
                        : [];
                    programs.Add(new RunningProgram(process.Id, path, arguments));
                }
            }
        }

        return programs;
    }

    private static string? PathOf(int id, ref char[] buffer)
    {
        var handle = OpenProcess(QueryLimited, false, id);
        if (handle == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var length = buffer.Length;
            if (QueryFullProcessImageName(handle, 0, buffer, ref length))
            {
                return new string(buffer, 0, length);
            }

            if (buffer.Length == MaxPathLength || Marshal.GetLastWin32Error() != InsufficientBuffer)
            {
                return null;
            }

            buffer = new char[MaxPathLength];
            length = buffer.Length;
            return QueryFullProcessImageName(handle, 0, buffer, ref length) ? new string(buffer, 0, length) : null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int id);

    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, [Out] char[] path, ref int length);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
