using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Storage;

namespace GameSphere_desktop.Stores;

public enum HeroicSessionState
{
    Found,
    Missing,
    Expired,
}

/// <summary>What Epic asks for. Kept only while it is used. Its text form leaves the values out.</summary>
public sealed class HeroicLogin(string accountId, string token)
{
    public string AccountId { get; } = accountId;

    public string Token { get; } = token;

    public override string ToString() => nameof(HeroicLogin);
}

/// <param name="Login">Only with <see cref="HeroicSessionState.Found"/>.</param>
public sealed record HeroicSessionRead(HeroicSessionState State, HeroicLogin? Login = null);

/// <param name="All">The minutes that Heroic counted in this PC, by app name.</param>
/// <param name="NotSentToEpic">The ones of a Heroic known not to send its time to Epic, which can be added to the Epic total.</param>
public sealed record HeroicTimes(IReadOnlyDictionary<string, int> All, IReadOnlyDictionary<string, int> NotSentToEpic);

/// <summary>What the list of Epic games of Heroic says, by app name.</summary>
/// <param name="Titles">The names of the games.</param>
/// <param name="Extras">What is extra content, and not a game.</param>
public sealed record EpicNames(IReadOnlyDictionary<string, string> Titles, IReadOnlySet<string> Extras);

/// <summary>Reads what Heroic keeps in this PC. Nothing there is ever changed, and nothing of it is kept.</summary>
/// <param name="home">The home folder of the person.</param>
public sealed partial class HeroicSession(string home, TimeProvider clock, IErrorLog log)
{
    private const string SessionFile = "legendaryConfig/legendary/user.json";
    private const int MaxTokenLength = 8 * 1024;
    private const int MaxLogStart = 64 * 1024;
    // From the first one that sends the time to Epic.
    private const int SendsTime = 3;

    // In the order of HeroicSource.Installs.
    private static readonly string[] Logs =
    [
        ".local/state/Heroic/logs/heroic.log",
        ".var/app/com.heroicgameslauncher.hgl/.local/state/Heroic/logs/heroic.log",
    ];

    /// <summary>There is a session file. It is not opened.</summary>
    public bool Exists() => Installs().Any(found => found.Folder.File(SessionFile) is not null);

    /// <summary>The Epic account, also with an expired session: only the number is used, on this PC.</summary>
    public string? AccountId() => Installs().Select(found => ReadSession(found.Folder)).OfType<(HeroicLogin Login, DateTimeOffset Until)>()
        .OrderByDescending(session => session.Until).Select(session => session.Login.AccountId).FirstOrDefault();

    /// <summary>The session that lasts the longest, of all the installs.</summary>
    public HeroicSessionRead Read()
    {
        var sessions = Installs().Select(found => ReadSession(found.Folder)).OfType<(HeroicLogin Login, DateTimeOffset Until)>().ToList();
        if (sessions.Count == 0)
        {
            return new HeroicSessionRead(HeroicSessionState.Missing);
        }

        var (login, until) = sessions.MaxBy(session => session.Until);
        return until > clock.GetUtcNow()
            ? new HeroicSessionRead(HeroicSessionState.Found, login)
            : new HeroicSessionRead(HeroicSessionState.Expired);
    }

    /// <summary>Two installs can have copies of the same time, so the most of each game counts, and they are not added.</summary>
    public HeroicTimes Times()
    {
        var all = new Dictionary<string, int>(StringComparer.Ordinal);
        var notSent = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (folder, logFile) in Installs())
        {
            var isAdded = Version(logFile) is < SendsTime;
            if (ReadJson(folder, "store/timestamp.json") is not { ValueKind: JsonValueKind.Object } games)
            {
                continue;
            }

            foreach (var game in games.EnumerateObject())
            {
                if (Value(() => PlayTime.Parse(game.Value.Text("totalPlayed"))) is { } minutes)
                {
                    Keep(all, game.Name, minutes);
                    if (isAdded)
                    {
                        Keep(notSent, game.Name, minutes);
                    }
                }
            }
        }

        return new HeroicTimes(all, notSent);

        static void Keep(Dictionary<string, int> times, string app, int minutes) =>
            times[app] = Math.Max(minutes, times.GetValueOrDefault(app));
    }

    public EpicNames EpicNames()
    {
        var titles = new Dictionary<string, string>(StringComparer.Ordinal);
        var extras = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (folder, _) in Installs())
        {
            var library = ReadJson(folder, "store_cache/legendary_library.json");
            foreach (var game in (library?.Get("library")).Items())
            {
                var (app, title, isExtra) = Value(() => (
                    game.Text("app_name"), GameTitle.Clean(game.Text("title")), game.Get("install")?.IsTrue("is_dlc") == true));
                if (app is null)
                {
                    continue;
                }

                if (isExtra)
                {
                    extras.Add(app);
                }
                else if (title is not null)
                {
                    titles.TryAdd(app, title);
                }
            }
        }

        return new EpicNames(titles, extras);
    }

    private IEnumerable<(DiskFolder Folder, string Log)> Installs()
    {
        if (DiskFolder.Open(home, log) is { } root)
        {
            foreach (var (install, logFile) in HeroicSource.Installs.Zip(Logs))
            {
                if (root.Folder(install) is { } folder)
                {
                    yield return (folder, logFile);
                }
            }
        }
    }

    private (HeroicLogin Login, DateTimeOffset Until)? ReadSession(DiskFolder install)
    {
        if (install.File(SessionFile) is not { } path)
        {
            return null;
        }

        try
        {
            var file = StoreFile.ReadJson(path);
            var (token, account, expires) = (file.Text("access_token"), file.Text("account_id"), file.Text("expires_at"));
            return token is { Length: > 0 and <= MaxTokenLength } && !token.Any(letter => letter is <= ' ' or > '~')
                && account is not null && AccountIdPattern().IsMatch(account)
                && DateTimeOffset.TryParse(expires, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var until)
                ? (new HeroicLogin(account, token), until)
                : null;
        }
        catch (Exception exception)
        {
            // Only the kind: the message of a broken file can quote what is in it.
            log.Write("Heroic.Session", new InvalidDataException($"The session could not be read: {exception.GetType().Name}."));
            return null;
        }
    }

    /// <summary>The major version that Heroic wrote near the start of its log. Null when it is not there.</summary>
    private int? Version(string logFile)
    {
        if (DiskFolder.Open(home, log)?.File(logFile) is not { } path)
        {
            return null;
        }

        return Value(() =>
        {
            // Checked before opening: a named pipe also has no length, and opening one would wait forever.
            if (new FileInfo(path).Length == 0)
            {
                return null;
            }

            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var start = new byte[MaxLogStart];
            var length = file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
            var line = VersionLine().Match(Encoding.UTF8.GetString(start, 0, length));
            return line.Success ? int.Parse(line.Groups[1].Value, CultureInfo.InvariantCulture) : (int?)null;
        });
    }

    private JsonElement? ReadJson(DiskFolder install, string file) =>
        install.File(file) is { } path ? Value(() => (JsonElement?)StoreFile.ReadJson(path)) : null;

    private T? Value<T>(Func<T?> read)
    {
        try
        {
            return read();
        }
        catch (Exception exception)
        {
            log.Write("Heroic.Read", exception);
            return default;
        }
    }

    [GeneratedRegex(@"\A[0-9a-fA-F]{32}\z")]
    private static partial Regex AccountIdPattern();

    [GeneratedRegex(@"\bHeroic: (\d{1,4})\.\d+\.\d+")]
    private static partial Regex VersionLine();
}
