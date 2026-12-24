using GameSphere_desktop.Saves;

namespace GameSphere_desktop.Tests.Saves;

/// <summary>Criterion 110: what can be a save.</summary>
public sealed class SaveRulesTests
{
    [Theory]
    [InlineData("autosave.dat")]
    [InlineData("savedata.bin")]
    [InlineData("SaveData.Nuts")]
    [InlineData("GameSave_00")]
    [InlineData("slot1.sav")]
    [InlineData("SRDR30015")]
    [InlineData("USR-DATA")]
    public void A_name_of_a_save_is_a_sign(string name) => Assert.True(SaveRules.HasSign(Path.Combine("game", name)));

    [Theory]
    [InlineData("profile.dat")]
    [InlineData("data.mdb")]
    [InlineData("Minimap")]
    public void Any_other_name_is_not(string name)
    {
        Assert.False(SaveRules.HasSign(Path.Combine("game", name)));
        // The folder of the system has the saves of every game, so it says nothing.
        Assert.False(SaveRules.HasSign(Path.Combine("Saved Games", name)));
        Assert.True(SaveRules.HasSign(Path.Combine("SaveGames", name)));
    }

    [Theory]
    [InlineData("ShaderCache")]
    [InlineData("shadercache")]
    [InlineData("Crashes")]
    [InlineData("CrashReportClient")]
    [InlineData("GPUCache")]
    [InlineData("webview2")]
    [InlineData("Logs")]
    public void Folders_of_other_things_are_ignored(string name) => Assert.True(SaveRules.IsIgnoredFolder(name, "game"));

    [Theory]
    [InlineData("Crash Bandicoot")]
    [InlineData("Saves")]
    [InlineData("Login")]
    [InlineData("Launcher")]
    public void Other_folders_are_searched(string name) => Assert.False(SaveRules.IsIgnoredFolder(name, "game"));
}
