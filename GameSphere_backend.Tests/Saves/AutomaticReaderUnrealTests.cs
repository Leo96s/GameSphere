#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Saves.Readers;
using GameSphere_backend.Features.Saves.Readers.Automatic;
using Xunit;
using static GameSphere_backend.Tests.Saves.AutomaticSamples;
using static GameSphere_backend.Tests.Saves.Gvas;

namespace GameSphere_backend.Tests.Saves;

/// <summary>Saves of Unreal Engine (GVAS), with the same rules as the other formats. Every save is invented.</summary>
public sealed class AutomaticReaderUnrealTests
{
    private static readonly AutomaticReader Reader = new(TimeSpan.FromMinutes(1));

    private const string SameAsGvas = """
        {
          "totalKills": 120, "playerLevel": 17, "highestWave": 42, "moneyEarned": "11994460239",
          "unlockedWeapons": ["sword", "bow", "sword"], "foundSecrets": [1, 2, 3], "discoveredAreas": {"a": true, "b": false},
          "collectedSkins": [{"id": 1}, {"id": 2}], "counters": [{"name": "deaths", "value": 7}],
          "Kills": {"boss": 4}, "player": {"level": 17}, "enemy": {"level": 99}, "friends": {"jumps": 5}
        }
        """;

    private const string SameAsGvasProgress =
        "auto:best:wave=42, auto:kills:boss=4, auto:level=17, auto:money=11994460239, auto:set:areas=1, auto:set:secrets=3, "
        + "auto:set:skins=2, auto:set:weapons=2, deaths=7, mobs=120";

    private static byte[] SameSave() => Save(
        Int("totalKills", 120),
        Int("playerLevel", 17),
        Int("highestWave", 42),
        Str("moneyEarned", "11994460239"),
        Array("unlockedWeapons", "StrProperty", Text("sword"), Text("bow"), Text("sword")),
        Set("foundSecrets", "IntProperty", 0, Number(1), Number(2), Number(3)),
        Map("discoveredAreas", "NameProperty", "BoolProperty", (Text("a"), [1]), (Text("b"), [0])),
        Structs("collectedSkins", [Int("id", 1)], [Int("id", 2)]),
        Structs("counters", [Name("name", "deaths"), Int("value", 7)]),
        Map("Kills", "StrProperty", "IntProperty", (Text("boss"), Number(4))),
        Struct("player", Int("level", 17)),
        Struct("enemy", Int("level", 99)),
        Struct("friends", Int("jumps", 5)));

    [Fact]
    public void Same_save_gives_the_same_measures_in_json_and_gvas()
    {
        AssertExpected(Reader.Read(Utf8(SameAsGvas)), SameAsGvasProgress);
        AssertExpected(Reader.Read(SameSave()), SameAsGvasProgress);
        Assert.Equal(AutomaticReader.Id, Reader.Read(SameSave())!.ReaderId);
    }

    [Theory]
    [InlineData("plain")]
    [InlineData("gzip")]
    [InlineData("zlib")]
    [InlineData("base64")]
    public void Save_is_read_inside_the_known_layers(string layer)
    {
        var save = SameSave();
        AssertExpected(Reader.Read(layer switch
        {
            "gzip" => Gzip(save),
            "zlib" => Zlib(save),
            "base64" => Base64(save),
            _ => save,
        }), SameAsGvasProgress);
    }

    [Theory]
    [InlineData(2, 503, 0, 3, true)]
    [InlineData(2, 522, 0, 3, true)]
    [InlineData(3, 522, 1000, 3, true)]
    [InlineData(3, 522, 1009, 3, true)]
    [InlineData(3, 522, 1010, 3, true)]
    [InlineData(3, 522, 1011, 3, false)]
    [InlineData(3, 522, 1012, 3, false)]
    [InlineData(3, 522, 1017, 3, false)]
    [InlineData(3, 522, 999, 3, false)]
    [InlineData(1, 522, 0, 3, false)]
    [InlineData(4, 522, 1009, 3, false)]
    [InlineData(2, 502, 0, 3, false)]
    [InlineData(2, 523, 0, 3, false)]
    [InlineData(3, 522, 1009, 2, false)]
    public void Only_the_versions_of_unreal_4_and_5_until_5_3_are_read(int version, int ue4, int ue5, int customFormat, bool read)
    {
        AssertExpected(Reader.Read(Save(version, ue4, ue5, customFormat, Int("kills", 3))), read ? "mobs=3" : "");
    }

