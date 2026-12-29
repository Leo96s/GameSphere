using System.ComponentModel;
using System.Runtime.InteropServices;

namespace GameSphere_desktop.Tracking;

/// <summary>
/// What is kept of the arguments of a program. The command line of Minecraft has the access token of the Microsoft account,
/// so of java only its own path and what tells a folder are kept, and no program keeps a token.
/// </summary>
internal static class ProgramArguments
{
    private const string GameDirOption = "--gameDir";
    private const string LibraryPathOption = "-Djava.library.path=";
    private const string TokenOption = "--accessToken";

    /// <param name="path">Where the program is, when it can be told.</param>
    public static bool IsJava(string? path, IReadOnlyList<string> arguments) =>
        IsJavaName(path) || IsJavaName(arguments.Count > 0 ? arguments[0] : null);

    public static IReadOnlyList<string> Kept(bool isJava, IReadOnlyList<string> arguments)
    {
        var kept = new List<string>();
        for (var i = 0; i < arguments.Count; i++)
        {
            var argument = arguments[i];
            // Also inside a longer one, such as a whole command given to a shell.
            if (argument.Contains(TokenOption, StringComparison.Ordinal))
            {
                if (argument == TokenOption)
                {
                    i++;
                }

                continue;
            }

            // The first is the program itself: under Proton or Wine it is the only place with its path of Windows.
            if (!isJava || i == 0)
            {
                kept.Add(argument);
            }
            else if (argument == GameDirOption && i + 1 < arguments.Count && !arguments[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                kept.Add(argument);
                kept.Add(arguments[++i]);
            }
            else if (argument.StartsWith(GameDirOption + "=", StringComparison.Ordinal)
                || argument.StartsWith(LibraryPathOption, StringComparison.Ordinal))
            {
                kept.Add(argument);
            }
        }

        return kept;
    }

    public static string? GameDir(IReadOnlyList<string> arguments)
    {
        for (var i = 0; i < arguments.Count; i++)
        {
            if (arguments[i] == GameDirOption && i + 1 < arguments.Count)
            {
                return arguments[i + 1];
            }

            if (arguments[i].StartsWith(GameDirOption + "=", StringComparison.Ordinal))
            {
                return arguments[i][(GameDirOption.Length + 1)..];
            }
        }

        return null;
    }

    public static IEnumerable<string> LibraryPaths(IReadOnlyList<string> arguments) => arguments
        .Where(argument => argument.StartsWith(LibraryPathOption, StringComparison.Ordinal))
        .SelectMany(argument => argument[LibraryPathOption.Length..].Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));

    private static bool IsJavaName(string? program)
    {
        if (string.IsNullOrEmpty(program))
        {
            return false;
        }

        var name = program[(program.LastIndexOfAny(['/', '\\']) + 1)..];
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^4];
        }

        return name.Equals("java", StringComparison.OrdinalIgnoreCase) || name.Equals("javaw", StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// The command line of a program of Windows, asked with the least access that allows it. Empty when it cannot be seen.
/// </summary>
internal static class WindowsCommandLine
{
    private const uint QueryLimited = 0x1000;
    // ProcessCommandLineInformation: a UNICODE_STRING followed by its characters.
    private const int CommandLineInformation = 60;
    private const int MaxBytes = 128 * 1024;

    public static IReadOnlyList<string> Of(int id)
    {
        var process = OpenProcess(QueryLimited, false, id);
        if (process == IntPtr.Zero)
        {
            return [];
        }

        var buffer = IntPtr.Zero;
        try
        {
            _ = NtQueryInformationProcess(process, CommandLineInformation, IntPtr.Zero, 0, out var needed);
            if (needed <= 0 || needed > MaxBytes)
            {
                return [];
            }

            buffer = Marshal.AllocHGlobal(needed);
            if (NtQueryInformationProcess(process, CommandLineInformation, buffer, needed, out _) < 0)
            {
                return [];
            }

            var text = Marshal.PtrToStructure<UnicodeString>(buffer);
            return text.Buffer == IntPtr.Zero || text.Length == 0 ? [] : Split(Marshal.PtrToStringUni(text.Buffer, text.Length / 2));
        }
        catch (Exception exception) when (exception is ArgumentException or Win32Exception or EntryPointNotFoundException)
        {
            // It is not seen, which is all that happens.
            return [];
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
            CloseHandle(process);
        }
    }

    /// <summary>With the rules of Windows.</summary>
    private static string[] Split(string line)
    {
        var list = CommandLineToArgvW(line, out var count);
        if (list == IntPtr.Zero)
        {
            return [];
        }

        try
        {
            var arguments = new string[count];
            for (var i = 0; i < count; i++)
            {
                arguments[i] = Marshal.PtrToStringUni(Marshal.ReadIntPtr(list, i * IntPtr.Size)) ?? "";
            }

            return arguments;
        }
        finally
        {
            LocalFree(list);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UnicodeString
    {
        public ushort Length;
        public ushort MaximumLength;
        public IntPtr Buffer;
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int id);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(IntPtr process, int information, IntPtr buffer, int length, out int needed);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CommandLineToArgvW(string line, out int count);
}
