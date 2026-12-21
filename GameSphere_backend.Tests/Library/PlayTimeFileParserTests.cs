#nullable enable

using System;
using System.Linq;
using System.Text;
using GameSphere_backend.Features.Library;
using Xunit;

namespace GameSphere_backend.Tests.Library;

public sealed class PlayTimeFileParserTests
{
    [Theory]
    [InlineData("game,hours\nHades,1.5")]
    [InlineData("\uFEFFjogo,horas\r\nHades,1.5\r\n")]
    [InlineData("jogo;horas\nHades;1,5")]
    [InlineData("hours,game\n1.5,Hades")]
    [InlineData("game,hours\n\n\"Hades\",\"1.5\"\n")]
    public void Csv_variants_give_the_same_hours(string csv)
    {
        var row = Assert.Single(Parse(csv, isJson: false)!);

        Assert.Equal(("Hades", 90), (row.Title, row.Minutes));
    }

    [Fact]
    public void Csv_keeps_separators_and_quotes_inside_quoted_titles()
    {
        var row = Assert.Single(Parse("game,hours\n\"Papers, \"\"Please\"\"\",2", isJson: false)!);

        Assert.Equal("Papers, \"Please\"", row.Title);
    }

    [Theory]
    [InlineData("""[{"game":"Hades","hours":1.5}]""")]
    [InlineData("""[{"jogo":"Hades","horas":1.5}]""")]
    [InlineData("""{"Hades":1.5}""")]
    public void Json_variants_give_the_same_hours(string json)
    {
        var row = Assert.Single(Parse(json, isJson: true)!);

        Assert.Equal(("Hades", 90), (row.Title, row.Minutes));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("game,hours", false)]
    [InlineData("game,hours\nHades,-1", false)]
    [InlineData("game,hours\nHades,100001", false)]
    [InlineData("game,hours\nHades,NaN", false)]
    [InlineData("game,hours\nHades,1e9", false)]
    [InlineData("game,hours\nHades", false)]
    [InlineData("game,hours\n\"Hades,1", false)]
    [InlineData("game,hours\nHades,1\nHades,2", false)]
    [InlineData("""[{"game":"Hades","hours":"many"}]""", true)]
    [InlineData("""[{"game":"Hades"}]""", true)]
    [InlineData("[1]", true)]
    [InlineData("3", true)]
    public void Invalid_content_is_refused(string content, bool isJson) => Assert.Null(Parse(content, isJson));

    [Fact]
    public void Deep_json_and_too_many_rows_are_refused()
    {
        Assert.Null(Parse(new string('[', 500) + new string(']', 500), isJson: true));
        Assert.Null(Parse("game,hours\n" + string.Join('\n', Enumerable.Range(0, 5001).Select(n => $"Game {n},1")), isJson: false));
    }

    [Fact]
    public void Invalid_utf8_is_refused() => Assert.Null(PlayTimeFileParser.Parse([0x67, 0xFF, 0xFE], isJson: false));

    private static System.Collections.Generic.IReadOnlyList<PlayTimeRow>? Parse(string content, bool isJson) =>
        PlayTimeFileParser.Parse(Encoding.UTF8.GetBytes(content), isJson);
}