    [Fact]
    public void Every_type_of_number_counts()
    {
        AssertExpected(Reader.Read(Save(
            Int8("kills", 1), Int16("deaths", 2), Int("jumps", 3), Int64("moneyEarned", 4), UInt16("coinsEarned", 5),
            UInt32("goldEarned", 6), UInt64("xpEarned", 7), Float("chestsOpened", 8.5f), Double("missionsCompleted", 9.5),
            Byte("headshots", 10))),
            "auto:chests=8, auto:coins=5, auto:experience=7, auto:gold=6, auto:headshots=10, auto:missions=9, "
            + "auto:money=4, deaths=2, jumps=3, mobs=1");
    }

    [Fact]
    public void Numbers_that_are_not_a_number_are_left_out()
    {
        AssertExpected(Reader.Read(Save(
            Float("kills", float.NaN), Double("deaths", double.PositiveInfinity), Double("jumps", double.NegativeInfinity),
            Int("coinsEarned", -1), Bool("goldEarned", true), Int("gems_", 2))), "");
        AssertExpected(Reader.Read(Save(Float("kills", float.NaN), Int("deaths", 2))), "deaths=2");
    }

    [Fact]
    public void Texts_and_enums_name_pairs_and_keep_only_what_is_after_the_last_colons()
    {
        AssertExpected(Reader.Read(Save(
            Structs("counters",
                [Enum("name", "EStat", "EStat::kills"), Int("value", 5)],
                [EnumByte("name", "EStat", "EStat::deaths"), Int("value", 6)],
                [Str("name", "jumps"), Str("value", "7")]),
            Array("unlockedWeapons", "EnumProperty", Text("EWeapon::Sword"), Text("Sword"), Text("EWeapon::Bow")),
            Array("unlockedSkins", "ByteProperty", Text("ESkin::Red"), Text("ESkin::Blue")),
            Map("Kills", "EnumProperty", "IntProperty", (Text("EKind::boss"), Number(4))))),
            "auto:kills:boss=4, auto:set:skins=2, auto:set:weapons=2, deaths=6, jumps=7, mobs=5");
    }

    [Fact]
    public void Texts_in_utf_16_and_empty_texts_are_read()
    {
        AssertExpected(Reader.Read(Save(
            Str("title", "Coração"), Str("empty", ""), Array("unlockedWeapons", "StrProperty", Text("Lança"), Text("Lança"), Text("Arco"))
        )), "auto:set:weapons=2");
    }

    [Fact]
    public void Lists_of_bytes_and_numbers_count_by_their_name()
    {
        AssertExpected(Reader.Read(Save(
            Array("unlockedWeapons", "ByteProperty", [1], [2], [2]),
            Array("foundSecrets", "BoolProperty", [1], [1], [0]),
            Array("discoveredAreas", "FloatProperty"))), "auto:set:areas=0, auto:set:secrets=2");
    }

    [Fact]
    public void Binary_structs_unknown_types_and_lists_of_bytes_do_not_stop_the_rest()
    {
        var image = Enumerable.Repeat(new byte[] { 0 }, 300_000).ToArray();
        AssertExpected(Reader.Read(Save(
            RawStruct("Location", "Vector", new byte[24]),
            RawStruct("When", "DateTime", BitConverter.GetBytes(638_000_000_000_000_000L)),
            RawStruct("Unique", "Guid", Enumerable.Repeat((byte)0xAB, 16).ToArray()),
            Property("Title", "TextProperty", [1, 2, 3, 4, 5]),
            Property("Owner", "ObjectProperty", Text("/Game/Invented")),
            Array("Thumbnail", "ByteProperty", image),
            Array("Points", "StructProperty", new byte[7]),
            Array("Things", "ObjectProperty", Text("/Game/Invented")),
            Set("Placed", "StructProperty", 0, List(Int("kills", 99))),
            Property("Wrong", "IntProperty", new byte[3]),
            Int("kills", 3))), "mobs=3");
    }

    [Fact]
    public void Nothing_of_a_struct_that_is_not_a_list_of_properties_stays()
    {
        AssertExpected(Reader.Read(Save(
            RawStruct("first", "Invented", Join(List(Int("kills", 3)), [0])),
            RawStruct("second", "Invented", Int("deaths", 4)),
            RawStruct("third", "Invented", Join(Int("jumps", 4), Number(1000))),
            Struct("fourth", Int("coinsEarned", 5)))), "auto:coins=5");
    }

