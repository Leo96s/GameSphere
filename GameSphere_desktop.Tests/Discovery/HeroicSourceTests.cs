using GameSphere_desktop.Discovery;

namespace GameSphere_desktop.Tests.Discovery;

public sealed class HeroicSourceTests : DiscoveryTest
{
    private const string Native = "home/.config/heroic/";
    private const string Epic = "legendaryConfig/legendary/installed.json";
    private const string Gog = "gog_store/installed.json";
    private const string Amazon = "nile_config/nile/installed.json";
    private const string ByHand = "sideload_apps/library.json";

    private HeroicSource Source => field ??= new HeroicSource(Log);

    [Theory]
    [InlineData(Native)]
    [InlineData("home/.var/app/com.heroicgameslauncher.hgl/config/heroic/")]
    public void Finds_the_games_of_every_store(string heroic)
    {
        WriteAll(heroic);

        var games = Search(Source, Home);

        Assert.Equal(["Amazon game", "Epic game", "Gog game", "Hand game"], Titles(games));
        Assert.All(games, game => Assert.Equal((GameStore.Heroic, null, false), (game.Store, game.SteamAppId, game.NeedsConfirmation)));
        Assert.Equal(At("home/Games/e"), games.Single(game => game.Title == "Epic game").Path);
        Assert.Empty(Log.Entries);
    }

    [Fact]
    public void Only_the_games_added_by_hand_have_a_program_as_their_path()
    {
        WriteAll(Native);

        Assert.Equal(["Hand game"], Titles(Search(Source, Home).Where(game => game.IsProgram)));
    }

    [Fact]
    public void Time_played_comes_from_its_own_file_and_zero_is_unknown()
    {
        WriteAll(Native);
        Json(Native + "store/timestamp.json", new
        {
            e = new { totalPlayed = 125 },
            g = new { totalPlayed = 0 },
            a = new { totalPlayed = -5 },
            h = new { totalPlayed = 1e200 },
        });

        var minutes = Search(Source, Home).ToDictionary(game => game.Title, game => game.Minutes);

        Assert.Equal(125, minutes["Epic game"]);
        Assert.Null(minutes["Gog game"]);
        Assert.Null(minutes["Amazon game"]);
        Assert.Null(minutes["Hand game"]);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("""{"e":7}""")]
    public void A_broken_time_file_leaves_the_time_unknown(string text)
    {
        WriteAll(Native);
        Write(Native + "store/timestamp.json", text);

        var games = Search(Source, Home);

        Assert.Equal(4, games.Count);
        Assert.All(games, game => Assert.Null(game.Minutes));
    }

    [Fact]
    public void Extra_content_and_missing_folders_do_not_count()
    {
        var path = Folder("home/Games/e");
        Json(Native + Epic, new Dictionary<string, object>
        {
            ["dlc"] = new { title = "Epic extra", install_path = path, is_dlc = true },
            ["gone"] = new { title = "Gone", install_path = At("home/Games/gone"), is_dlc = false },
        });
        Json(Native + Gog, new { installed = new[] { new { appName = "g", install_path = path, is_dlc = true } } });
        Json(Native + "store_cache/gog_library.json", new { games = new[] { new { app_name = "g", title = "Gog extra" } } });

        Assert.Empty(Search(Source, Home));
    }

    [Theory]
    [InlineData(Epic, "Epic game")]
    [InlineData(Gog, "Gog game")]
    [InlineData(Amazon, "Amazon game")]
    [InlineData(ByHand, "Hand game")]
    public void A_file_broken_missing_or_large_only_costs_its_own_games(string file, string title)
    {
        WriteAll(Native);
        string[] others = [.. new[] { "Amazon game", "Epic game", "Gog game", "Hand game" }.Where(other => other != title)];
        var text = File.ReadAllText(At(Native + file));

        Write(Native + file, text[..^3]);
        Assert.Equal(others, Titles(Search(Source, Home)));
        Assert.Single(Log.Entries);

        Write(Native + file, text + new string(' ', MaxFileBytes));
        Assert.Equal(others, Titles(Search(Source, Home)));
        Assert.Equal(2, Log.Entries.Count);

        File.Delete(At(Native + file));
        Assert.Equal(others, Titles(Search(Source, Home)));
        Assert.Equal(2, Log.Entries.Count);
    }

    [Fact]
    public void A_game_without_a_title_is_skipped_and_logged()
    {
        WriteAll(Native);
        File.Delete(At(Native + "store_cache/gog_library.json"));

        Assert.Equal(["Amazon game", "Epic game", "Hand game"], Titles(Search(Source, Home)));
        AssertLogged();
    }

    [Theory]
    [InlineData("""{"bad":{"title":"Half \ud83d","install_path":"PATH"},"e":{"title":"Epic game","install_path":"PATH"}}""")]
    [InlineData("""{"bad":{"title":"Bad","install_path":"\ud83d"},"e":{"title":"Epic game","install_path":"PATH"}}""")]
    [InlineData("""{"bad":7,"worse":null,"e":{"title":"Epic game","install_path":"PATH"}}""")]
    public void One_bad_entry_does_not_cost_the_others(string text)
    {
        WriteAll(Native);
        Write(Native + Epic, text.Replace("PATH", At("home/Games/e").Replace(@"\", @"\\")));

        var titles = Titles(Search(Source, Home));

        Assert.Contains("Epic game", titles);
        Assert.Contains("Gog game", titles);
        Assert.Contains("Amazon game", titles);
        Assert.Contains("Hand game", titles);
    }

    [Fact]
    public void Whole_characters_and_slashes_are_not_taken_for_broken_ones()
    {
        Write(Native + Epic, """{"e":{"title":"\ud83c\udfae A\\ud83d \ud83d\ud83c\udfae","install_path":"PATH"}}"""
            .Replace("PATH", Folder("home/Games/e").Replace(@"\", @"\\")));

        Assert.Equal([@"🎮 A\ud83d 🎮"], Titles(Search(Source, Home)));
    }

    [Fact]
    public void One_bad_name_in_the_titles_does_not_cost_the_others()
    {
        WriteAll(Native);
        Write(Native + "store_cache/gog_library.json", """{"games":[{"app_name":"\ud83d","title":"Bad"},{"app_name":"g","title":"Gog game"}]}""");

        Assert.Equal(["Amazon game", "Epic game", "Gog game", "Hand game"], Titles(Search(Source, Home)));
    }

    private void WriteAll(string heroic)
    {
        Json(heroic + Epic, new Dictionary<string, object>
        {
            ["e"] = new { title = "Epic game", install_path = Folder("home/Games/e"), is_dlc = false },
        });
        Json(heroic + Gog, new { installed = new[] { new { appName = "g", install_path = Folder("home/Games/g"), is_dlc = false } } });
        Json(heroic + Amazon, new[] { new { id = "a", path = Folder("home/Games/a") } });
        Json(heroic + ByHand, new
        {
            games = new[] { new { app_name = "h", title = "Hand game", install = new { executable = Program("home/Games/h/run.exe") } } },
        });
        Json(heroic + "store_cache/gog_library.json", new { games = new[] { new { app_name = "g", title = "Gog game" } } });
        Json(heroic + "store_cache/nile_library.json", new { library = new[] { new { app_name = "a", title = "Amazon game" } } });
    }
}
