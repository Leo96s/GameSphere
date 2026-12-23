using GameSphere_desktop.Discovery;

namespace GameSphere_desktop.Tests.Discovery;

public sealed class EpicSourceTests : DiscoveryTest
{
    private const string Manifests = "disk/ProgramData/Epic/EpicGamesLauncher/Data/Manifests/";

    private EpicSource Source => field ??= new EpicSource(Log);

    [Fact]
    public void Finds_a_game()
    {
        var path = Folder("disk/Games/Alan");
        Manifest("a", path);

        Assert.Equal(new FoundGame("Alan", GameStore.Epic, path, null, null, false), Assert.Single(Search(Source, Disk)));
    }

    [Theory]
    [InlineData("App", true)]
    [InlineData("", true)]
    [InlineData(null, true)]
    [InlineData("Another", false)]
    public void Content_of_another_game_does_not_count(string? mainGame, bool counts)
    {
        Manifest("a", Folder("disk/Games/Alan"), mainGame: mainGame);

        Assert.Equal(counts ? 1 : 0, Search(Source, Disk).Count);
    }

    [Fact]
    public void Leaves_out_programs_incomplete_and_missing_games()
    {
        var path = Folder("disk/Games/Alan");
        Manifest("engine", path, categories: ["public", "engines"]);
        Manifest("none", path, categories: []);
        Manifest("incomplete", path, incomplete: true);
        Manifest("gone", At("disk/Games/Gone"));
        File.Move(At(Manifests + "gone.item"), At(Manifests + "gone2.item"));
        Json(Manifests + "other.json", new { DisplayName = "Not a manifest" });

        Assert.Empty(Search(Source, Disk));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("""{"AppCategories":"games","DisplayName":5}""")]
    [InlineData("""{"AppCategories":["games"],"DisplayName":"Cut","InstallLoc""")]
    public void A_broken_manifest_does_not_stop_the_others(string text)
    {
        Write(Manifests + "a.item", text);
        Manifest("b", Folder("disk/Games/Alan"));

        Assert.Equal(["Alan"], Titles(Search(Source, Disk)));
    }

    [Fact]
    public void Broken_large_and_deep_manifests_are_logged()
    {
        var path = Folder("disk/Games/Alan");
        Manifest("good", path);
        Write(Manifests + "broken.item", "{");
        Manifest("large", path, name: "Large");
        File.AppendAllText(At(Manifests + "large.item"), new string(' ', MaxFileBytes));
        Write(Manifests + "deep.item", """{"DisplayName":"Deep","a":""" + new string('[', 80) + new string(']', 80) + "}");

        Assert.Equal(["Alan"], Titles(Search(Source, Disk)));
        Assert.Equal(3, Log.Entries.Count);
    }

    private void Manifest(
        string file, string path, string name = "Alan", string? mainGame = "App", bool incomplete = false, string[]? categories = null)
        => Json(Manifests + file + ".item", new
        {
            DisplayName = name,
            AppName = "App",
            MainGameAppName = mainGame,
            InstallLocation = path,
            bIsIncompleteInstall = incomplete,
            AppCategories = categories ?? ["public", "games", "applications"],
        });
}