    [Fact]
    public void Lists_and_maps_with_something_wrong_are_skipped_whole()
    {
        AssertExpected(Reader.Read(Save(
            Set("unlockedWeapons", "IntProperty", 1, Number(1)),
            Map("discoveredAreas", "NameProperty", "BoolProperty", 1, (Text("a"), [1])),
            // An element more than the content has, and a byte more than the elements take.
            Property("foundSecrets", "ArrayProperty", Join(Number(2), Number(1)), Text("IntProperty")),
            Property("unlockedSkins", "ArrayProperty", Join(Number(1), Number(1), [0]), Text("IntProperty")),
            Property("collectedCards", "ArrayProperty", Join(Number(-1), Number(1)), Text("IntProperty")),
            Map("Kills", "StructProperty", "IntProperty", (List(), Number(4))),
            Map("Deaths", "StrProperty", "ObjectProperty", (Text("boss"), Text("x"))),
            Property("Jumps", "MapProperty", Join(Number(0), Number(1), Text("boss"), Number(4), [0]), Join(Text("StrProperty"), Text("IntProperty"))),
            Int("coinsEarned", 5))), "auto:coins=5");
    }

    [Fact]
    public void Maps_take_numbers_as_keys_and_structs_as_values()
    {
        AssertExpected(Reader.Read(Save(
            Map("slots", "IntProperty", "StructProperty", (Number(1), List(Int("kills", 3))), (Number(2), List(Int("deaths", 4)))),
            Map("player", "NameProperty", "StructProperty", (Text("Ana"), List(Int("level", 8)))))),
            // A key that is not a container keeps the level out.
            "deaths=4, mobs=3");
        AssertExpected(Reader.Read(Save(Map("player", "NameProperty", "IntProperty", (Text("level"), Number(8))))), "auto:level=8");
    }

    [Theory]
    [InlineData("Kills_10_37409B1E4C2A4F0D9A1B2C3D4E5F6A7B", "mobs=3")]
    [InlineData("Kills_2_0123456789abcdef0123456789abcdef", "mobs=3")]
    [InlineData("Kills_10_37409B1E4C2A4F0D9A1B2C3D4E5F6A7", "")]
    [InlineData("Kills_10_37409B1E4C2A4F0D9A1B2C3D4E5F6A7G", "")]
    [InlineData("Kills_x_37409B1E4C2A4F0D9A1B2C3D4E5F6A7B", "")]
    [InlineData("Kills__37409B1E4C2A4F0D9A1B2C3D4E5F6A7B", "")]
    public void Suffix_of_blueprint_names_is_removed(string name, string expected)
    {
        AssertExpected(Reader.Read(Save(Int(name, 3))), expected);
    }

    [Fact]
    public void Error_in_the_properties_of_the_root_refuses_the_whole_file()
    {
        var good = Int("kills", 3);
        var noEnd = Join(Number(3), "abc"u8.ToArray());
        byte[][] wrong =
        [
            Property("x", "IntProperty", Number(1), size: -1),
            Property("x", "IntProperty", Number(1), size: 1000),
            Join(noEnd, Text("IntProperty"), Number(4), Number(0), [0], Number(1)),
            Property("x", "StrProperty", noEnd),
            Property("x", "NameProperty", Number(int.MinValue)),
            Join(Number(1000)),
        ];
        foreach (var property in wrong)
        {
            AssertExpected(Reader.Read(Join(Header(), good, property, List())), "");
        }

        AssertExpected(Reader.Read(Join(Header(), good)), "");
        AssertExpected(Reader.Read(Join(Header(), good, List())), "mobs=3");
        AssertExpected(Reader.Read(Join(Header(), good, List(), [1, 2, 3])), "mobs=3");
    }

    [Theory]
    [InlineData("cachedPlayerInfo")]
    [InlineData("CachedData")]
    public void What_is_cached_of_other_people_gives_nothing(string name)
    {
        AssertExpected(Reader.Read(Save(Struct(name, Int("kills", 3), Int("level", 4)), Int("jumps", 2))), "jumps=2");
        AssertExpected(Reader.Read(Utf8($$"""{"{{name}}":{"kills":3,"unlockedWeapons":["a"]},"jumps":2}""")), "jumps=2");
    }

    [Fact]
    public void Menu_notices_and_levels_inside_lists_give_nothing()
    {
        AssertExpected(Reader.Read(Save(
            Array("seenTutorials", "StrProperty", Text("a")),
            Array("readMessages", "StrProperty", Text("a")),
            Array("seenWeapons", "StrProperty", Text("a")),
            Structs("players", [Int("level", 5)]),
            Structs("player", [Int("playerLevel", 6)]))), "");
    }

