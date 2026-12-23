#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Saves;
using GameSphere_backend.Features.Saves.Readers;
using GameSphere_backend.Features.Saves.Readers.Automatic;
using Xunit;
using static GameSphere_backend.Tests.Saves.AutomaticSamples;

namespace GameSphere_backend.Tests.Saves;

/// <summary>What real saves keep: more words, level, best marks, collections and tolerant JSON.</summary>
public sealed class AutomaticReaderRealSavesTests
{
    private static readonly AutomaticReader Reader = new(TimeSpan.FromMinutes(1));

    [Theory]
    [InlineData("killsEver", "mobs")]
    [InlineData("everKills", "mobs")]
    [InlineData("alltimeDeaths", "deaths")]
    [InlineData("allTimeJumps", "jumps")]
    [InlineData("moneyMade", "auto:money")]
    [InlineData("coinsMade", "auto:coins")]
    [InlineData("goldMade", "auto:gold")]
    [InlineData("xpMade", "auto:experience")]
    [InlineData("crafts", "auto:crafted")]
    [InlineData("totalCrafts", "auto:crafted")]
    [InlineData("itemCrafts", "auto:crafted")]
    [InlineData("handsPlayed", "auto:hands")]
    [InlineData("totalHands", "auto:hands")]
    [InlineData("numHands", "auto:hands")]
    [InlineData("rebirths", "auto:rebirths")]
    [InlineData("prestiges", "auto:rebirths")]
    [InlineData("ascensions", "auto:rebirths")]
    [InlineData("totalRebirth", "auto:rebirths")]
    [InlineData("prestigeCount", "auto:rebirths")]
    [InlineData("ascensionCount", "auto:rebirths")]
    [InlineData("rebirthsDone", "auto:rebirths")]
    [InlineData("prestigesCompleted", "auto:rebirths")]
    [InlineData("prestigeLevel", "auto:rebirths")]
    [InlineData("hands", null)]
    [InlineData("rareHands", null)]
    [InlineData("rebirth", null)]
    [InlineData("prestige", null)]
    [InlineData("ascension", null)]
    [InlineData("made", null)]
    [InlineData("killsThisRun", null)]
    [InlineData("runKills", null)]
    [InlineData("currentKills", null)]
    [InlineData("bestWaveThisRun", null)]
    [InlineData("currentLevel", null)]
    [InlineData("unlockedThisRun", null)]
    public void New_words_give_their_measure(string name, string? key)
    {
        AssertReading($$"""{"{{name}}":50}""", key is null ? "" : $"{key}=50");
    }

    [Theory]
    [InlineData("""{"totalKills":5,"lifetimeKills":9}""", "mobs=9")]
    [InlineData("""{"killsEver":9,"kills":5}""", "mobs=9")]
    [InlineData("""{"enemiesKilled":3,"kills":5,"allTimeKills":9}""", "mobs=9")]
    [InlineData("""{"lifetimeKills":9,"killsEver":8,"kills":5}""", "")]
    [InlineData("""{"kills":5,"lifetimeKills":9,"totalKills":6}""", "mobs=9")]
    [InlineData("""{"enemiesKilled":3,"kills":5,"totalKills":6}""", "")]
    [InlineData("""{"bestWaveEver":4,"bestWave":9}""", "auto:best:wave=4")]
    public void The_name_that_says_forever_comes_first(string content, string expected)
    {
        AssertReading(content, expected);
    }

    [Theory]
    [InlineData("level", "1")]
    [InlineData("playerLevel", "1000")]
    [InlineData("characterLevel", "7")]
    [InlineData("heroLevel", "7")]
    [InlineData("accountLevel", "7")]
    [InlineData("Player_Level", "7")]
    public void Level_is_read_from_its_names(string name, string value)
    {
        AssertReading($$"""{"{{name}}":{{value}}}""", $"auto:level={value}");
    }

