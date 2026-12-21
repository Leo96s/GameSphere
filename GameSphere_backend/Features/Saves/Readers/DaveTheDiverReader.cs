using System.Text.Json;

namespace GameSphere_backend.Features.Saves.Readers;

/// <summary>
/// Reads <c>GameSave_*_GD.sav</c>: JSON hidden by XOR with a repeated key. The gold in the save is
/// the current balance and not the total earned, so it is not a metric.
/// </summary>
public sealed class DaveTheDiverReader : ISaveReader
{
    private static readonly byte[] Key = "GameData"u8.ToArray();

    public string GameId => "dave-the-diver";

    public SaveReading? Read(ReadOnlyMemory<byte> content)
    {
        if (content.IsEmpty || (content.Span[0] ^ Key[0]) != '{')
        {
            return null;
        }

        var json = content.ToArray();
        for (var index = 0; index < json.Length; index++)
        {
            json[index] ^= Key[index % Key.Length];
        }

        using var document = SaveJson.ParseObject(json);
        if (document is null
            || SaveJson.Object(document.RootElement, "PlayerInfo") is not { } player
            || SaveJson.Object(document.RootElement, "AchieveUserData") is not { } achievements
            || SaveJson.Object(achievements, "AchieveKeyToCount") is not { } counters)
        {
            return null;
        }

        return new SaveReading(GameId, "Dave the Diver", SaveJson.Metrics(
            (SaveMetricKeys.Fish, SaveJson.Sum(WithPrefix(counters, "KillFish_"))),
            (SaveMetricKeys.Species, SaveJson.Object(document.RootElement, "CaughtFish")?.EnumerateObject().Count()),
            (SaveMetricKeys.Depth, SaveJson.Counter(player, "m_BestReachDepth")),
            (SaveMetricKeys.Haul, SaveJson.Counter(player, "m_BestCatchFish")),
            (SaveMetricKeys.Missions, WithPrefix(counters, "MissionClear_").Count(count => count > 0)),
            (SaveMetricKeys.Recipes, SaveJson.CounterOrZero(counters, "ResearchRecipeCnt")),
            (SaveMetricKeys.RecipeUpgrades, SaveJson.CounterOrZero(counters, "EnhancedRecipeCnt")),
            (SaveMetricKeys.Photos, SaveJson.CounterOrZero(counters, "PhotoZoneClearCount")),
            (SaveMetricKeys.Harpoon, SaveJson.Sum(WithPrefix(counters, "KillingCountByHarpoon_"))),
            (SaveMetricKeys.WeaponHunts, SaveJson.Sum(WithPrefix(counters, "KillingCountByWeapon_"))),
            (SaveMetricKeys.Melee, SaveJson.Sum(WithPrefix(counters, "CloseCombatExpert_"))),
            (SaveMetricKeys.Weapons, SaveJson.CounterOrZero(counters, "UnlockWeapons")),
            (SaveMetricKeys.Collected, SaveJson.Sum(WithPrefix(counters, "RootingItem_")))));
    }

    private static IEnumerable<long?> WithPrefix(JsonElement counters, string prefix) => counters.EnumerateObject()
        .Where(counter => counter.Name.StartsWith(prefix, StringComparison.Ordinal))
        .Select(counter => SaveJson.Counter(counter.Value));
}