    [Theory]
    [InlineData("metNPCs", "auto:set:people")]
    [InlineData("visitedNpcs", "auto:set:people")]
    [InlineData("foundNpc", "auto:set:people")]
    [InlineData("discoveredPeople", "auto:set:people")]
    [InlineData("people_met", "auto:set:people")]
    [InlineData("seenDocuments", "auto:set:documents")]
    [InlineData("readBooks", "auto:set:documents")]
    [InlineData("NotesRead", "auto:set:documents")]
    [InlineData("documentsSeen", "auto:set:documents")]
    [InlineData("unlockedPeople", null)]
    [InlineData("collectedNpcs", null)]
    [InlineData("metWeapons", null)]
    [InlineData("seenNpcs", null)]
    [InlineData("readWeapons", null)]
    [InlineData("seenItems", null)]
    [InlineData("people", null)]
    [InlineData("seenFoundDocuments", null)]
    public void People_and_seen_or_read_documents_are_collections(string name, string? key)
    {
        var expected = key is null ? "" : $"{key}=2";

        AssertExpected(Reader.Read(Utf8($$"""{"{{name}}":["a","b"]}""")), expected);
        AssertExpected(Reader.Read(Save(Array(name, "NameProperty", Text("a"), Text("b")))), expected);
    }

    [Fact]
    public void People_are_at_the_end_of_the_dictionary_with_the_scale_of_the_collections()
    {
        Assert.Equal("auto:set:people", CounterVocabulary.Keys[^1]);
        Assert.Equal(MetricLadders.All["auto:set:weapons"], MetricLadders.All["auto:set:people"]);
    }

    [Fact]
    public void No_name_or_text_of_the_save_leaves_the_reader()
    {
        var reading = Reader.Read(Save(
            Str("playerName", PlayerName), Struct(PlayerName, Int("kills", 3)), Array("unlockedWeapons", "StrProperty", Text(PlayerName))));

        Assert.NotNull(reading);
        Assert.DoesNotContain(PlayerName, JsonSerializer.Serialize(reading), StringComparison.OrdinalIgnoreCase);
    }

    private static byte[] Indexed(string name, int index, int value) => Property(name, "IntProperty", Number(value), index: index);

    [Fact]
    public void Static_array_gives_no_measure_of_its_name()
    {
        AssertExpected(Reader.Read(Save(Indexed("Kills", 2, 7))), "");
        AssertExpected(Reader.Read(Save(Indexed("Kills", 0, 7), Indexed("Kills", 1, 7))), "");
        AssertExpected(Reader.Read(Save(Indexed("Kills", 1, 7), Indexed("Kills", 0, 7), Int("deaths", 2))), "deaths=2");
        var player = Property("player", "StructProperty", List(Int("level", 50)), Join(Text("Invented"), new byte[16]), index: 3);
        AssertExpected(Reader.Read(Save(player, Int("jumps", 4))), "jumps=4");
        AssertExpected(Reader.Read(Save(Struct("stats", Indexed("kills", 0, 7), Indexed("kills", 1, 8), Int("deaths", 2)))), "deaths=2");
        AssertExpected(Reader.Read(Save(Structs("counters", [Indexed("kills", 1, 7), Int("deaths", 2)]))), "deaths=2");
        AssertExpected(Reader.Read(Save(Map("slots", "IntProperty", "StructProperty",
            (Number(1), List(Indexed("kills", 1, 7), Int("deaths", 2)))))), "deaths=2");
        // Only of the same block.
        AssertExpected(Reader.Read(Save(Int("kills", 3), Struct("stats", Indexed("kills", 1, 7)))), "mobs=3");
    }

    [Fact]
    public void Blueprint_names_with_other_suffixes_are_other_properties()
    {
        const string first = "Kills_1_0123456789ABCDEF0123456789ABCDEF";
        const string second = "Kills_2_0123456789ABCDEF0123456789ABCDEF";

        AssertExpected(Reader.Read(Save(Int(first, 7), Int(second, 7))), "mobs=7");
        AssertExpected(Reader.Read(Save(Int(first, 7), Int(second, 8), Int("deaths", 2))), "deaths=2");
        AssertExpected(Reader.Read(Save(Indexed(first, 1, 7), Int(second, 8))), "mobs=8");
    }

    [Theory]
    [InlineData("ArrayProperty")]
    [InlineData("SetProperty")]
    public void Lists_of_numeric_bytes_are_always_skipped(string type)
    {
        static byte[] Bytes(string name, string type, int count) => Property(name, type,
            Join(type == "SetProperty" ? Number(0) : [], Number(count), new byte[count]), Text("ByteProperty"));

        AssertExpected(Reader.Read(Save(Int("kills", 3), Bytes("exploredMap", type, 262_144))), "mobs=3");
        AssertExpected(Reader.Read(Save(Bytes("unlockedWeapons", type, 3))), "");
        AssertExpected(Reader.Read(Save(Bytes("unlockedWeapons", type, 0))), "auto:set:weapons=0");
        var names = Join(type == "SetProperty" ? Number(0) : [], Number(2), Text("EWeapon::Sword"), Text("EWeapon::Bow"));
        AssertExpected(Reader.Read(Save(Property("unlockedWeapons", type, names, Text("ByteProperty")))), "auto:set:weapons=2");
    }