    [Theory]
    [InlineData("""{"level":0}""")]
    [InlineData("""{"level":1001}""")]
    [InlineData("""{"level":7.5}""")]
    [InlineData("""{"level":3,"playerLevel":4}""")]
    [InlineData("""{"enemy":{"level":5}}""")]
    [InlineData("""{"settings":{"level":5}}""")]
    [InlineData("""{"max":{"level":5}}""")]
    [InlineData("""{"friends":{"level":5}}""")]
    [InlineData("""{"run":{"level":5}}""")]
    [InlineData("""{"player":{"weapon":{"level":5}}}""")]
    [InlineData("""[{"level":5}]""")]
    [InlineData("""{"player":[{"level":5}]}""")]
    [InlineData("""{"data":[{"name":"level","value":5}]}""")]
    [InlineData("""{"enemy":{"name":"level","value":5}}""")]
    [InlineData("<save><enemy><level>5</level></enemy></save>")]
    [InlineData("<save><enemy level=\"5\"/></save>")]
    [InlineData("<save><player><array><integer>1</integer><level>5</level></array></player></save>")]
    [InlineData("[enemy]\nlevel=5\n")]
    public void Level_of_something_else_or_of_a_list_gives_nothing(string content)
    {
        AssertReading(content, "");
    }

    [Theory]
    [InlineData("""{"value":{"data":{"gameData":{"save":{"saveData":{"level":5}}}}}}""")]
    [InlineData("""{"player":{"playerData":{"character":{"hero":{"profile":{"stats":{"level":5}}}}}}}""")]
    [InlineData("""{"player":{"name":"level","value":5}}""")]
    [InlineData("""{"name":"level","value":5}""")]
    [InlineData("""{"level":5,"stats":{"playerLevel":5}}""")]
    [InlineData("<anything><level>5</level></anything>")]
    [InlineData("<save level=\"5\"/>")]
    [InlineData("<save><player level=\"5\"/></save>")]
    [InlineData("<save><stat name=\"level\" value=\"5\"/></save>")]
    [InlineData("<save><entry><name>level</name><value>5</value></entry></save>")]
    [InlineData("<plist version=\"1.0\"><dict><key>player</key><dict><key>level</key><integer>5</integer></dict></dict></plist>")]
    [InlineData("level=5\n")]
    [InlineData("[player]\nlevel=5\n")]
    public void Level_at_the_top_or_under_containers_is_read(string content)
    {
        AssertReading(content, "auto:level=5");
    }

    [Theory]
    [InlineData("highestWave", "wave")]
    [InlineData("bestRound", "round")]
    [InlineData("highestBlind", "round")]
    [InlineData("bestFloor", "floor")]
    [InlineData("highestStageReached", "stage")]
    [InlineData("bestLevel", "level")]
    [InlineData("highestLevelCompleted", "level")]
    [InlineData("bestScore", "score")]
    [InlineData("bestCombo", "combo")]
    [InlineData("highestStreak", "combo")]
    [InlineData("maxWaveReached", "wave")]
    [InlineData("maxWavesSurvived", "wave")]
    [InlineData("maxFloorCleared", "floor")]
    [InlineData("maxStageBeaten", "stage")]
    [InlineData("maxLevelCompleted", "level")]
    public void Best_mark_has_its_own_measure(string name, string thing)
    {
        AssertReading($$"""{"{{name}}":50}""", $"auto:best:{thing}=50");
    }

    [Theory]
    [InlineData("""{"maxWave":50}""")]
    [InlineData("""{"maxScore":50}""")]
    [InlineData("""{"waveReached":50}""")]
    [InlineData("""{"bestKills":50}""")]
    [InlineData("""{"highest":50}""")]
    [InlineData("""{"highScore":50}""")]
    [InlineData("""{"bestBossWave":50}""")]
    [InlineData("""{"records":{"bestWave":50}}""")]
    [InlineData("""{"max":{"highestWave":50}}""")]
    [InlineData("""{"leaderboard":{"bestScore":50}}""")]
    public void A_limit_or_an_unclear_mark_gives_nothing(string content)
    {
        AssertReading(content, "");
    }

    [Theory]
    [InlineData("""{"bestWave":5,"highestWave":9}""", "auto:best:wave=9")]
    [InlineData("""{"highestWave":9,"bestWave":5}""", "auto:best:wave=9")]
    [InlineData("""{"highestWave":9,"wavesSurvived":40}""", "auto:best:wave=9, auto:waves=40")]
    [InlineData("""{"highestLevelCompleted":9,"levelsCompleted":40,"level":3}""", "auto:best:level=9, auto:level=3, auto:levels=40")]
    public void Best_marks_take_the_largest_and_never_a_total(string content, string expected)
    {
        AssertReading(content, expected);
    }

