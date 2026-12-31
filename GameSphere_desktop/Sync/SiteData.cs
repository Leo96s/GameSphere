using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameSphere_desktop.Sync;

// What the site says about the account, with the names of its answers. Only to be shown.

[JsonConverter(typeof(JsonStringEnumConverter<SiteGameStatus>))]
public enum SiteGameStatus { Playing, Finished, Paused, Backlog, Completed, Abandoned, Archived }

[JsonConverter(typeof(JsonStringEnumConverter<SiteCardColor>))]
public enum SiteCardColor { Sea, Green, Red, Slate, Orange, Pink }

[JsonConverter(typeof(SitePlayTimeSourceConverter))]
public enum SitePlayTimeSource { Manual, File, Steam, Pc, Epic, Other }

[JsonConverter(typeof(JsonStringEnumConverter<AchievementDifficulty>))]
public enum AchievementDifficulty { Easy, Medium, Hard, Epic, Legendary, Unique, GodGamer }

[JsonConverter(typeof(JsonStringEnumConverter<AchievementState>))]
public enum AchievementState { Locked, InProgress, Done }

/// <summary>A source that a newer site sends does not stop the app from reading it.</summary>
internal sealed class SitePlayTimeSourceConverter : JsonConverter<SitePlayTimeSource>
{
    public override SitePlayTimeSource Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var name = reader.GetString();
        return Enum.GetValues<SitePlayTimeSource>().Where(source => source.ToString().Equals(name, StringComparison.OrdinalIgnoreCase))
            .Append(SitePlayTimeSource.Other)
            .First();
    }

    public override void Write(Utf8JsonWriter writer, SitePlayTimeSource value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}

public sealed record SiteAccount(string FirstName, string? LastName);

public sealed record SitePlayTimeRecord(SitePlayTimeSource Source, int Minutes, DateTimeOffset RecordedAt);

public sealed record SiteGameHours(int? Minutes, SitePlayTimeSource? SelectedSource, IReadOnlyList<SitePlayTimeRecord> Sources);

public sealed record SiteAddOn(string Name, int Minutes);

public sealed record SiteGameLength(
    int? StoryMinutes, int? NormalMinutes, int? CompleteMinutes, bool IsEndless, IReadOnlyList<SiteAddOn> AddOns);

public sealed record SiteReview(int Score, string Text, DateTimeOffset ReviewedAt);

public sealed record SiteCardProgress(int Completed, int Total, DateTimeOffset? LastSaveAt);

/// <param name="Genres">The names the server uses, such as <c>rpg</c>.</param>
/// <param name="CoverUrl">Of the catalogue, or <c>/library/{id}/cover/{key}</c> for one of the person.</param>
public sealed record SiteGame(
    int Id, string Title, string? Description, IReadOnlyList<string> Genres, DateOnly? ReleaseDate, SiteCardColor CardColor,
    SiteGameStatus Status, int? CatalogId, string? CoverUrl, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, SiteGameHours PlayTime,
    SiteGameLength? Length, bool HasOwnCover, SiteReview? Review, SiteCardProgress? Progress)
{
    /// <summary>Only for a Rocket League that is read alone.</summary>
    public SiteRocketLeague? RocketLeague { get; init; }
}

public sealed record SitePage(IReadOnlyList<SiteGame> Items, int Total, int Page, int PageSize);

public sealed record SiteText(string Pt, string En);

/// <summary>A hidden achievement that was not won has no texts or image.</summary>
public sealed record SiteSteamAchievement(SiteText? Name, SiteText? Description, string? IconUrl, double Percent, bool IsHidden);

public sealed record SiteAchievement(
    int Id, string Metric, int Tier, long Target, AchievementDifficulty Difficulty, int Xp, long Progress, AchievementState State,
    DateTimeOffset? EarnedAt, SiteSteamAchievement? Steam, string? Source = null,
    // Zero from a server, or a cache, of before they were sent.
    int Position = 0, int Positions = 0);

/// <summary>One of the last achievements of the account, with the game it is of.</summary>
public sealed record SiteRecentAchievement(int GameId, string GameTitle, SiteAchievement Achievement);

