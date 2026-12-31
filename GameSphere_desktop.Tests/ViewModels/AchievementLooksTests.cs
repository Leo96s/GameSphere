using System.Text.Json;
using Avalonia.Headless.XUnit;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>Every measure has a symbol, a name and a sentence, and no key is ever shown.</summary>
public sealed class AchievementLooksTests
{
    private static readonly string[] Invented =
        ["somethingNew", "auto:newThing", "auto:kills:newKind", "auto:newThing:boss", "rl:newStat", "auto:", ""];

    private static JsonElement Json()
    {
        using var file = typeof(AchievementLooks).Assembly.GetManifestResourceStream("achievement-looks.json")!;
        return JsonDocument.Parse(file).RootElement.Clone();
    }

    [AvaloniaTheory]
    [InlineData(Language.Portuguese)]
    [InlineData(Language.English)]
    public void Every_known_measure_and_the_invented_ones_have_a_symbol_and_words_with_no_key(Language language)
    {
        var texts = new Texts(language);
        var known = Json().GetProperty("metrics").EnumerateObject().Select(entry => entry.Name).ToList();
        Assert.True(known.Count > 100);
        string[] autos = ["auto:kills", "auto:kills:boss", "auto:fished", "auto:money:rare"];

        foreach (var metric in known.Concat(autos).Concat(Invented))
        {
            var symbol = AchievementLooks.SymbolOf(metric);
            Assert.True(AchievementLooks.Glyph(symbol).Bounds.Width > 0, $"{metric}: {symbol}");
            foreach (var target in new[] { 1L, 1500 })
            {
                var (name, task) = AchievementLooks.Of(texts, metric, target, 2, 5);
                Assert.All([name, task], said =>
                {
                    Assert.False(string.IsNullOrWhiteSpace(said), metric);
                    Assert.DoesNotContain("{", said);
                    Assert.DoesNotContain("auto:", said);
                    Assert.DoesNotContain("rl:", said);
                    Assert.DoesNotContain("somethingNew", said);
                    Assert.DoesNotContain("newKind", said);
                });
            }
        }
    }

    [AvaloniaFact]
    public void The_symbol_is_the_own_one_then_that_of_the_kind_then_of_the_concept_then_the_star()
    {
        Assert.Equal("soccer-ball", AchievementLooks.SymbolOf("rl:goals"));
        Assert.Equal("sword", AchievementLooks.SymbolOf("auto:kills"));
        Assert.Equal("sword", AchievementLooks.SymbolOf("auto:shots:boss"));
        Assert.Equal("sword", AchievementLooks.SymbolOf("auto:kills:newKind"));
        Assert.Equal("sword", AchievementLooks.SymbolOf("auto:kills:rare"));
        Assert.Equal("star", AchievementLooks.SymbolOf("somethingNew"));
    }

    [Theory]
    [InlineData(Language.Portuguese, "rl:goals", 1, "Artilheiro", "Marca 1 golo")]
    [InlineData(Language.Portuguese, "rl:goals", 1000, "Artilheiro", "Marca 1\u00a0000 golos")]
    [InlineData(Language.English, "rl:goals", 1000, "Striker", "Score 1,000 goals")]
    [InlineData(Language.Portuguese, "auto:kills", 25, "Abates", "Chega a 25 em «Abates»")]
    [InlineData(Language.English, "auto:kills:boss", 25, "Kills (bosses)", "Reach 25 in “Kills (bosses)”")]
    [InlineData(Language.Portuguese, "somethingNew", 5, "Proeza", "Chega a 5 numa medida deste jogo")]
    [InlineData(Language.English, "somethingNew", 5, "Feat", "Reach 5 in a measure of this game")]
    public void The_name_and_the_sentence_are_those_of_the_measure(Language language, string metric, long target, string name, string task) =>
        Assert.Equal((name, task), AchievementLooks.Of(new Texts(language), metric, target, 1, 1));

    [Theory]
    [InlineData(1, 1, "Artilheiro")]
    [InlineData(1, 10, "Artilheiro I")]
    [InlineData(4, 10, "Artilheiro IV")]
    [InlineData(19, 20, "Artilheiro XIX")]
    [InlineData(0, 0, "Artilheiro")]
    [InlineData(0, 5, "Artilheiro")]
    [InlineData(6, 5, "Artilheiro")]
    public void The_numeral_only_shows_when_there_are_several_goals(int position, int positions, string name) =>
        Assert.Equal(name, AchievementLooks.Of(new Texts(Language.Portuguese), "rl:goals", 5, position, positions).Name);
}
