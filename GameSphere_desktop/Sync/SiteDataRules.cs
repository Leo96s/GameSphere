using System.Text;
using System.Text.RegularExpressions;
using GameSphere_desktop.Discovery;

namespace GameSphere_desktop.Sync;

/// <summary>
/// The answers of the site, and what was kept of them in the disk, are not trusted. Each method gives the value with its
/// texts made safe to show, or null when it cannot be used.
/// </summary>
internal static partial class SiteDataRules
{
    public const int PageSize = 48;
    public const int MaxGames = 10_000;
    private const int MaxLongText = 4000;
    private const int MaxName = 200;
    private const int MaxId = 64;
    private const int MaxUrlLength = 500;
    private const int MaxItems = 10_000;
    private const int MaxFewItems = 500;

    public static SiteAccount? Clean(SiteAccount? account) =>
        account is null || Name(account.FirstName) is not { } first
            ? null
            : new SiteAccount(first, Name(account.LastName));

    public static SitePage? Clean(SitePage? page) =>
        page is { Total: >= 0, Page: > 0 } && CleanAll(page.Items, PageSize, Clean) is { } items ? page with { Items = items } : null;

    public static SiteGame? Clean(SiteGame? game)
    {
        if (game is not { Id: > 0, CatalogId: null or > 0, PlayTime: { Minutes: null or >= 0 } hours }
            || Label(game.Title) is not { } title || !Enum.IsDefined(game.CardColor) || !Enum.IsDefined(game.Status)
            || game.Genres is not { Count: <= 20 } genres || !genres.All(genre => genre is not null && Genre().IsMatch(genre))
            || (hours.SelectedSource is { } selected && !Enum.IsDefined(selected))
            || CleanAll(hours.Sources, 10, source => source is { Minutes: >= 0 } && Enum.IsDefined(source.Source) ? source : null)
                is not { } sources
            || game.Progress is { } progress && (progress.Completed < 0 || progress.Total < 0))
        {
            return null;
        }

        var length = Clean(game.Length);
        var review = Clean(game.Review);
        if (length is null != (game.Length is null) || review is null != (game.Review is null))
        {
            return null;
        }

        return game with
        {
            Title = title,
            Description = Long(game.Description),
            CoverUrl = Cover(game.CoverUrl),
            PlayTime = hours with { Sources = sources },
            Length = length,
            Review = review,
        };
    }

    public static SiteGameAchievements? Clean(SiteGameAchievements? found) =>
        found is { Total: >= 0, Completed: >= 0 } && CleanAll(found.Items, MaxItems, Clean) is { } items ? found with { Items = items } : null;

    public static SiteStorage? Clean(SiteStorage? found) =>
        found is { UsedBytes: >= 0, QuotaBytes: > 0 }
            && CleanAll(found.Games, MaxGames, game => game is { GameId: > 0, Bytes: >= 0 } && Label(game.Title) is { } title
                ? game with { Title = title }
                : null) is { } games
            ? found with { Games = games }
            : null;

    public static SiteProgress? Clean(SiteProgress? found) =>
        found is { Xp: >= 0, Level: >= 0, XpInLevel: >= 0, XpForNextLevel: >= 0, Completed: >= 0 } ? found : null;

    public static SiteMedal? Clean(SiteMedal? medal) =>
        medal is { Value: >= 0, Tier: >= 0, Goals: { Count: <= 50 } goals } && goals.All(goal => goal > 0)
            && PlainId(medal.Id) is { Length: > 0 } id && Name(medal.Group) is not null
            ? medal with { Id = id }
            : null;

    public static SiteGeneralAchievement? Clean(SiteGeneralAchievement? found) =>
        found is { Value: >= 0, Tier: >= 0, EarnedXp: >= 0, TotalXp: >= 0 } && PlainId(found.Id) is { Length: > 0 } id
            && CleanAll(found.Goals, 50, goal => goal is { Target: > 0, Tier: >= 0, Xp: >= 0 } ? goal : null) is { } goals
            ? found with { Id = id, Goals = goals }
            : null;

