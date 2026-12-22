#nullable enable

using System;
using System.Buffers.Binary;
using System.Linq;
using System.Text;

namespace GameSphere_backend.Tests.Saves;

/// <summary>Fictional saves with the same structure as the real ones.</summary>
internal static class SaveSamples
{
    public static readonly byte[] DaveTheDiver = Dave("""
        {
          "PlayerInfo": { "m_Gold": 900, "m_BestReachDepth": 236.79, "m_BestCatchFish": 31 },
          "CaughtFish": { "2010001": { "fishID": 2010001 }, "2010002": { "fishID": 2010002 } },
          "AchieveUserData": { "AchieveKeyToCount": {
            "KillFish_2010001": 12, "KillFish_2010002": 5, "Kill": 99, "Kill_Jungle_1": 3,
            "MissionClear_10010001": 1, "MissionClear_10010002": 2, "MissionClear_10010003": 0,
            "ResearchRecipeCnt": 7, "EnhancedRecipeCnt": 20, "PhotoZoneClearCount": 4,
            "KillingCountByHarpoon_1": 9, "UnlockWeapons": 3, "RootingItem_1011001": 6 } }
        }
        """);

    public static readonly byte[] Minecraft = Encoding.UTF8.GetBytes("""
        {
          "stats": {
            "minecraft:mined": { "minecraft:stone": 1000, "minecraft:dirt": 500, "minecraft:deepslate_diamond_ore": 5, "minecraft:ancient_debris": 3 },
            "minecraft:crafted": { "minecraft:stick": 40, "minecraft:torch": 60 },
            "minecraft:killed": { "minecraft:zombie": 14, "minecraft:ender_dragon": 1 },
            "minecraft:picked_up": { "minecraft:stone": 70 },
            "minecraft:custom": { "minecraft:swim_one_cm": 400000, "minecraft:damage_dealt": 600, "minecraft:traded_with_villager": 8, "minecraft:walk_one_cm": 250000, "minecraft:sprint_one_cm": 100000, "minecraft:crouch_one_cm": 49999,
              "minecraft:mob_kills": 15, "minecraft:jump": 122, "minecraft:deaths": 2, "minecraft:play_time": 180000 }
          },
          "DataVersion": 3955
        }
        """);

    public static byte[] RedDeadRedemption2(string title, int payloadBytes = 64)
    {
        var content = new byte[0x110 + payloadBytes];
        content[3] = 4;
        Encoding.Unicode.GetBytes(title, content.AsSpan(4, 0x100));
        BinaryPrimitives.WriteInt32BigEndian(content.AsSpan(0x104), 1_704_067_200);
        content.AsSpan(0x110).Fill(0xA7);
        return content;
    }

    public static byte[] Dave(string json) =>
        Encoding.UTF8.GetBytes(json).Select((value, index) => (byte)(value ^ "GameData"[index % 8])).ToArray();
}
