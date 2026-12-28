using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Stores;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.Views;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>The corrections of the pages and of the state: removed games, uncertain answers and pages that were left.</summary>
[Collection(nameof(TestDesk))]
public sealed class PagesCorrectionTests
{
    public PagesCorrectionTests() => Texts.Shared.Language = Language.Portuguese;

    private static async Task<TestDesk> ImportedAsync(params FoundGame[] found)
    {
        var desk = new TestDesk(isLinked: false).With(found);
        await desk.ImportAsync();
        desk.Main.FirstImport.OpenAppCommand.Execute(null);
        await TestDesk.Until(() => desk.Session.Library.Library is not null && !desk.Session.Library.IsReading);
        return desk;
    }

    private static async Task RemoveAsync(TestDesk desk, int gameId)
    {
        desk.Server.Site.Games.RemoveAll(game => game.Id == gameId);
        await desk.Session.ForgetGameAsync(gameId);
        await TestDesk.Until(() => !desk.Session.Library.IsReading);
    }

    private static async Task<AddGameViewModel> AddPageAsync(TestDesk desk, string query)
    {
        desk.Main.ShowAddGame();
        desk.Main.AddGame.Query = query;
        await desk.Main.AddGame.SearchCommand.RunAsync();
        return desk.Main.AddGame;
    }

    private static Func<string, Task> Failing(string prefix, ApiFailure failure) => what =>
        what.StartsWith(prefix, StringComparison.Ordinal) ? Task.FromException(new ApiException(failure)) : Task.CompletedTask;

    // A game of the site that is not on this PC.
    private static async Task<TestDesk> RemovedAwayAsync()
    {
        var desk = await SiteScreens.SceneAsync();
        await RemoveAsync(desk, desk.Server.Site.Games.Single(game => game.Title == SiteScreens.Away).Id);
        return desk;
    }

    [AvaloniaFact]
    public async Task A_game_removed_while_away_is_born_removed_and_joins_again_when_asked()
    {
        using var desk = await RemovedAwayAsync();

        desk.State.ForgetLibrary();
        desk.State.Save();
        var restarted = new LocalState(desk.Data.Folder, desk.Log);
        restarted.Merge([TestDesk.Game(SiteScreens.Away, store: GameStore.Epic) with { Path = "/another" }]);

        var born = Assert.Single(restarted.Games, game => game.Title == SiteScreens.Away);
        Assert.Equal((true, LocalGameStatus.Skipped), (born.IsRemoved, born.Status));

        desk.State.Merge([TestDesk.Game(SiteScreens.Away)]);
        await desk.Session.AskAgainAsync(desk.Kept(SiteScreens.Away).Id);
        desk.State.Merge([TestDesk.Game(SiteScreens.Away, store: GameStore.Epic) with { Path = "/another" }]);
        Assert.False(desk.Kept(SiteScreens.Away).IsRemoved);
    }

    [AvaloniaFact]
    public async Task A_folder_validated_with_the_name_of_a_removed_game_is_born_removed()
    {
        using var desk = await RemovedAwayAsync();
        desk.State.Merge([TestDesk.Game("setup_x", store: GameStore.Folder)]);
        var folder = desk.Kept("setup_x");

        await desk.Session.ValidateAsync([new Validation(folder.Id, SiteScreens.Away)]);

        var kept = desk.Kept(SiteScreens.Away);
        Assert.Equal((true, LocalGameStatus.Skipped), (kept.IsRemoved, kept.Status));
        await desk.Session.AskAgainAsync(kept.Id);
        Assert.False(desk.Kept(SiteScreens.Away).IsRemoved);
    }

    [AvaloniaFact]
    public async Task A_folder_never_validated_that_joins_again_goes_to_the_validation_and_is_not_called_added()
    {
        using var desk = await RemovedAwayAsync();
        desk.State.Merge([TestDesk.Game(SiteScreens.Away, store: GameStore.Folder)]);
        Assert.True(desk.Kept(SiteScreens.Away).IsRemoved);
        desk.Main.IsPreferences = true;
        // The list is drawn again when the session says that something changed.
        await desk.Session.RemoveFolderAsync("/none");
        var row = Assert.Single(desk.Main.Preferences.Skipped, found => found.Title == SiteScreens.Away);

        await row.AskAgainCommand.RunAsync();

        Assert.Equal(LocalGameStatus.ToValidate, desk.Kept(SiteScreens.Away).Status);
        Assert.Same(desk.Main.Validate, desk.Main.Screen);
        Assert.Equal(Texts.Shared[TextKey.AskAgainValidate], desk.Main.Announcer.Text);
    }

    [AvaloniaFact]
    public async Task A_removed_game_added_by_its_catalogue_title_brings_back_the_entry_of_the_store()
    {
        using var desk = await ImportedAsync(TestDesk.Game("Hades GOTY"));
        var id = desk.Kept("Hades GOTY").GameId!.Value;
        desk.Server.Site.Games.Clear();
        desk.Server.Site.Games.Add(FakeSite.Game(id, "Hades"));
        await desk.Session.Library.RefreshAsync();
        await RemoveAsync(desk, id);
        var add = await AddPageAsync(desk, "Hades");
        add.Results[0].IsChosen = true;

        await add.AddCommand.RunAsync();

        var kept = desk.Kept("Hades GOTY");
        Assert.Equal((false, LocalGameStatus.InLibrary), (kept.IsRemoved, kept.Status));
    }

