#nullable enable

using System;
using System.Linq;
using GameSphere_backend.Features.Saves.Readers;
using GameSphere_backend.Features.Saves.Readers.Automatic;
using Xunit;
using static GameSphere_backend.Tests.Saves.Gvas;

namespace GameSphere_backend.Tests.Saves;

/// <summary>
/// Unreal saves written by hand in hexadecimal from the rules of the plan, so that a mistake shared by the test writer
/// and the reader does not go unnoticed, and the cases that the writer cannot make.
/// </summary>
public sealed class AutomaticReaderUnrealIndependentTests
{
    private static readonly AutomaticReader Reader = new(TimeSpan.FromMinutes(1));

    // Texts: int32 length with the final zero, then the characters.
    private const string None = "05000000 4E6F6E6500";
    private const string IntType = "0C000000 496E7450726F706572747900";
    private const string BoolType = "0D000000 426F6F6C50726F706572747900";
    private const string StrType = "0C000000 53747250726F706572747900";
    private const string NameType = "0D000000 4E616D6550726F706572747900";
    private const string ByteType = "0D000000 4279746550726F706572747900";
    private const string EnumType = "0D000000 456E756D50726F706572747900";
    private const string FloatType = "0E000000 466C6F617450726F706572747900";
    private const string ArrayType = "0E000000 417272617950726F706572747900";
    private const string SetType = "0C000000 53657450726F706572747900";
    private const string MapType = "0C000000 4D617050726F706572747900";
    private const string StructType = "0F000000 53747275637450726F706572747900";
    private const string Guid = "00112233445566778899AABBCCDDEEFF";
    private const string NoGuid = "00000000000000000000000000000000";

    // name, type, size, index, data of the type, has id, content
    private const string Level = "0C000000 706C617965724C6576656C00" + IntType + "04000000 00000000 00 11000000";
    private const string Flag = "05000000 666C616700" + BoolType + "00000000 00000000 01 00";
    private const string Money = "0C000000 6D6F6E65794561726E656400" + StrType + "08000000 00000000 00 04000000 39303000";
    private const string Headshots = "0A000000 6865616473686F747300" + ByteType + "01000000 00000000" + None + "00 0A";
    private const string Weapons = "10000000 756E6C6F636B6564576561706F6E7300" + ArrayType + "10000000 00000000" + NameType + "00"
        + "02000000 02000000 6100 02000000 6200";
    private const string Secrets = "0D000000 666F756E645365637265747300" + SetType + "0C000000 00000000" + IntType + "00"
        + "00000000 01000000 05000000";
    private const string Kills = "06000000 4B696C6C7300" + MapType + "18000000 00000000" + EnumType + IntType + "00"
        + "00000000 01000000 08000000 453A3A626F737300 04000000";
    private const string Opened = "0D000000 6368657374734F70656E656400" + FloatType + "04000000 00000000 00 00000841";
    private const string Stats = "06000000 737461747300" + StructType + "39000000 00000000 02000000 5300" + NoGuid + "00" + Opened + None;

    private const string Element = "05000000 6E616D6500" + NameType + "0A000000 00000000 00 06000000 6A756D707300"
        + "06000000 76616C756500" + IntType + "04000000 00000000 00 03000000" + None;

    // The tag inside the list has an id, which the writer of the tests never writes.
    private const string Counters = "09000000 636F756E7465727300" + ArrayType + "B0000000 00000000" + StructType + "00"
        + "01000000 09000000 636F756E7465727300" + StructType + "5D000000 00000000 02000000 5300" + NoGuid + "01" + Guid + Element;

    // A property with an id, and one whose name is in UTF-16 (length -7).
    private const string WithId = "06000000 6B696C6C7300" + IntType + "04000000 00000000 01" + Guid + "78000000";
    private const string WideName = "F9FFFFFF 6400 6500 6100 7400 6800 7300 0000" + IntType + "04000000 00000000 00 07000000";

    private const string Version3 = "47564153 03000000 0A020000 F1030000 0500 0300 0200 D2040000 04000000 55453500"
        + "03000000 01000000" + Guid + "01000000 03000000 2F5300";

    private const string Version2 = "47564153 02000000 F7010000 0400 1B00 0200 D2040000 00000000 03000000 00000000 03000000 2F5300";

    private static byte[] Hex(params string[] parts) => Convert.FromHexString(string.Concat(parts).Replace(" ", string.Empty));

