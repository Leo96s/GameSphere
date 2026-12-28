using System.Text.Json.Serialization;

namespace GameSphere_backend.Features.Library;

[JsonConverter(typeof(JsonStringEnumConverter<GameStatus>))]
public enum GameStatus
{
    [JsonStringEnumMemberName("playing")] Playing,
    [JsonStringEnumMemberName("finished")] Finished,
    [JsonStringEnumMemberName("paused")] Paused,
    [JsonStringEnumMemberName("backlog")] Backlog,
    [JsonStringEnumMemberName("completed")] Completed,
    [JsonStringEnumMemberName("abandoned")] Abandoned,
    [JsonStringEnumMemberName("archived")] Archived,
}

/// <summary>Colours of the memory card that represents a game.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CardColor>))]
public enum CardColor
{
    [JsonStringEnumMemberName("sea")] Sea,
    [JsonStringEnumMemberName("green")] Green,
    [JsonStringEnumMemberName("red")] Red,
    [JsonStringEnumMemberName("slate")] Slate,
    [JsonStringEnumMemberName("orange")] Orange,
    [JsonStringEnumMemberName("pink")] Pink,
}

/// <summary>Where a number of played hours came from.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PlayTimeSource>))]
public enum PlayTimeSource
{
    [JsonStringEnumMemberName("manual")] Manual,
    [JsonStringEnumMemberName("file")] File,
    [JsonStringEnumMemberName("steam")] Steam,
    [JsonStringEnumMemberName("pc")] Pc,
    [JsonStringEnumMemberName("epic")] Epic,
}

public enum LibrarySort
{
    Recent,
    Title,
    Hours,
}

public static class GameGenres
{
    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        "action", "adventure", "platformer", "puzzle", "rpg", "simulation", "survival",
    };
}
