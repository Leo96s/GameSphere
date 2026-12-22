using System.Text.Json.Serialization;

namespace GameSphere_backend.Features.Achievements;

[JsonConverter(typeof(JsonStringEnumConverter<AchievementDifficulty>))]
public enum AchievementDifficulty
{
    [JsonStringEnumMemberName("easy")] Easy,
    [JsonStringEnumMemberName("medium")] Medium,
    [JsonStringEnumMemberName("hard")] Hard,
    [JsonStringEnumMemberName("epic")] Epic,
    [JsonStringEnumMemberName("legendary")] Legendary,
    [JsonStringEnumMemberName("unique")] Unique,
    [JsonStringEnumMemberName("godGamer")] GodGamer,
}

[JsonConverter(typeof(JsonStringEnumConverter<AchievementState>))]
public enum AchievementState
{
    [JsonStringEnumMemberName("locked")] Locked,
    [JsonStringEnumMemberName("inProgress")] InProgress,
    [JsonStringEnumMemberName("done")] Done,
}
