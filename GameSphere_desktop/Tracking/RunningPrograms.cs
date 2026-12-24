using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace GameSphere_desktop.Tracking;

/// <param name="Arguments">Only on Linux.</param>
public sealed record RunningProgram(int Id, string? Path, IReadOnlyList<string> Arguments);

public interface IRunningPrograms
{
    IReadOnlyList<RunningProgram> Current();
}

/// <summary>
/// The programs open in this PC: only where they are and, on Linux, their arguments. Never their memory, environment or
/// windows. A program that cannot be seen is skipped, without noting it.
/// </summary>
public sealed class SystemPrograms(string procFolder = "/proc") : IRunningPrograms
{
    // PROCESS_QUERY_LIMITED_INFORMATION, the least that tells where a program is.
    private const uint QueryLimited = 0x1000;
    private const int MaxPathLength = 32_767;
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
                programs.Add(new RunningProgram(id, path, arguments));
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
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                if (PathOf(process.Id) is { } path)
                {
                    programs.Add(new RunningProgram(process.Id, path, []));
                }
            }
        }

        return programs;
    }

    private static string? PathOf(int id)
    {
        var handle = OpenProcess(QueryLimited, false, id);
        if (handle == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var path = new char[MaxPathLength];
            var length = path.Length;
            return QueryFullProcessImageName(handle, 0, path, ref length) ? new string(path, 0, length) : null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int id);

    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, [Out] char[] path, ref int length);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