    public static ServerSave? Clean(ServerSave? save) =>
        save is { Version: >= 0, SizeBytes: >= 0, Id: >= 0 } && Label(save.FileName) is { } name
            ? save with { FileName = name, Reader = Name(save.Reader) }
            : null;

    public static IReadOnlyList<SiteMedal>? CleanMedals(IReadOnlyList<SiteMedal>? medals) =>
        CleanAll(medals?.Where(medal => medal is null || PlainId(medal.Id) is not { Length: 0 }).ToList(), MaxFewItems, Clean);

    public static IReadOnlyList<SiteGeneralAchievement>? CleanGeneral(IReadOnlyList<SiteGeneralAchievement>? general) =>
        CleanAll(general?.Where(found => found is null || PlainId(found.Id) is not { Length: 0 }).ToList(), MaxFewItems, Clean);

    public static IReadOnlyList<ServerSave>? CleanSaves(IReadOnlyList<ServerSave>? saves) => CleanAll(saves, MaxItems, Clean);

    public static IReadOnlyList<SiteCatalogGame>? CleanCatalog(IReadOnlyList<SiteCatalogGame>? games) =>
        CleanAll(games?.Where(game => game is null || Cleaned(game.Title) is not "").ToList(), MaxFewItems, game =>
            game is { Id: > 0, Genres: { Count: <= 20 } genres } && genres.All(genre => genre is not null && Genre().IsMatch(genre))
                && Name(game.Title) is { } title
                ? game with { Title = title, Description = Long(game.Description), CoverUrl = Https(game.CoverUrl) }
                : null);

    public static SiteSteam? Clean(SiteSteam? steam) => steam is { PendingGames: >= 0 } ? steam : null;

    // A game with a name that shows nothing is left out: the person could not choose it, and it must not hide the others.
    public static IReadOnlyList<SteamOwnedGame>? CleanOwned(IReadOnlyList<SteamOwnedGame>? games) =>
        CleanAll(games?.Where(game => game is null || Name(game.Name) is not null).ToList(), MaxGames,
            game => game is { AppId: > 0, Minutes: >= 0 } && Name(game.Name) is { } name ? game with { Name = name } : null);

    public static IReadOnlyList<SitePc>? CleanPcs(IReadOnlyList<SitePc>? pcs) =>
        CleanAll(pcs, MaxFewItems,
            // With a name that shows nothing, the screen says that it has none.
            pc => pc.Id > 0 && Cleaned(pc.Name) is { } name && PlainId(pc.Platform) is { } platform
                ? pc with { Name = name, Platform = platform }
                : null);

    public static LibrarySnapshot? Clean(LibrarySnapshot? kept) =>
        kept is not null && Clean(kept.Progress) is not null && CleanAll(kept.Games, MaxGames, Clean) is { } games
            && CleanMedals(kept.Medals) is { } medals && CleanGeneral(kept.General) is { } general
            ? kept with
            {
                Account = Clean(kept.Account), Games = games, Medals = medals, General = general, Recent = CleanRecent(kept.Recent),
            }
            : null;

    public static GameSnapshot? Clean(GameSnapshot? kept) =>
        kept is not null && Clean(kept.Game) is { } game && Clean(kept.Achievements) is { } achievements
            && CleanSaves(kept.Saves) is { } saves
            ? kept with { Game = game, Achievements = achievements, Saves = saves }
            : null;

    public static IReadOnlyList<SiteRecentAchievement>? CleanRecent(IReadOnlyList<SiteRecentAchievement>? recent) =>
        CleanAll(recent, MaxFewItems, found =>
            found is { GameId: > 0, Achievement: { } achievement } && Label(found.GameTitle) is { } title && Clean(achievement) is { } safe
                ? found with { GameTitle = title, Achievement = safe }
                : null);

    /// <summary>The key of a cover of the person, or null when the address is not one.</summary>
    public static string? OwnCoverKey(string? url) => url is not null && OwnCover().Match(url) is { Success: true } found
        ? found.Groups[1].Value
        : null;

