using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameSphere_desktop.Sync;

/// <summary>A pairing that waits for the person. Its text form leaves the codes out.</summary>
public sealed record PairingStarted(string DeviceCode, string UserCode, int ExpiresInSeconds, int IntervalSeconds)
{
    public override string ToString() => nameof(PairingStarted);
}

/// <summary>This PC as the server knows it.</summary>
public sealed record LinkedPc(int Id, string Name)
{
    /// <summary>Who the PC belongs to, when the server says it.</summary>
    public SiteAccount? Account { get; init; }
}

public sealed record GameToMatch(string Title, int? SteamAppId);

public sealed record CatalogMatch(int CatalogId, string Title, string? CoverUrl, int? ReleaseYear);

/// <summary><see cref="GameId"/> only exists when the game is already in the library.</summary>
public sealed record MatchedGame(int? GameId, CatalogMatch? Match, IReadOnlyList<CatalogMatch> Candidates);

public sealed record GameToImport(string Title, int? CatalogId, int? SteamAppId, int? Minutes);

public sealed record ImportedGame(int GameId, bool IsNew);

/// <summary>
/// An achievement that something sent has just won. A server of before may only say <see cref="Id"/> and <see cref="Xp"/>,
/// and what it says is only cleaned where it is shown.
/// </summary>
public sealed record UnlockedAchievement(
    int Id, int Xp, string? Metric = null, long Target = 0,
    // One that the app does not know must not stop what was sent from being accepted.
    [property: JsonConverter(typeof(TolerantDifficultyConverter))] AchievementDifficulty? Difficulty = null,
    int Position = 0, int Positions = 0, SiteSteamAchievement? Steam = null);

internal sealed class TolerantDifficultyConverter : JsonConverter<AchievementDifficulty?>
{
    public override AchievementDifficulty? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var name = reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
        reader.Skip();
        return Enum.GetValues<AchievementDifficulty>()
            .Where(found => found.ToString().Equals(name, StringComparison.OrdinalIgnoreCase))
            .Select(found => (AchievementDifficulty?)found)
            .FirstOrDefault();
    }

    public override void Write(Utf8JsonWriter writer, AchievementDifficulty? value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}

public sealed record SteamRecordAnswer(IReadOnlyList<UnlockedAchievement> Earned, int Ignored);

/// <summary>The hours of a game in the site.</summary>
public sealed record SitePlayTime(int? Minutes);

public sealed record SessionAnswer(IReadOnlyList<UnlockedAchievement> Unlocked, SitePlayTime? PlayTime = null);

public sealed record UploadedSave(IReadOnlyList<UnlockedAchievement> Unlocked);

/// <summary>A version of a save that the server has.</summary>
public sealed record ServerSave(
    int Version, string FileName, long SizeBytes, DateTimeOffset UploadedAt, int Id = 0, string? Reader = null);

public sealed record MatchAnswer(IReadOnlyList<UnlockedAchievement> Unlocked);
