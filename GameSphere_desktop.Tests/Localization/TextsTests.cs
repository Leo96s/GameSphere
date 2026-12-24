using System.Text;
using System.Text.RegularExpressions;
using GameSphere_desktop.Localization;

namespace GameSphere_desktop.Tests.Localization;

/// <summary>Criterion 107: everything exists in Portuguese and English. Criteria 98 and 103: what the texts have to say.</summary>
public sealed partial class TextsTests
{
    private static readonly Texts Portuguese = new(Language.Portuguese);
    private static readonly Texts English = new(Language.English);

    public static TheoryData<TextKey> Keys => [.. Enum.GetValues<TextKey>()];

    [Fact]
    public void No_text_is_missing() => Assert.Empty(Texts.Missing());

    [Theory]
    [MemberData(nameof(Keys))]
    public void Each_text_exists_in_both_languages_with_the_same_parameters(TextKey key)
    {
        Assert.False(string.IsNullOrWhiteSpace(Portuguese[key]));
        Assert.False(string.IsNullOrWhiteSpace(English[key]));
        Assert.Equal(Parameters(Portuguese[key]), Parameters(English[key]));
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public void No_text_has_emojis(TextKey key)
    {
        foreach (var rune in (Portuguese[key] + English[key]).EnumerateRunes())
        {
            Assert.False(
                Rune.GetUnicodeCategory(rune) == System.Globalization.UnicodeCategory.OtherSymbol || rune.Value is 0xFE0F or 0x200D or > 0xFFFF,
                $"{key} has U+{rune.Value:X4}");
        }
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public void No_text_promises_what_comes_in_the_next_versions(TextKey key)
    {
        // The name of a medal of the site, which counts the saves already read.
        if (key == TextKey.MedalNameSaves)
        {
            return;
        }

        Assert.DoesNotMatch(LaterInPortuguese(), Portuguese[key]);
        Assert.DoesNotMatch(LaterInEnglish(), English[key]);
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public void English_texts_were_translated(TextKey key) => Assert.DoesNotMatch("[ãõçáéíóúâêôà]", English[key]);

    [Fact]
    public void The_forms_of_a_count_exist_in_pairs_and_show_the_number()
    {
        var names = Enum.GetNames<TextKey>();
        var ones = names.Where(name => name.EndsWith("One", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(ones);
        foreach (var one in ones)
        {
            var many = one[..^3] + "Many";
            Assert.Contains(many, names);
            foreach (var texts in new[] { Portuguese, English })
            {
                Assert.Contains("{0}", texts[Enum.Parse<TextKey>(one)]);
                Assert.Contains("{0}", texts[Enum.Parse<TextKey>(many)]);
            }
        }

        Assert.Equal("1 jogo", Portuguese.Games(1));
        Assert.Equal("0 jogos", Portuguese.Games(0));
        Assert.Equal("2 games", English.Games(2));
    }

    [Fact]
    public void The_password_is_only_mentioned_to_say_that_the_app_never_sees_it()
    {
        Assert.Equal([TextKey.LinkBody], Mentioning(Portuguese, "palavra-passe|senha"));
        Assert.Equal([TextKey.LinkBody], Mentioning(English, "password"));
        Assert.Contains("A app nunca vê a tua palavra-passe", Portuguese[TextKey.LinkBody]);
        Assert.Contains("The app never sees your password", English[TextKey.LinkBody]);
    }

    [Fact]
    public void The_app_says_that_no_save_is_sent_before_and_after_searching()
    {
        Assert.Contains("Nenhum save é enviado", Portuguese[TextKey.LinkedBody]);
        Assert.Contains("Nenhum save foi enviado", Portuguese[TextKey.NoSaveSent]);
        Assert.Contains("No save is sent", English[TextKey.LinkedBody]);
        Assert.Contains("No save was sent", English[TextKey.NoSaveSent]);
    }

    [Theory]
    [InlineData("pt", Language.Portuguese)]
    [InlineData("pt-PT", Language.Portuguese)]
    [InlineData("pt-BR", Language.Portuguese)]
    [InlineData("PT-pt", Language.Portuguese)]
    [InlineData("en-US", Language.English)]
    [InlineData("es-ES", Language.English)]
    [InlineData("fr", Language.English)]
    [InlineData("", Language.English)]
    public void The_first_language_is_that_of_the_system(string culture, Language expected) => Assert.Equal(expected, Texts.Choose(culture));

    [Theory]
    [InlineData(Language.Portuguese)]
    [InlineData(Language.English)]
    public void The_kept_name_of_a_language_gives_it_back(Language language) => Assert.Equal(language, Texts.Choose(Texts.NameOf(language)));

    [Fact]
    public void Changing_the_language_changes_the_texts_and_tells_who_shows_them()
    {
        var texts = new Texts(Language.Portuguese);
        var told = 0;
        texts.PropertyChanged += (_, _) => told++;

        texts.Language = Language.Portuguese;
        Assert.Equal(0, told);
        texts.Language = Language.English;

        Assert.Equal(1, told);
        Assert.Equal("Cancel", texts[TextKey.Cancel]);
    }

    [Theory]
    [InlineData(20, "20 min", "20 min")]
    [InlineData(60, "1 h", "1 h")]
    [InlineData(90, "1,5 h", "1.5 h")]
    public void Hours_follow_the_language(int minutes, string portuguese, string english)
    {
        Assert.Equal(portuguese, Portuguese.Hours(minutes));
        Assert.Equal(english, English.Hours(minutes));
    }

    private static IEnumerable<TextKey> Mentioning(Texts texts, string pattern) =>
        Enum.GetValues<TextKey>().Where(key => Regex.IsMatch(texts[key], pattern, RegexOptions.IgnoreCase));

    private static string[] Parameters(string text) =>
        [.. Parameter().Matches(text).Select(match => match.Value).Distinct().Order(StringComparer.Ordinal)];

    [GeneratedRegex(@"\{\d+[^}]*\}")]
    private static partial Regex Parameter();

    // What is still to come: full copies of the saves, starting with the system and Minecraft.
    [GeneratedRegex(@"cópias\b|arranca|Minecraft|detet", RegexOptions.IgnoreCase)]
    private static partial Regex LaterInPortuguese();

    [GeneratedRegex(@"backup|back up|copies|start(s|up)? with|Minecraft|detect", RegexOptions.IgnoreCase)]
    private static partial Regex LaterInEnglish();
}
