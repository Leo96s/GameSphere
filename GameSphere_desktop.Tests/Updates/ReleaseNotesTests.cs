using GameSphere_desktop.Localization;
using GameSphere_desktop.Updates;

namespace GameSphere_desktop.Tests.Updates;

/// <summary>Contract F3: plain lines, up to three for each language, or nothing.</summary>
public sealed class ReleaseNotesTests
{
    [Fact]
    public void Each_language_has_its_lines()
    {
        const string text = "[pt]\r\nUma coisa.\r\nOutra.\r\n\r\n[en]\r\nOne thing.";

        Assert.Equal(["Uma coisa.", "Outra."], ReleaseNotes.Read(text, Language.Portuguese));
        Assert.Equal(["One thing."], ReleaseNotes.Read(text, Language.English));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("No language.")]
    [InlineData("[pt]\n1\n2\n3\n4")]
    [InlineData("[pt]\n## Title")]
    [InlineData("[pt]\n- an item")]
    [InlineData("[pt]\n**bold**")]
    [InlineData("[pt]\n<b>bold</b>")]
    [InlineData("[pt]\n[see](https://example.test)")]
    [InlineData("[pt]\nSee https://example.test")]
    [InlineData("[pt]\nSee www.example.test")]
    [InlineData("[pt]\na\n[pt]\nb")]
    public void Anything_else_shows_nothing(string? text) => Assert.Empty(ReleaseNotes.Read(text, Language.Portuguese));

    [Fact]
    public void A_text_too_long_shows_nothing()
    {
        Assert.Empty(ReleaseNotes.Read("[pt]\n" + new string('a', 201), Language.Portuguese));
        Assert.Empty(ReleaseNotes.Read("[pt]\na" + new string('\n', 1600), Language.Portuguese));
    }

    [Theory]
    [InlineData(Language.Portuguese)]
    [InlineData(Language.English)]
    public void The_notes_of_this_version_can_be_shown(Language language) =>
        Assert.NotEmpty(ReleaseNotes.Read(ReleaseNotes.Own, language));
}