    [Fact]
    public void Save_of_version_3_written_by_hand_is_read()
    {
        var save = Hex(Version3, WithId, WideName, Level, Flag, Money, Headshots, Weapons, Secrets, Kills, Stats, Counters,
            None, "00000000");

        AssertExpected(Reader.Read(save),
            "auto:chests=8, auto:headshots=10, auto:kills:boss=4, auto:level=17, auto:money=900, auto:set:secrets=1, "
            + "auto:set:weapons=2, deaths=7, jumps=3, mobs=120");
    }

    [Fact]
    public void Save_of_version_2_written_by_hand_is_read()
    {
        AssertExpected(Reader.Read(Hex(Version2, WithId, None)), "mobs=120");
    }

    [Fact]
    public void Writer_of_the_tests_writes_the_same_bytes_as_by_hand()
    {
        Assert.Equal(Hex(Level), Int("playerLevel", 17));
        Assert.Equal(Hex(Flag), Bool("flag", true));
        Assert.Equal(Hex(Money), Str("moneyEarned", "900"));
        Assert.Equal(Hex(Headshots), Byte("headshots", 10));
        Assert.Equal(Hex(Weapons), Array("unlockedWeapons", "NameProperty", Text("a"), Text("b")));
        Assert.Equal(Hex(Secrets), Set("foundSecrets", "IntProperty", 0, Number(5)));
        Assert.Equal(Hex(Kills), Map("Kills", "EnumProperty", "IntProperty", (Text("E::boss"), Number(4))));
        Assert.Equal(Hex(Opened), Float("chestsOpened", 8.5f));
        Assert.Equal(Hex("06000000 737461747300", StructType, "39000000 00000000 09000000 496E76656E74656400", NoGuid, "00", Opened, None),
            Struct("stats", Float("chestsOpened", 8.5f)));
        Assert.Equal(Hex(None), List());
        Assert.Equal(Hex("F9FFFFFF 6400 6500 6100 7400 6800 E700 0000"), Text("deathç"));
    }

    [Theory]
    // A UTF-16 text without its final zero, one of half a character, one longer than its block and a has-id that is not 0 or 1.
    [InlineData("02000000 7800" + StrType + "08000000 00000000 00 FEFFFFFF 6100 6200")]
    [InlineData("02000000 7800" + StrType + "08000000 00000000 00 FEFFFFFF 00D8 0000")]
    [InlineData("02000000 7800" + StrType + "08000000 00000000 00 FDFFFFFF 6100 0000")]
    [InlineData("02000000 7800" + IntType + "04000000 00000000 02 01000000")]
    [InlineData("FDFFFFFF 6100 6200 6300" + IntType + "04000000 00000000 00 01000000")]
    public void Wrong_text_or_tag_in_the_root_refuses_the_file(string property)
    {
        AssertExpected(Reader.Read(Join(Header(), Int("kills", 3), Hex(property), List())), "");
    }

    [Fact]
    public void Nothing_of_a_failed_element_or_struct_stays_in_the_measures()
    {
        var good = new[] { Int("kills", 3), Int("playerLevel", 4) };
        var broken = Join(Int("deaths", 4), Number(1000));

        AssertExpected(Reader.Read(Save(
            // The second element of each is wrong, after a first one that is right.
            Property("counters", "ArrayProperty", BrokenStructs(Join(List(Name("name", "deaths"), Int("value", 5)), broken)), Text("StructProperty")),
            Map("slots", "IntProperty", "StructProperty", (Number(1), List(good)), (Number(2), broken)),
            Set("unlockedWeapons", "IntProperty", 0, Number(1), [1, 0]),
            RawStruct("player", "Invented", Join(
                Array("foundSecrets", "IntProperty", Number(1)), Structs("x", [Name("name", "jumps"), Int("value", 2)]), Int("level", 9))),
            Int("coinsEarned", 5))), "auto:coins=5");
    }

    [Fact]
    public void Struct_that_fails_inside_another_does_not_drop_the_outer_one()
    {
        AssertExpected(Reader.Read(Save(Struct("stats",
            Int("kills", 3), RawStruct("at", "Vector", Join(Int("deaths", 4), [1, 2])), Int("jumps", 5)))), "jumps=5, mobs=3");
    }

    private const string BlueprintId = "_7_37409B1E4C2A4F0D9A1B2C3D4E5F6A7B";