public sealed record SiteGameAchievements(
    int Total, int Completed, IReadOnlyList<SiteAchievement> Items, bool IsOutsideSteamAccount = false);

public sealed record SiteProgress(long Xp, int Level, long XpInLevel, long XpForNextLevel, int Completed);

public sealed record SiteMedal(string Id, string Group, long Value, int Tier, IReadOnlyList<int> Goals);

public sealed record SiteGoal(long Target, int Tier, int Xp);

public sealed record SiteGeneralAchievement(string Id, long Value, int Tier, int EarnedXp, int TotalXp, IReadOnlyList<SiteGoal> Goals);

public sealed record SiteGameStorage(int GameId, string Title, long Bytes);

/// <summary>What the saves of the account take, of what they may.</summary>
public sealed record SiteStorage(long UsedBytes, long QuotaBytes, IReadOnlyList<SiteGameStorage> Games);

/// <summary>A game of the catalogue, to fill in a new one.</summary>
public sealed record SiteCatalogGame(
    int Id, string Title, string? Description, IReadOnlyList<string> Genres, DateOnly? ReleaseDate, string? CoverUrl);

/// <summary>A game that the person adds by hand or from the catalogue.</summary>
public sealed record NewGame(
    string Title, string Description, IReadOnlyList<string> Genres, DateOnly? ReleaseDate, SiteCardColor CardColor, SiteGameStatus Status,
    int? CatalogId);

public sealed record SiteSteam(bool IsAvailable, bool IsLinked, DateTimeOffset? SyncedAt, int PendingGames);

public sealed record SteamOwnedGame(int AppId, string Name, int Minutes, bool IsInLibrary);

public sealed record SteamImported(int Added, int Skipped);

public enum ContactSubject { Save, Bug, Suggestion }

public sealed record ContactMessage(ContactSubject Subject, int? GameId, int? SaveId, string Message, bool IncludeSave);

/// <summary>A PC linked to the account.</summary>
public sealed record SitePc(int Id, string Name, string Platform, DateTimeOffset CreatedAt, DateTimeOffset LastUsedAt);

/// <summary>The whole library as it was read at <see cref="ReadAt"/>.</summary>
public sealed record LibrarySnapshot(
    DateTimeOffset ReadAt, SiteAccount? Account, SiteProgress Progress, IReadOnlyList<SiteGame> Games, IReadOnlyList<SiteMedal> Medals,
    IReadOnlyList<SiteGeneralAchievement> General)
{
    /// <summary>The last achievements in any game, or null when they did not arrive.</summary>
    public IReadOnlyList<SiteRecentAchievement>? Recent { get; init; }
}

/// <summary>What the page of one game shows.</summary>
public sealed record GameSnapshot(
    DateTimeOffset ReadAt, SiteGame Game, SiteGameAchievements Achievements, IReadOnlyList<ServerSave> Saves);

public sealed record SiteRocketTotal(int? Written, long Matches, long Total, DateTimeOffset? WrittenAt);

public sealed record SiteRocketTotals(
    SiteRocketTotal Wins, SiteRocketTotal Goals, SiteRocketTotal Mvps, SiteRocketTotal Saves, SiteRocketTotal Shots,
    SiteRocketTotal Assists, SiteRocketTotal Demos, SiteRocketTotal OvertimeWins, SiteRocketTotal HatTricks, SiteRocketTotal EpicSaves);

public sealed record SiteRocketMatch(
    DateTimeOffset EndedAt, bool Won, bool Overtime, int Goals, int Shots, int Assists, int Saves, int Demos, int Score, bool Mvp,
    bool Left = false);

public sealed record SiteRocketLeague(SiteRocketTotals Totals, int Matches, DateTimeOffset? Since, SiteRocketMatch? LastMatch);

/// <summary>The totals that the person types. Null is one they did not type.</summary>
public sealed record CareerTotals(int? Wins, int? Goals, int? Mvps, int? Saves, int? Shots, int? Assists);

public sealed record CareerAnswer(SiteRocketLeague Career);