    private static SiteAchievement? Clean(SiteAchievement? found)
    {
        if (found is not { Id: > 0, Tier: >= 0, Target: >= 0, Xp: >= 0, Progress: >= 0 } || Name(found.Metric) is not { } metric
            || !Enum.IsDefined(found.Difficulty) || !Enum.IsDefined(found.State))
        {
            return null;
        }

        var steam = found.Steam is not { } said ? null : said with
        {
            Name = Clean(said.Name),
            Description = Clean(said.Description),
            IconUrl = Https(said.IconUrl),
        };
        return found with { Metric = metric, Steam = steam };
    }

    private static SiteText? Clean(SiteText? text) => text is null ? null : new SiteText(Long(text.Pt) ?? "", Long(text.En) ?? "");

    private static SiteGameLength? Clean(SiteGameLength? length) =>
        length is { StoryMinutes: null or >= 0, NormalMinutes: null or >= 0, CompleteMinutes: null or >= 0 }
            && CleanAll(length.AddOns, MaxFewItems, addOn => addOn is { Minutes: >= 0 } && Name(addOn.Name) is { } name
                ? addOn with { Name = name }
                : null) is { } addOns
            ? length with { AddOns = addOns }
            : null;

    private static SiteReview? Clean(SiteReview? review) =>
        review is { Score: >= 0 and <= 10 } ? review with { Text = Long(review.Text) ?? "" } : null;

    // One bad item spoils the list, so that nothing goes missing without a word.
    private static List<T>? CleanAll<T>(IReadOnlyList<T>? items, int most, Func<T, T?> clean)
        where T : class
    {
        if (items is null || items.Count > most)
        {
            return null;
        }

        var result = new List<T>(items.Count);
        foreach (var item in items)
        {
            if (item is null || clean(item) is not { } safe)
            {
                return null;
            }

            result.Add(safe);
        }

        return result;
    }

    // An id that the app does not know is shown as the name, so only plain characters stay. Null when there is none.
    private static string? PlainId(string? id) => id is null
        ? null
        : string.Concat(id.Where(found => char.IsAsciiLetterOrDigit(found) || found is '-' or '_' or '.').Take(MaxId));

    private static string? Name(string? text) => text is null or { Length: > MaxName * 2 } ? null : GameTitle.Clean(text);

    // Empty when nothing of the name can be shown, and null only when it is not a name.
    private static string? Cleaned(string? text) => text is null or { Length: > MaxName * 2 } ? null : GameTitle.Clean(text) ?? string.Empty;

    // The person can have given a name that shows nothing, which must not hide all the others.
    private static string? Label(string? text) => Cleaned(text) is "" ? "?" : Cleaned(text);

    // Line breaks are part of these texts.
    private static string? Long(string? text)
    {
        if (text is null)
        {
            return null;
        }

        var clean = new StringBuilder();
        foreach (var rune in text.EnumerateRunes())
        {
            if (clean.Length + rune.Utf16SequenceLength > MaxLongText)
            {
                break;
            }

            if (rune.Value is '\n' or '\t' || (!Rune.IsControl(rune) && !GameTitle.IsDirectionControl(rune.Value)))
            {
                clean.Append(rune.ToString());
            }
        }

        return clean.ToString();
    }

    private static string? Https(string? url) =>
        url is { Length: <= MaxUrlLength } && Uri.TryCreate(url, UriKind.Absolute, out var address) && address.Scheme == Uri.UriSchemeHttps
            ? url
            : null;

    private static string? Cover(string? url) => OwnCoverKey(url) is null ? Https(url) : url;

    [GeneratedRegex(@"\A[a-z]{1,30}\z")]
    private static partial Regex Genre();

    [GeneratedRegex(@"\A/library/[1-9]\d{0,8}/cover/([0-9a-f]{8}(?:-?[0-9a-f]{4}){3}-?[0-9a-f]{12})\z")]
    private static partial Regex OwnCover();
}