    [Theory]
    [InlineData("unlockedWeapons", "weapons")]
    [InlineData("weaponsUnlocked", "weapons")]
    [InlineData("discovered_items", "items")]
    [InlineData("collectedLoot", "items")]
    [InlineData("unlockedSkins", "skins")]
    [InlineData("unlockedOutfits", "skins")]
    [InlineData("unlockedHats", "skins")]
    [InlineData("unlockedCosmetics", "skins")]
    [InlineData("unlockedCharacters", "characters")]
    [InlineData("unlockedHeroes", "characters")]
    [InlineData("completedLevels", "levels")]
    [InlineData("clearedStages", "levels")]
    [InlineData("completedMaps", "levels")]
    [InlineData("exploredAreas", "areas")]
    [InlineData("visitedZones", "areas")]
    [InlineData("visitedRegions", "areas")]
    [InlineData("visitedWorlds", "areas")]
    [InlineData("foundLocations", "locations")]
    [InlineData("visitedPlaces", "locations")]
    [InlineData("discoveredRecipes", "recipes")]
    [InlineData("unlockedAbilities", "abilities")]
    [InlineData("unlockedSkills", "abilities")]
    [InlineData("unlockedPerks", "abilities")]
    [InlineData("unlockedPowers", "abilities")]
    [InlineData("unlockedSpells", "abilities")]
    [InlineData("unlockedUpgrades", "upgrades")]
    [InlineData("collectedCards", "cards")]
    [InlineData("foundCollectibles", "collectibles")]
    [InlineData("foundTreasures", "collectibles")]
    [InlineData("foundRelics", "collectibles")]
    [InlineData("foundWings", "collectibles")]
    [InlineData("unlockedTrophies", "trophies")]
    [InlineData("unlockedMedals", "trophies")]
    [InlineData("foundSecrets", "secrets")]
    [InlineData("unlockedVehicles", "vehicles")]
    [InlineData("unlockedCars", "vehicles")]
    [InlineData("unlockedShips", "vehicles")]
    [InlineData("unlockedBoats", "vehicles")]
    [InlineData("discoveredCreatures", "creatures")]
    [InlineData("discoveredMonsters", "creatures")]
    [InlineData("discoveredPets", "creatures")]
    [InlineData("foundDocuments", "documents")]
    [InlineData("foundBooks", "documents")]
    [InlineData("foundNotes", "documents")]
    public void Collection_has_its_own_measure(string name, string thing)
    {
        AssertReading($$"""{"{{name}}":["a","b"]}""", $"auto:set:{thing}=2");
    }

    [Theory]
    [InlineData("""["a","b","a"]""", "2")]
    [InlineData("""[3,4,4,5]""", "3")]
    [InlineData("""[true,false,true]""", "2")]
    [InlineData("""[{"id":1},{"id":2},{"id":1}]""", "2")]
    [InlineData("""[{"name":"a","level":3},{"name":"b"}]""", "2")]
    [InlineData("""[{"ID":"x","seen":[1,2]}]""", "1")]
    [InlineData("""{"a":true,"b":false,"c":true}""", "2")]
    [InlineData("""[]""", "0")]
    public void Collection_counts_its_different_entries(string list, string count)
    {
        AssertReading($$"""{"unlockedWeapons":{{list}}}""", $"auto:set:weapons={count}");
    }

    [Theory]
    [InlineData("""{"unlockedWeapons":["a",1]}""")]
    [InlineData("""{"unlockedWeapons":[1,true]}""")]
    [InlineData("""{"unlockedWeapons":["a",null]}""")]
    [InlineData("""{"unlockedWeapons":[["a"]]}""")]
    [InlineData("""{"unlockedWeapons":["a",{"id":1}]}""")]
    [InlineData("""{"unlockedWeapons":[{"id":1},{"damage":3}]}""")]
    [InlineData("""{"unlockedWeapons":{"a":true,"b":"yes"}}""")]
    [InlineData("""{"unlockedWeapons":{}}""")]
    [InlineData("""{"unlockedAchievements":["a"]}""")]
    [InlineData("""{"unlockedWeaponSkins":["a"]}""")]
    [InlineData("""{"weapons":["a"]}""")]
    [InlineData("""{"unlocked":["a"]}""")]
    [InlineData("""{"equippedWeapons":["a"]}""")]
    [InlineData("""{"friends":{"unlockedWeapons":["a"]}}""")]
    [InlineData("""{"unlockedWeapons":["a"],"weaponsUnlocked":["a","b"]}""")]
    [InlineData("""[["a","b"]]""")]
    public void Mixed_unclear_or_ambiguous_collection_gives_nothing(string content)
    {
        AssertReading(content, "");
    }