    [Fact]
    public void Suffix_of_blueprints_is_removed_inside_structs_lists_and_pairs()
    {
        AssertExpected(Reader.Read(Save(
            Struct("player" + BlueprintId, Int("level" + BlueprintId, 6)),
            Array("unlockedWeapons" + BlueprintId, "NameProperty", Text("a")),
            Structs("counters" + BlueprintId, [Name("name" + BlueprintId, "deaths"), Int("value" + BlueprintId, 2)]),
            Structs("collectedSkins" + BlueprintId, [Int("id" + BlueprintId, 1)], [Int("id" + BlueprintId, 1)]))),
            "auto:level=6, auto:set:skins=1, auto:set:weapons=1, deaths=2");
    }

    [Theory]
    [InlineData("Kills_37409B1E4C2A4F0D9A1B2C3D4E5F6A7B")]
    [InlineData("Kills10_37409B1E4C2A4F0D9A1B2C3D4E5F6A7B")]
    [InlineData("Kills_10-37409B1E4C2A4F0D9A1B2C3D4E5F6A7B")]
    [InlineData("Kills_10_37409B1E4C2A4F0D9A1B2C3D4E5F6A7B0")]
    [InlineData("Kills_10_37409B1E4C2A4F0D9A1B2C3D4E5F6A7B_x")]
    public void Names_that_only_look_like_those_of_blueprints_stay(string name)
    {
        AssertExpected(Reader.Read(Save(Int(name, 3))), "");
    }

    [Fact]
    public void Maps_of_booleans_with_numbers_as_keys_count_like_in_json()
    {
        const string expected = "auto:set:levels=2, auto:set:people=1";

        AssertExpected(Reader.Read(AutomaticSamples.Utf8(
            """{"unlockedLevels":{"1":true,"2":false,"3":true},"metNpcs":{"a":true}}""")), expected);
        AssertExpected(Reader.Read(Save(
            Map("unlockedLevels", "IntProperty", "BoolProperty", (Number(1), [1]), (Number(2), [0]), (Number(3), [1])),
            Map("metNpcs", "StrProperty", "BoolProperty", (Text("a"), [1])))), expected);
    }

    [Fact]
    public void Cached_lists_pairs_and_levels_give_nothing()
    {
        AssertExpected(Reader.Read(Save(
            Array("cachedUnlockedWeapons", "NameProperty", Text("a")),
            Structs("cachedPlayerInfo", [Int("kills", 3), Int("level", 4), Name("name", "deaths"), Int("value", 2)]),
            Map("CachedPlayerInfo", "StrProperty", "StructProperty", (Text("Ana"), List(Int("kills", 3)))),
            Int("jumps", 2))), "jumps=2");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Lists_and_maps_of_structs_count_in_the_64_levels(bool map)
    {
        // Each list or map of structs adds two levels to the root: 63 with 31 of them.
        byte[] Deep(int structs)
        {
            var inside = Int("kills", 1);
            for (var index = 0; index < structs; index++)
            {
                inside = Struct("a", inside);
            }

            for (var index = 0; index < 31; index++)
            {
                inside = map ? Map("a", "IntProperty", "StructProperty", (Number(1), List(inside))) : Structs("a", [inside]);
            }

            return Save(inside);
        }

        AssertExpected(Reader.Read(Deep(1)), "mobs=1");
        AssertExpected(Reader.Read(Deep(2)), "");
    }

    [Fact]
    public void List_of_simple_values_counts_in_the_64_levels()
    {
        static byte[] Deep(int structs)
        {
            var inside = Array("unlockedWeapons", "NameProperty", Text("a"));
            for (var index = 0; index < structs; index++)
            {
                inside = Struct("a", inside);
            }

            return Save(inside);
        }

        AssertExpected(Reader.Read(Deep(62)), "auto:set:weapons=1");
        AssertExpected(Reader.Read(Deep(63)), "");
    }

    /// <summary>The content of a list of two structs, given the bytes of its elements.</summary>
    private static byte[] BrokenStructs(byte[] elements) => Join(
        Number(2), Text("counters"), Text("StructProperty"), Number(elements.Length), Number(0), Text("S"), new byte[16], [0], elements);

    private static void AssertExpected(SaveReading? reading, string expected) =>
        Assert.Equal(expected, string.Join(", ", (reading?.Metrics.Select(metric => $"{metric.Key}={metric.Value}") ?? [])
            .Order(StringComparer.Ordinal)));
}
