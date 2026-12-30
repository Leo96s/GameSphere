using System.Collections.Concurrent;
using System.Globalization;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tracking;

namespace GameSphere_desktop.Records;

/// <summary>The folders of the person where records are: of Windows, or the home of Linux, whose games have prefixes.</summary>
public sealed record RecordFolders(string? PublicDocuments, string? Roaming, string? Home)
{
    public static RecordFolders Current()
    {
        static string? Of(Environment.SpecialFolder folder) =>
            Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify) is { Length: > 0 } path ? path : null;

        return OperatingSystem.IsWindows()
            ? new(Of(Environment.SpecialFolder.CommonDocuments), Of(Environment.SpecialFolder.ApplicationData), null)
            : new(null, null, Of(Environment.SpecialFolder.UserProfile));
    }
}

/// <summary>What the record of one game of the library says.</summary>
public sealed record GameRecord(Guid Game, int GameId, int SteamAppId, IReadOnlyList<RecordedAchievement> Achievements);

/// <summary>Reads the records of the games of the library that do not come from Steam.</summary>
public sealed class SteamRecords(IPlaces places, Func<IReadOnlyList<string>> chosenFolders, RecordFolders user, IErrorLog log)
{
    // The programs already looked at for each open game, so that the disk is only read for new ones.
    private readonly ConcurrentDictionary<Guid, HashSet<string>> _seen = [];

    /// <summary>Forgets the programs of the games that are no longer open.</summary>
    public void KeepOnly(IReadOnlySet<Guid> open)
    {
        foreach (var game in _seen.Keys.Where(game => !open.Contains(game)))
        {
            _seen.TryRemove(game, out _);
        }
    }

    /// <summary>
    /// Looks for the number next to the programs of an open game that has none yet: a launcher can come first and the program
    /// of the game later.
    /// </summary>
    /// <returns>Null when nothing new was found. What is found is also noted in <paramref name="game"/>, to be kept.</returns>
    public RecordNumber? Note(LocalGame game, IReadOnlyList<RunningProgram> programs)
    {
        if (game.IsProgram || game.Shortcut is not null || game.RecordNumber is not null || !IsRead(game))
        {
            return null;
        }

        var seen = _seen.GetOrAdd(game.Id, _ => new(StringComparer.Ordinal));
        List<string> fresh;
        lock (seen)
        {
            fresh = [.. programs.SelectMany(Paths).Where(seen.Add)];
        }

        if (fresh.Count == 0 || Real(game.Path) is not { } folder || SteamAppIdFile.Read(Path.Combine(folder, "game"), folder, Roots(), log) is not null)
        {
            return null;
        }

        foreach (var program in fresh)
        {
            if (Real(program) is { } path && RealPath.IsInside(path, folder)
                && SteamAppIdFile.Read(path, folder, Roots(), log) is { } number)
            {
                return game.RecordNumber = new RecordNumber(number, path);
            }
        }

        return null;
    }

    /// <summary>The file that gave the number is gone or says another. A folder that is not there says nothing.</summary>
    public bool IsStale(LocalGame game) =>
        game.RecordNumber is { } kept && Directory.Exists(game.Path) && Real(game.Path) is { } folder
        && (!RealPath.IsInside(kept.Program, folder) || SteamAppIdFile.Read(kept.Program, folder, Roots(), log) != kept.AppId);

    // Those installed by Steam have their achievements there. A program added to it is one of the others.
    private static bool IsRead(LocalGame game) =>
        game.Store != GameStore.Minecraft && (game.Store != GameStore.Steam || game.Shortcut is not null);

    public IReadOnlyList<GameRecord> Read(IReadOnlyList<LocalGame> games, CancellationToken cancellationToken)
    {
        var found = new List<GameRecord>();
        foreach (var game in games.Where(game => game is { Status: LocalGameStatus.InLibrary, GameId: not null } && IsRead(game)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            // One game that cannot be read does not stop the others.
            try
            {
                // A number that another game of this PC has would give this one its achievements.
                if (Number(game) is not { } appId || games.Any(other => other.Id != game.Id && other.SteamAppId == appId))
                {
                    continue;
                }

                var achievements = Files(game, appId)
                    .SelectMany(file => RecordFile.Read(file, log) ?? [])
                    .GroupBy(item => item.Name, StringComparer.Ordinal)
                    .Select(same => new RecordedAchievement(same.Key, same.Min(item => item.UnlockedAt)))
                    .OrderBy(item => item.Name, StringComparer.Ordinal)
                    .ToList();
                if (achievements.Count > 0)
                {
                    found.Add(new GameRecord(game.Id, game.GameId!.Value, appId, achievements));
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                log.Write("Records.Game", new IOException(exception.GetType().Name));
            }
        }

        return found;
    }

    private int? Number(LocalGame game)
    {
        var folder = game.IsProgram ? null : Real(game.Path);
        // Of a game that is a folder, any name in it stands for a program there.
        var program = game.Shortcut?.Program ?? (game.IsProgram ? Real(game.Path) : folder is null ? null : Path.Combine(folder, "game"));
        return (program is null ? null : SteamAppIdFile.Read(program, folder, Roots(), log))
            ?? (IsStale(game) ? null : game.RecordNumber?.AppId);
    }

    private IEnumerable<string> Files(LocalGame game, int appId)
    {
        if (user.Home is null)
        {
            return
            [
                .. RecordPlaces.InPublic(Open(user.PublicDocuments), appId),
                .. RecordPlaces.InRoaming(Open(user.Roaming), appId),
            ];
        }

        var drives = new List<string>();
        if (game.Shortcut is { } shortcut)
        {
            SearchPlace[] all = [.. places.Current(), .. chosenFolders().Select(folder => new SearchPlace(folder, PlaceKind.Folder))];
            var number = shortcut.Id.ToString(CultureInfo.InvariantCulture);
            drives.AddRange(new SteamSource(log).SaveRoots(all, CancellationToken.None).Libraries
                .Select(library => library.Folder($"steamapps/compatdata/{number}/pfx/drive_c")?.Path)
                .OfType<string>());
        }

        if (game.Heroic is { } heroic && new HeroicPrefixes(user.Home, log).Of(heroic) is { } prefix)
        {
            drives.Add(Path.Combine(prefix.Folder, "pfx", "drive_c"));
            drives.Add(Path.Combine(prefix.Folder, "drive_c"));
        }

        return drives.SelectMany(drive => RecordPlaces.InDrive(drive, appId, log)).Distinct().ToList();
    }

    private DiskFolder? Open(string? folder) => folder is null ? null : DiskFolder.Open(folder, log);

    private List<string> Roots() => places.Current()
        .Where(place => place.Kind is PlaceKind.Disk or PlaceKind.System)
        .Select(place => Real(place.Root))
        .OfType<string>()
        .ToList();

    // The program, and the Windows ones that Wine was asked to run.
    private static IEnumerable<string> Paths(RunningProgram program) =>
        program.Arguments
            .Where(argument => argument.Length > 3 && argument.StartsWith(@"Z:\", StringComparison.OrdinalIgnoreCase))
            .Select(argument => "/" + argument[3..].Replace('\\', '/'))
            .Prepend(program.Path)
            .OfType<string>();

    private string? Real(string path)
    {
        try
        {
            return RealPath.Of(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            log.Write("Records.Path", new IOException(exception.GetType().Name));
            return null;
        }
    }
}