    [AvaloniaFact]
    public async Task Another_game_of_the_same_name_with_another_Steam_number_is_not_removed_with_it()
    {
        using var data = new TemporaryData();
        var found = new LocalState(data.Folder, new MemoryLog());
        found.Merge([
            TestDesk.Game("Prey") with { SteamAppId = 10 },
            TestDesk.Game("Another") with { SteamAppId = 20, Path = "/pc/disk/another" },
        ]);
        found.Save();
        var path = data.Folder.FilePath("state.json");
        var saved = JsonNode.Parse(File.ReadAllText(path))!;
        (saved["games"]![0]!["status"], saved["games"]![0]!["gameId"]) = ("inLibrary", 7);
        saved["games"]![1]!["title"] = "Prey";
        File.WriteAllText(path, saved.ToJsonString());
        using var desk = new TestDesk(data);

        await desk.Session.ForgetGameAsync(7);

        Assert.Equal([true, false], desk.State.Games.Select(game => game.IsRemoved));
        desk.State.Merge([TestDesk.Game("Prey") with { SteamAppId = 30, Path = "/third" }]);
        Assert.Equal([true, false], desk.State.Games.Select(game => game.IsRemoved));
    }

    [AvaloniaFact]
    public async Task A_removed_game_away_does_not_hide_one_of_the_same_name_and_another_Steam_number()
    {
        using var desk = await ImportedAsync(TestDesk.Game("Prey") with { SteamAppId = 10 });
        await RemoveAsync(desk, desk.Kept("Prey").GameId!.Value);
        desk.State.Save();
        var saved = JsonNode.Parse(File.ReadAllText(desk.Data.Folder.FilePath("state.json")))!;
        saved["games"] = new JsonArray();
        // In another folder, because the app can still be saving in its own.
        using var data = new TemporaryData();
        Directory.CreateDirectory(data.Folder.Path);
        File.WriteAllText(data.Folder.FilePath("state.json"), saved.ToJsonString());
        var state = new LocalState(data.Folder, desk.Log);

        state.Merge([TestDesk.Game("Prey") with { SteamAppId = 20 }]);

        Assert.False(Assert.Single(state.Games).IsRemoved);
    }

    [AvaloniaFact]
    public void A_damaged_removed_entry_does_not_lose_the_rest_and_the_list_is_bounded()
    {
        using var data = new TemporaryData();
        var state = new LocalState(data.Folder, new MemoryLog());
        state.Merge([TestDesk.Game("Hades")]);
        state.Save();
        var path = data.Folder.FilePath("state.json");
        var saved = JsonNode.Parse(File.ReadAllText(path))!;
        var removed = new JsonArray { JsonNode.Parse("""{"titles":null}"""), JsonNode.Parse("\"text\""), null };
        for (var i = 0; i < 600; i++)
        {
            removed.Add(new JsonObject
            {
                ["titles"] = new JsonArray($"Game {i}"), ["steamAppIds"] = new JsonArray(), ["heroic"] = new JsonArray(),
            });
        }

        saved["removed"] = removed;
        File.WriteAllText(path, saved.ToJsonString());
        var log = new MemoryLog();

        var read = new LocalState(data.Folder, log);
        read.Merge([TestDesk.Game("Game 599") with { Path = "/599" }]);
        read.Save();

        Assert.Equal(2, read.Games.Count);
        Assert.True(read.Games[1].IsRemoved);
        Assert.Equal(500, JsonNode.Parse(File.ReadAllText(path))!["removed"]!.AsArray().Count);
    }

    [AvaloniaFact]
    public async Task A_game_removed_when_the_link_already_ended_is_marked_all_the_same()
    {
        using var desk = await ImportedAsync(TestDesk.Game("Hades"));
        var id = desk.Kept("Hades").GameId!.Value;
        await desk.Session.UnlinkAsync();

        await desk.Session.ForgetGameAsync(id);

        Assert.True(desk.Kept("Hades").IsRemoved);
    }

    [AvaloniaFact]
    public async Task A_refresh_asked_during_a_reading_gives_one_that_started_after()
    {
        using var desk = await SiteScreens.SceneAsync();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var readings = 0;
        desk.Server.Site.Before = what => what == "progress" && ++readings == 1 ? gate.Task : Task.CompletedTask;
        var first = desk.Session.Library.RefreshAsync();
        await TestDesk.Until(() => readings == 1);

        var second = desk.Session.Library.RefreshAsync();
        gate.SetResult();
        await second;

        Assert.Equal(2, readings);
    }

