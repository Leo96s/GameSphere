using GameSphere_desktop.Discovery;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tracking;

/// <summary>Says which of the games found in this PC are open, from the programs that are running.</summary>
public sealed class GameRecogniser
{
    private const string SteamArgument = "AppId=";

    /// <returns>The <see cref="LocalGame.Id"/> of each open game.</returns>
    public IReadOnlySet<Guid> OpenGames(IReadOnlyList<RunningProgram> programs, IReadOnlyList<LocalGame> games)
    {
        var followed = games.Where(game => game.Status != LocalGameStatus.Skipped).ToList();
        var folders = followed.Where(game => !game.IsProgram)
            .Select(game => new Place(game.Id, Segments(Real(game.Path))))
            .ToList();
        var shortcuts = followed.Where(game => game.IsProgram)
            .Select(game => new Place(game.Id, Segments(Real(game.Path))))
            .ToList();
        var open = new HashSet<Guid>();
        foreach (var program in programs)
        {
            var game = BySteam(program.Arguments, followed)
                ?? (program.Path is { } path ? ByPath(path, folders, shortcuts) : null)
                ?? ByWindowsPath(program.Arguments, folders, shortcuts);
            if (game is { } found)
            {
                open.Add(found);
            }
        }

        return open;
    }

    /// <summary>On Linux, Steam opens each game with <c>reaper SteamLaunch AppId=number</c>.</summary>
    private static Guid? BySteam(IReadOnlyList<string> arguments, List<LocalGame> games)
    {
        var launch = arguments.TakeWhile(argument => argument != "--").SkipWhile(argument => argument != "SteamLaunch");
        var number = launch.FirstOrDefault(argument => argument.StartsWith(SteamArgument, StringComparison.Ordinal));
        return number is not null && int.TryParse(number.AsSpan(SteamArgument.Length), out var appId)
            ? games.FirstOrDefault(game => game.SteamAppId == appId)?.Id
            : null;
    }

    private static Guid? ByPath(string path, List<Place> folders, List<Place> shortcuts)
    {
        var real = Segments(Real(path));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return Recognise(real, folders, shortcuts, comparison);
    }

    /// <summary>A program of Windows under Proton or Wine has its own path in the arguments.</summary>
    private static Guid? ByWindowsPath(IReadOnlyList<string> arguments, List<Place> folders, List<Place> shortcuts)
    {
        foreach (var argument in arguments)
        {
            if (argument.Length < 4 || !char.IsAsciiLetter(argument[0]) || argument[1] != ':' || argument[2] is not ('\\' or '/'))
            {
                continue;
            }

            var rest = argument[3..].Replace('\\', '/');
            var found = argument[0] is 'z' or 'Z'
                ? Recognise(Segments(Real("/" + rest)), folders, shortcuts, StringComparison.OrdinalIgnoreCase)
                : ByEnding(Segments(rest), folders);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    private static Guid? Recognise(string[] program, List<Place> folders, List<Place> shortcuts, StringComparison comparison)
    {
        if (program.Length == 0 || IsNotTheGame(program[^1]))
        {
            return null;
        }

        // A shortcut is only its own program, and never one that runs other things.
        if (!IsShared(program[^1])
            && shortcuts.FirstOrDefault(shortcut => shortcut.Segments.Length == program.Length && Starts(program, shortcut.Segments, comparison)) is { } own)
        {
            return own.Game;
        }

        // The most specific folder.
        return IsLauncher(program[^1])
            ? null
            : folders.Where(folder => folder.Segments.Length > 0 && Starts(program, folder.Segments, comparison))
                .MaxBy(folder => folder.Segments.Length)?.Game;
    }

    /// <summary>With another letter nobody knows the disk, so only a folder that ends like the path, and only one.</summary>
    private static Guid? ByEnding(string[] program, List<Place> folders)
    {
        if (program.Length < 2 || IsNotTheGame(program[^1]) || IsLauncher(program[^1]))
        {
            return null;
        }

        for (var length = program.Length - 1; length > 0; length--)
        {
            var matches = folders.Where(folder => folder.Segments.Length >= length
                && folder.Segments[^length..].SequenceEqual(program[..length], StringComparer.OrdinalIgnoreCase)).ToList();
            if (matches.Count > 0)
            {
                return matches.Count == 1 ? matches[0].Game : null;
            }
        }

        return null;
    }

    private static bool Starts(string[] path, string[] start, StringComparison comparison)
        => start.Length <= path.Length && start.Zip(path).All(pair => pair.First.Equals(pair.Second, comparison));

    private static string[] Segments(string path) => path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);

    private static string Real(string path)
    {
        try
        {
            return RealPath.Of(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return path;
        }
    }

    private static string Name(string file) => Path.GetFileNameWithoutExtension(file).ToLowerInvariant();

    /// <summary>Installers and reports of failures.</summary>
    private static bool IsNotTheGame(string file)
    {
        var name = Name(file);
        return name.StartsWith("unins", StringComparison.Ordinal) || name.StartsWith("setup", StringComparison.Ordinal)
            || name.StartsWith("vcredist", StringComparison.Ordinal) || name == "dxsetup"
            || name.Contains("crashhandler", StringComparison.Ordinal) || name.Contains("crashreport", StringComparison.Ordinal)
            || name.StartsWith("crashpad", StringComparison.Ordinal);
    }

    private static bool IsLauncher(string file)
    {
        var name = Name(file);
        return name.StartsWith("launcher", StringComparison.Ordinal) || name.EndsWith("launcher", StringComparison.Ordinal)
            || name == "epicwebhelper" || name.EndsWith("webhelper", StringComparison.Ordinal);
    }

    private static bool IsShared(string file)
    {
        var name = Name(file);
        return name is "flatpak" or "proton" or "sh" or "bash" or "steam" or "heroic" or "lutris" or "cmd" or "explorer"
            || name.StartsWith("wine", StringComparison.Ordinal) || name.StartsWith("python", StringComparison.Ordinal)
            || name.StartsWith("java", StringComparison.Ordinal);
    }

    private sealed record Place(Guid Game, string[] Segments);
}