    [Fact]
    public void Collection_never_enters_a_total()
    {
        AssertReading("""{"foundSecrets":["a","b"],"secretsFound":7}""", "auto:secrets=7, auto:set:secrets=2");
    }

    [Fact]
    public void No_text_of_a_collection_leaves_the_reader()
    {
        var reading = Reader.Read(Utf8($$"""{"unlockedWeapons":["{{PlayerName}}"],"foundNotes":[{"name":"{{PlayerName}}"}]}"""));

        Assert.DoesNotContain(PlayerName, JsonSerializer.Serialize(reading), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("""{"kills":"120"}""", "mobs=120")]
    [InlineData("""{"kills":"1234567890123"}""", "")]
    [InlineData("""{"kills":"1000000000000"}""", "mobs=1000000000000")]
    [InlineData("""[{"name":"kills","value":"3"}]""", "mobs=3")]
    [InlineData("""{"moneyEarned":"11994460239"}""", "auto:money=11994460239")]
    [InlineData("""{"kills":"12345678901234"}""", "")]
    [InlineData("""{"kills":"-3"}""", "")]
    [InlineData("""{"kills":"3.5"}""", "")]
    [InlineData("""{"kills":" 12"}""", "")]
    [InlineData("""{"kills":"1e3"}""", "")]
    [InlineData("""{"kills":""}""", "")]
    [InlineData("""{"kills":3,"title":"\uD800","unlockedWeapons":["\uD800"]}""", "mobs=3")]
    public void Text_with_only_digits_counts_as_a_number(string content, string expected)
    {
        // 13 digits can still pass the largest value, which is left out as any other.
        AssertReading(content, expected);
    }

    [Theory]
    [InlineData("""{"kills":{"__type":"int","value":120}}""", "mobs=120")]
    [InlineData("""{"stats":{"__type":"Stats,Assembly","value":{"kills":120}}}""", "mobs=120")]
    [InlineData("""{"playerData":{"__type":"Player","value":{"level":{"__type":"int","value":5}}}}""", "auto:level=5")]
    [InlineData("""{"kills":{"boss":{"__type":"int","value":4}}}""", "auto:kills:boss=4")]
    [InlineData("""{"unlockedWeapons":{"__type":"List","value":["a","b"]}}""", "auto:set:weapons=2")]
    [InlineData("""{"unlockedWeapons":[{"__type":"string","value":"a"},{"__type":"string","value":"b"}]}""", "auto:set:weapons=2")]
    [InlineData("""[{"name":"kills","value":{"__type":"int","value":5}}]""", "mobs=5")]
    [InlineData("""{"__type":"Stat","name":"kills","value":5}""", "mobs=5")]
    [InlineData("""{"__type":"Stat","name":"kills","value":"5"}""", "mobs=5")]
    [InlineData("""{"enemy":{"__type":"Enemy","value":{"level":5}}}""", "")]
    [InlineData("""{"kills":{"value":120,"__type":"int"}}""", "")]
    public void Value_of_easy_save_takes_the_place_of_its_object(string content, string expected)
    {
        AssertReading(content, expected);
    }

    [Theory]
    [InlineData("{kills:120}", "mobs=120")]
    [InlineData("""{kills:{boss:4,},}""", "auto:kills:boss=4")]
    [InlineData("""{"kills":120,}""", "mobs=120")]
    [InlineData("""{"unlockedWeapons":[1,2,],}""", "auto:set:weapons=2")]
    [InlineData("""{"slots":{1:{"a":2},-2:3},"kills":120}""", "mobs=120")]
    [InlineData("// save\n{/* a */\"kills\":/* b */120 // c\n}\n// d", "mobs=120")]
    [InlineData("""{"kills":120,"a":NaN,"b":Infinity,"c":-Infinity,"deaths":NaN}""", "mobs=120")]
    [InlineData("""{"kills":{"11994460239"}}""", "mobs=11994460239")]
    [InlineData("""{"unlockedWeapons":[{"a"},{ "b" /* x */ }]}""", "auto:set:weapons=2")]
    [InlineData("""{NaN:3,true:4,kills:"5"}""", "mobs=5")]
    public void Tolerant_json_is_read(string content, string expected)
    {
        AssertReading(content, expected);
    }

    [Theory]
    [InlineData("{kills:120")]
    [InlineData("{kills:120}}")]
    [InlineData("{kills:120} x")]
    [InlineData("{kills:120}/* open")]
    [InlineData("{kills:120,x:\"open}")]
    [InlineData("{kills:120,x:word}")]
    [InlineData("{kills:120,x:1/*a*/2}")]
    [InlineData("{kills:120,x:[1,,]}")]
    [InlineData("{kills:120,x:[,]}")]
    [InlineData("{kills:120,x:{,}}")]
    [InlineData("{kills:120,x:{\"a\",}}")]
    [InlineData("{kills:120,{\"a\"}:1}")]
    [InlineData("{kills:120,x:{{\"a\"}}}")]
    [InlineData("{kills:120,x:NaNa}")]
    [InlineData("{kills:120,'x':1}")]
    public void Tolerant_json_that_does_not_close_correctly_is_refused_whole(string content)
    {
        AssertReading(content, "");
    }

    [Fact]
    public void Tolerant_json_has_the_same_depth_limit()
    {
        static string Deep(int levels) => string.Concat(Enumerable.Repeat("{a:", levels - 1)) + "{kills:1}" + new string('}', levels - 1);

        AssertReading(Deep(64), "mobs=1");
        AssertReading(Deep(65), "");
    }

    [Fact]
    public void Tolerant_json_is_read_inside_a_layer()
    {
        AssertExpected(Reader.Read(Gzip(Utf8(Loose))), "auto:level=5, mobs=120");
        AssertExpected(Reader.Read(Base64(Utf8(Loose))), "auto:level=5, mobs=120");
    }

    public static TheoryData<string> Shapes() => new() { "json", "loose", "easy save", "xml", "ini" };

    [Theory]
    [MemberData(nameof(Shapes))]
    public void Each_new_number_gives_the_same_measure_in_every_shape(string shape)
    {
        var numbers = new (string Name, long Value)[]
        {
            ("moneyMade", 900), ("totalCrafts", 12), ("handsPlayed", 30), ("prestigeLevel", 2), ("lifetimeKills", 120),
            ("playerLevel", 14), ("highestWave", 21), ("bestScore", 5000), ("maxFloorReached", 9),
        };
        var content = shape switch
        {
            "json" => "{" + string.Join(',', numbers.Select(number => $"\"{number.Name}\":{number.Value}")) + "}",
            "loose" => "{" + string.Join(',', numbers.Select(number => $"{number.Name}:{{\"{number.Value}\"}}")) + ",}",
            "easy save" => "{" + string.Join(',', numbers.Select(number => $"\"{number.Name}\":{{\"__type\":\"int\",\"value\":{number.Value}}}")) + "}",
            "xml" => "<save>" + string.Concat(numbers.Select(number => $"<{number.Name}>{number.Value}</{number.Name}>")) + "</save>",
            _ => string.Concat(numbers.Select(number => $"{number.Name}={number.Value}\n")),
        };

        AssertReading(content, "auto:best:floor=9, auto:best:score=5000, auto:best:wave=21, auto:crafted=12, auto:hands=30, "
            + "auto:level=14, auto:money=900, auto:rebirths=2, mobs=120");
    }

    [Theory]
    [InlineData("""{"unlockedWeapons":["a","b","c"],"foundSecrets":{"x":true}}""")]
    [InlineData("""{unlockedWeapons:["a","b","c",],foundSecrets:{x:true,},}""")]
    [InlineData("""{"unlockedWeapons":{"__type":"l","value":["a","b","c"]},"foundSecrets":{"__type":"d","value":{"x":true}}}""")]
    public void Each_collection_gives_the_same_measure_in_every_json_shape(string content)
    {
        AssertReading(content, "auto:set:secrets=1, auto:set:weapons=3");
    }

    [Fact]
    public void Save_shaped_as_easy_save_3_gives_its_progress()
    {
        const string save = """
            {
              "playerData" : { "__type" : "PlayerData,Assembly-CSharp", "value" : {
                "lifetimeKills" : "1500", "moneyEarned" : {"11994460239"}, "xpEarned" : "90000",
                "highestWave" : 42, "level" : 17,
                "slots" : { 1 : "a", 2 : "b" },
                "unlockedWeapons" : ["sword","bow","sword"]
              } }
            }
            """;

        AssertReading(save, "auto:best:wave=42, auto:experience=90000, auto:level=17, auto:money=11994460239, "
            + "auto:set:weapons=2, mobs=1500");
    }

    [Fact]
    public void Dictionary_orders_percentage_level_marks_totals_and_collections()
    {
        var keys = CounterVocabulary.Keys.ToList();

        Assert.Equal(["completion", "auto:level", "auto:best:wave", "auto:best:round", "auto:best:floor", "auto:best:stage",
            "auto:best:level", "auto:best:score", "auto:best:combo", "mobs"], keys.Take(10));
        Assert.Equal(17, keys.Count(key => key.StartsWith("auto:set:", StringComparison.Ordinal)));
        Assert.All(keys.TakeLast(17), key => Assert.StartsWith("auto:set:", key));
        Assert.True(keys.IndexOf("auto:hands") > keys.IndexOf("auto:flown:main"));
        Assert.True(keys.IndexOf("auto:rebirths") > keys.IndexOf("auto:hands"));
        Assert.All(keys, key => Assert.True(key.Length <= SaveMetric.MaxKeyLength && MetricLadders.All.ContainsKey(key), key));
    }

    [Theory]
    [InlineData("auto:level", "5,10,15", "20,30", "40,50", "75", "100", null)]
    [InlineData("auto:best:wave", "5,10,15", "20,30", "40,50", "75", "100", null)]
    [InlineData("auto:best:round", "5,10,15", "20,30", "40,50", "75", "100", null)]
    [InlineData("auto:best:floor", "5,10,15", "20,30", "40,50", "75", "100", null)]
    [InlineData("auto:best:stage", "5,10,15", "20,30", "40,50", "75", "100", null)]
    [InlineData("auto:best:level", "5,10,15", "20,30", "40,50", "75", "100", null)]
    [InlineData("auto:best:combo", "10,25,50", "75,100", "150,200", "300", "500", null)]
    [InlineData("auto:best:score", "100,1000,10000", "50000,100000", "500000,1000000", "10000000", "100000000", "1000000000")]
    [InlineData("auto:set:weapons", "1,3,5", "10,15", "25,40", null, null, null)]
    [InlineData("auto:set:documents", "1,3,5", "10,15", "25,40", null, null, null)]
    public void Marks_level_and_collections_have_fixed_targets(
        string key, string easy, string medium, string hard, string? epic, string? legendary, string? unique)
    {
        var ladder = MetricLadders.All[key];
        var expected = new[] { easy, medium, hard, epic, legendary, unique }.SelectMany((targets, difficulty) =>
            (targets?.Split(',') ?? []).Select(target => ((AchievementDifficulty)difficulty, long.Parse(target))));

        Assert.True(ladder.FixedTargets);
        Assert.Equal(expected, ladder.Steps);
    }

    private const string EasySave = """
        {
          "playerData" : { "__type" : "PlayerData,Assembly-CSharp", "value" : {
            "lifetimeKills" : "1500", "moneyEarned" : {"11994460239"}, "xpEarned" : "90000",
            "highestWave" : 42, "level" : 17,
            "slots" : { 1 : "a", 2 : "b" },
            "heroName" : "Zyxqua",
            "unlockedWeapons" : ["Zyxqua","bow","Zyxqua"]
          } }
        }
        """;

    private const string EasySaveProgress =
        "auto:best:wave=42, auto:experience=90000, auto:level=17, auto:money=11994460239, auto:set:weapons=2, mobs=1500";

    [Theory]
    [InlineData("gzip")]
    [InlineData("zlib")]
    [InlineData("base64")]
    [InlineData("utf-16")]
    [InlineData("base64 of gzip")]
    [InlineData("xor 1")]
    [InlineData("xor 8")]
    [InlineData("xor 16")]
    public void Easy_save_is_read_inside_each_layer_and_no_text_leaves(string layer)
    {
        var content = Utf8(EasySave);
        content = layer switch
        {
            "gzip" => Gzip(content),
            "zlib" => Zlib(content),
            "base64" => Base64(content),
            "utf-16" => Utf16(content),
            "base64 of gzip" => Base64(Gzip(content)),
            "xor 1" => Xor(content, "K"),
            "xor 8" => Xor(content, "Zr9!qLm2"),
            _ => Xor(content, "Zr9!qLm2Wx7#pTv4"),
        };

        var reading = Reader.Read(content);

        AssertExpected(reading, EasySaveProgress);
        Assert.DoesNotContain(PlayerName, JsonSerializer.Serialize(reading), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void File_cut_at_any_position_is_refused_whole(bool strict)
    {
        var content = Utf8(strict
            ? """{"stats":{"__type":"S","value":{"kills":"15","level":3,"unlockedWeapons":["a","b"]}}}"""
            : "{stats:{kills:\"15\",/* c */level:3,money:{\"9\"},x:NaN,unlockedWeapons:[\"a\",\"b\",],}, // d\n}");
        Assert.NotNull(Reader.Read(content));

        for (var length = 0; length < content.Length; length++)
        {
            var reading = Reader.Read(content.AsMemory(0, length));

            Assert.True(reading is null, $"Cut at {length}: {JsonSerializer.Serialize(reading)}");
        }
    }

    [Fact]
    public void Changed_and_random_bytes_give_no_error()
    {
        var random = new Random(11);
        const string marks = "{}[]:,\"/*\\ aN-1\n";
        var original = Utf8(EasySave);
        for (var round = 0; round < 3000; round++)
        {
            var content = original.ToArray();
            for (var change = random.Next(1, 6); change > 0; change--)
            {
                content[random.Next(content.Length)] = round % 2 == 0 ? (byte)marks[random.Next(marks.Length)] : (byte)random.Next(256);
            }

            var reading = Reader.Read(content);

            Assert.DoesNotContain(reading?.Metrics.Keys ?? [], key => !MetricLadders.All.ContainsKey(key));
        }
    }

    [Theory]
    [InlineData("007", "mobs=7")]
    [InlineData("0000000000012", "mobs=12")]
    [InlineData("00000000000012", "")]
    [InlineData("+12", "")]
    [InlineData("12 ", "")]
    [InlineData("\u0661\u0662", "")]
    [InlineData("\uFF11\uFF12", "")]
    [InlineData("NaN", "")]
    public void Only_plain_digits_in_a_text_are_a_number(string text, string expected)
    {
        AssertReading($$"""{"kills":"{{text}}"}""", expected);
    }

    [Theory]
    [InlineData("""{"bestWaveEver":4,"highestWaveEver":6,"bestWave":9}""", "auto:best:wave=6")]
    [InlineData("""{"lifetimeKills":9,"killsEver":8,"kills":5,"enemiesKilled":3,"deaths":2}""", "deaths=2")]
    [InlineData("""{"levels":[{"bestScore":5},{"bestScore":9}]}""", "auto:best:score=9")]
    [InlineData("""{"players":[{"level":5},{"level":9}],"level":2}""", "auto:level=2")]
    public void Grade_is_decided_before_the_largest_or_the_ambiguity(string content, string expected)
    {
        AssertReading(content, expected);
    }

    // The precisions of 23/12/2026, after the review.
    [Theory]
    [InlineData(64, false)]
    [InlineData(4 * 1024 * 1024, false)]
    [InlineData(4 * 1024 * 1024, true)]
    public void Long_name_still_refuses_what_is_under_it(int length, bool xml)
    {
        var name = "settings_" + new string('a', length);

        AssertReading(xml ? $"<save><{name}><kills>5</kills></{name}></save>" : "{\"" + name + "\":{\"__type\":1,\"value\":{\"kills\":5}}}", "");
    }

    [Theory]
    [InlineData("""{"kills":3,"itemsCrafted":50,"crafts":10}""", "auto:crafted=50, mobs=3")]
    [InlineData("""{"moneyEarned":50,"moneyMade":10}""", "auto:money=50")]
    [InlineData("""{"moneyEarned":50,"lifetimeMoneyMade":10}""", "auto:money=50")]
    [InlineData("""{"totalMoneyMade":10,"totalMoneyMadeEver":50}""", "auto:money=50")]
    [InlineData("""{"lifetimeKills":{"boss":9},"bossKills":4}""", "auto:kills:boss=9")]
    [InlineData("""{"kills":5,"lifetimeEnemiesKilled":900}""", "mobs=900")]
    [InlineData("""{"lifetimeKills":9,"lifetimeEnemiesKilled":8}""", "mobs=9")]
    public void A_new_word_never_beats_a_measure_that_was_already_read(string content, string expected)
    {
        AssertReading(content, expected);
    }

    [Theory]
    [InlineData("""{"run":{"highestStreak":12,"collectedCards":["a","b","c"],"kills":5}}""", "")]
    [InlineData("""{"runs":{"kills":5}}""", "")]
    [InlineData("""{"highest":{"kills":50}}""", "")]
    [InlineData("<save><run><kills>5</kills></run></save>", "")]
    [InlineData("[run]\nkills=5\n", "")]
    [InlineData("""{"highestWave":{"__type":"int","value":42}}""", "auto:best:wave=42")]
    public void Nothing_under_one_run_or_a_mark_counts(string content, string expected)
    {
        AssertReading(content, expected);
    }

    [Theory]
    [InlineData("""<save><enemy name="hero"><level>5</level></enemy></save>""", "")]
    [InlineData("""<save><enemy name="player" level="5"/></save>""", "")]
    [InlineData("""<save><player name="Ana"><level>5</level></player></save>""", "auto:level=5")]
    [InlineData("""<save><player name="Ana" level="5"/></save>""", "auto:level=5")]
    [InlineData("<plist><dict><key>player</key><dict><key>level</key><integer>5</integer></dict></dict></plist>", "auto:level=5")]
    [InlineData("""<save><object name="player"><level>5</level></object></save>""", "auto:level=5")]
    [InlineData("""<save><object name="enemy"><level>5</level></object></save>""", "")]
    [InlineData("<array><dict><key>level</key><integer>5</integer></dict></array>", "")]
    [InlineData("<array level=\"5\"/>", "")]
    public void Tag_of_xml_has_to_be_a_container_for_a_level(string content, string expected)
    {
        AssertReading(content, expected);
    }

    [Theory]
    [InlineData("""[{"__type":"Weapon","id":1,"value":50},{"__type":"Weapon","id":2,"value":50}]""", "2")]
    [InlineData("""[{"__type":"Weapon","value":50,"id":1},{"__type":"Weapon","value":50,"id":2}]""", "2")]
    [InlineData("""[{"__type":"Weapon","value":{"damage":1},"name":"a"},{"__type":"Weapon","value":7,"name":"b"}]""", "2")]
    [InlineData("""[{"__type":"string","value":"a"},{"__type":"string","value":"b"},{"__type":"string","value":"a"}]""", "2")]
    [InlineData("""[{"__type":"w","value":{"__type":"string","value":"a"}},{"__type":"string","value":"b"}]""", "2")]
    [InlineData("""{"sword":{"__type":"bool","value":true},"bow":{"__type":"bool","value":false}}""", "1")]
    public void Own_id_of_an_object_comes_before_the_value_of_easy_save(string list, string count)
    {
        AssertReading($$"""{"unlockedWeapons":{{list}}}""", $"auto:set:weapons={count}");
    }

    [Fact]
    public void What_the_rewriting_adds_counts_for_the_size_limit()
    {
        // 190 000 keys without quotes add 380 000 bytes to a text just under 32 MB.
        static byte[] Save(int size)
        {
            var text = new StringBuilder("{kills:1,");
            text.Insert(text.Length, "a:0,", 190_000).Append("x:\"");
            return Gzip(Utf8(text.Append('a', size - text.Length - 2).Append("\"}").ToString()));
        }

        AssertExpected(Reader.Read(Save(20 * 1024 * 1024)), "mobs=1");
        AssertExpected(Reader.Read(Save((32 * 1024 * 1024) - 1000)), "");
    }

    [Fact]
    public void Reading_of_saves_is_redone()
    {
        Assert.Equal(6, SaveReaderCatalog.Revision);
    }

    private const string Loose = "{stats:{kills:120,},level:5}";

    private static void AssertReading(string content, string expected) => AssertExpected(Reader.Read(Utf8(content)), expected);

    private static void AssertExpected(SaveReading? reading, string expected) =>
        Assert.Equal(expected, string.Join(", ", (reading?.Metrics.Select(metric => $"{metric.Key}={metric.Value}") ?? [])
            .Order(StringComparer.Ordinal)));
}