    [Theory]
    [InlineData("""{"foundNotes":["a","b","c"],"readNotes":["a"]}""", "auto:set:documents=3")]
    [InlineData("""{"readNotes":["a"],"discoveredBooks":["a","b"]}""", "auto:set:documents=2")]
    [InlineData("""{"seenDocuments":["a"],"foundNotes":["a","b"]}""", "auto:set:documents=2")]
    [InlineData("""{"readNotes":["a"]}""", "auto:set:documents=1")]
    public void Seen_and_read_never_void_the_other_documents(string content, string expected)
    {
        AssertExpected(Reader.Read(Utf8(content)), expected);
    }

    [Theory]
    [InlineData("ArrayProperty")]
    [InlineData("SetProperty")]
    public void Empty_names_of_a_list_are_not_written(string type)
    {
        byte[] List_(string inner, params string[] values) => Property("unlockedWeapons", type,
            Join([type == "SetProperty" ? Number(0) : [], Number(values.Length), .. values.Select(Text)]), Text(inner));

        AssertExpected(Reader.Read(Save(List_("NameProperty", "None", "None", "None"))), "auto:set:weapons=0");
        AssertExpected(Reader.Read(Save(List_("NameProperty", "None", "Sword"))), "auto:set:weapons=1");
        AssertExpected(Reader.Read(Save(List_("StrProperty", "None", "Sword"))), "auto:set:weapons=2");
        AssertExpected(Reader.Read(Save(List_("EnumProperty", "EWeapon::None", "EWeapon::Sword"))), "auto:set:weapons=2");
    }

    [Fact]
    public void Ignored_utf_16_texts_are_not_converted()
    {
        var header = Header()[..^Text("/Script/Invented.InventedSave").Length];
        // Without zero bytes, so that the file is not taken for UTF-16 text.
        var name = Text(new string('\u03A9', 3 * 1024 * 1024));
        var inner = Property("stats", "StructProperty", List(Int("kills", 3)), Join(name, new byte[16]));
        var content = Join(header, name, List(inner), new byte[4]);
        var reader = new AutomaticReader(TimeSpan.FromMinutes(1));
        var before = GC.GetAllocatedBytesForCurrentThread();

        AssertExpected(reader.Read(content), "mobs=3");

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(allocated < 1024 * 1024, $"Allocated {allocated} bytes.");
    }

    [Fact]
    public void Large_utf_16_text_counts_only_once_for_the_size_limit()
    {
        // 14 MB when decompressed and 14 MB of JSON: within the 32 MB only if the text counts once.
        var content = Gzip(Save(Int("kills", 3), Str("description", new string('\u03A9', 7_000_000))));

        AssertExpected(Reader.Read(content), "mobs=3");
    }

    [Fact]
    public void Only_enums_are_cut_at_the_colons()
    {
        AssertExpected(Reader.Read(Save(Array("unlockedWeapons", "StrProperty", Text("a::x"), Text("b::x")))), "auto:set:weapons=2");
        AssertExpected(Reader.Read(Save(Array("unlockedWeapons", "NameProperty", Text("a::x"), Text("b::x")))), "auto:set:weapons=2");
        AssertExpected(Reader.Read(Save(Structs("counters", [Str("name", "x::kills"), Int("value", 3)]))), "");
        AssertExpected(Reader.Read(Save(Structs("counters", [Name("name", "x::kills"), Int("value", 3)]))), "");
        AssertExpected(Reader.Read(Utf8("""{"counters":[{"name":"x::kills","value":3}]}""")), "");
        AssertExpected(Reader.Read(Save(Map("Kills", "NameProperty", "IntProperty", (Text("x::boss"), Number(4))))), "");
        AssertExpected(Reader.Read(Save(Map("Kills", "EnumProperty", "IntProperty", (Text("x::boss"), Number(4))))), "auto:kills:boss=4");
    }

    private static void AssertExpected(SaveReading? reading, string expected) =>
        Assert.Equal(expected, string.Join(", ", (reading?.Metrics.Select(metric => $"{metric.Key}={metric.Value}") ?? [])
            .Order(StringComparer.Ordinal)));
}