    [AvaloniaFact]
    public async Task An_add_that_cannot_be_checked_is_unknown_and_is_looked_for_before_sending_again()
    {
        using var desk = await SiteScreens.SceneAsync();
        var add = await AddPageAsync(desk, "Farol da Ilha");
        desk.Server.Others.Before = Failing("add", ApiFailure.Server);
        desk.Server.Site.Before = _ => Task.FromException(new ApiException(ApiFailure.Server));

        await add.AddCommand.RunAsync();

        Assert.StartsWith("Não conseguimos confirmar", add.Error);
        Assert.Equal("Tentar de novo", add.AddText);

        desk.Server.Site.Before = _ => Task.CompletedTask;
        desk.Server.Others.Keep("Farol da Ilha");
        await add.AddCommand.RunAsync();

        Assert.Single(desk.Server.Others.Asked, what => what.StartsWith("add", StringComparison.Ordinal));
        Assert.Equal("Farol da Ilha", desk.Main.Library.Sheet.Title);
    }

    [AvaloniaFact]
    public async Task A_late_failure_of_an_add_is_said_with_the_title()
    {
        using var desk = await SiteScreens.SceneAsync();
        var add = await AddPageAsync(desk, "Farol da Ilha");
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        desk.Server.Others.Before = what => what.StartsWith("add", StringComparison.Ordinal) ? gate.Task : Task.CompletedTask;
        var running = add.AddCommand.RunAsync();
        await TestDesk.Until(() => desk.Server.Others.Asked.Any(what => what.StartsWith("add", StringComparison.Ordinal)));

        add.BackCommand.Execute(null);
        gate.SetException(new ApiException(ApiFailure.Limited));
        await running;

        Assert.StartsWith("Farol da Ilha: O site pediu para esperar.", desk.Main.Announcer.Text);
    }

    [AvaloniaFact]
    public async Task A_Steam_import_that_cannot_be_checked_is_unknown_and_is_looked_for_before_sending_again()
    {
        using var desk = await SiteScreens.SceneAsync();
        desk.Main.ShowSteamGames();
        var page = desk.Main.SteamGames;
        await TestDesk.Until(() => !page.IsLoading);
        page.Rows.Single(row => row.Name == "GRIS").IsPicked = true;
        var others = desk.Server.Others;
        others.Before = what => what == "steam import 1"
            ? Task.FromException(new ApiException(ApiFailure.Server))
            : Task.CompletedTask;
        var send = others.Before;
        others.Before = what =>
        {
            if (what != "steam import 1")
            {
                return Task.CompletedTask;
            }

            others.Before = Failing("steam games", ApiFailure.Server);
            return send(what);
        };

        await page.ImportCommand.RunAsync();

        Assert.StartsWith("Não conseguimos confirmar", page.Error);

        await page.ImportCommand.RunAsync();
        Assert.Single(others.Asked, what => what.StartsWith("steam import", StringComparison.Ordinal));

        others.Before = _ => Task.CompletedTask;
        others.Owned[1] = others.Owned[1] with { IsInLibrary = true };
        await page.ImportCommand.RunAsync();
        Assert.Single(others.Asked, what => what.StartsWith("steam import", StringComparison.Ordinal));
        Assert.Same(desk.Main.Library, desk.Main.Screen);
    }

    [AvaloniaFact]
    public async Task The_Steam_page_is_read_again_quietly_when_the_window_comes_back()
    {
        using var desk = await SiteScreens.SceneAsync();
        desk.Server.Others.Steam = new(true, false, null, 0);
        desk.Main.ShowSteam();
        await TestDesk.Until(() => desk.Main.Steam.IsNotLinked);
        var wasLoading = false;
        desk.Main.Steam.PropertyChanged += (_, _) => wasLoading |= desk.Main.Steam.IsLoading;
        desk.Server.Others.Steam = new(true, true, null, 0);

        desk.Main.ComeBack();
        await TestDesk.Until(() => desk.Main.Steam.IsLinked);

        Assert.False(wasLoading);
    }

    [AvaloniaFact]
    public async Task An_update_of_Steam_refused_for_asking_too_much_says_to_wait()
    {
        using var desk = await SiteScreens.SceneAsync();
        desk.Main.ShowSteam();
        await TestDesk.Until(() => !desk.Main.Steam.IsLoading);
        desk.Server.Hours.Before = _ => Task.FromException(new ApiException(ApiFailure.Limited, status: 429));

        await desk.Main.Steam.UpdateCommand.RunAsync();

        Assert.Equal(Texts.Shared[TextKey.TooManyBody], desk.Main.Steam.Status);
    }

    [AvaloniaFact]
    public async Task An_empty_library_offers_to_add_a_game()
    {
        using var desk = await SiteScreens.SceneAsync();
        desk.Server.Site.Games.Clear();
        await desk.Session.Library.RefreshAsync();
        desk.Main.ShowLibraryCommand.Execute(null);
        using var shown = new ShownWindow(desk);
        shown.Settle();

        Assert.True(desk.Main.Library.IsEmpty);
        Assert.Contains(shown.Visible<Avalonia.Controls.Button>(), button => button.Content as string == Texts.Shared[TextKey.AddGame]);
    }
}
