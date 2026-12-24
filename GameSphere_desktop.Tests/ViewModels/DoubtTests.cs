using Avalonia.Headless.XUnit;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>Criterion 101 and "Por confirmar" in the plan: only what the person chooses goes to the library.</summary>
[Collection(nameof(TestDesk))]
public sealed class DoubtTests
{
    private static Task<TestDesk> TwoDoubtsAsync() =>
        new TestDesk().WithTwoNamed("Prey", 2017, 2006).WithTwoNamed("DOOM", 2016, 1993).ImportAsync();

    [AvaloniaFact]
    public async Task Each_doubt_says_why()
    {
        using var desk = new TestDesk()
            .WithTwoNamed("Prey", 2017, 2006)
            .WithDoubt("Nada disto")
            .WithDoubt("Tomb Raidr", FakeLibrary.Entry(1, "Tomb Raider", 2013));
        desk.Library.Known("Pasta", 5, 2020);
        desk.Finder.Games.Add(TestDesk.Game("Pasta", store: GameStore.Heroic, asks: true));
        await desk.ImportAsync();

        Assert.Equal("Faltam 4 por confirmar", desk.Doubts.Title);
        Assert.Equal("Há mais de um jogo com este nome.", desk.Doubt("Prey").Reason);
        Assert.Equal("Não reconhecemos este nome.", desk.Doubt("Nada disto").Reason);
        Assert.StartsWith("Não reconhecemos este nome, mas pode ser um destes", desk.Doubt("Tomb Raidr").Reason);
        Assert.Equal("Veio de uma pasta ou de um atalho.", desk.Doubt("Pasta").Reason);
        Assert.Empty(desk.Library.SentTitles(FakeLibrary.Import));
    }

    [AvaloniaFact]
    public async Task Games_with_the_same_name_show_the_year()
    {
        using var desk = await new TestDesk().WithDoubt(
            "Prey", FakeLibrary.Entry(1, "Prey", 2017), FakeLibrary.Entry(2, "Prey", 2006), FakeLibrary.Entry(3, "Prey")).ImportAsync();

        var options = desk.Doubt("Prey").Options;

        Assert.Equal(["Prey, 2017", "Prey, 2006", "Prey, Ano desconhecido"], options.Take(3).Select(option => option.Description));
        Assert.Equal(["Nenhum destes", "Não juntar"], options.Skip(3).Select(option => option.Title));
        Assert.Equal(3, options.Take(3).Select(option => option.ColourNumber).Distinct().Count());
    }

    [AvaloniaFact]
    public async Task Only_what_was_chosen_goes_to_the_library()
    {
        using var desk = await TwoDoubtsAsync();
        Assert.False(desk.Doubts.ConfirmCommand.CanExecute(null));
        Assert.Equal("Juntar os escolhidos", desk.Doubts.ConfirmText);
        var prey = desk.Doubt("Prey");
        prey.Options[1].IsPicked = true;
        Assert.Equal("Juntar 1 jogo", desk.Doubts.ConfirmText);

        await desk.Doubts.ConfirmCommand.RunAsync();

        var sent = Assert.Single(desk.Library.Sent(FakeLibrary.Import).SelectMany(group => group));
        Assert.Equal(("Prey", 2006), (FakeLibrary.Title(sent), sent.GetProperty("catalogId").GetInt32()));
        Assert.Equal(LocalGameStatus.InLibrary, desk.Kept("Prey").Status);
        Assert.Equal(LocalGameStatus.ToConfirm, desk.Kept("DOOM").Status);
        Assert.Equal("de 2006, juntado", prey.Result);
        Assert.Equal("Falta 1 por confirmar", desk.Doubts.Title);
        Assert.Equal("Jogos juntos à biblioteca.", desk.Main.Announcer.Text);
        Assert.True(desk.Main.FirstImport.ShowsConfirmLater);
    }

    [AvaloniaFact]
    public async Task The_name_alone_goes_without_the_catalog()
    {
        using var desk = await TwoDoubtsAsync();
        desk.Doubt("Prey").Options[2].IsPicked = true;

        await desk.Doubts.ConfirmCommand.RunAsync();

        var sent = Assert.Single(desk.Library.Sent(FakeLibrary.Import).SelectMany(group => group));
        Assert.True(!sent.TryGetProperty("catalogId", out var id) || id.ValueKind == System.Text.Json.JsonValueKind.Null);
        Assert.Equal("juntado só com o nome", desk.Doubt("Prey").Result);
    }

    [AvaloniaFact]
    public async Task Picking_the_first_for_all_keeps_what_was_picked_and_needs_confirming()
    {
        using var desk = await new TestDesk().WithTwoNamed("Prey", 2017, 2006).WithTwoNamed("DOOM", 2016, 1993).WithDoubt("Nada").ImportAsync();
        desk.Doubt("Prey").Options[1].IsPicked = true;

        desk.Doubts.PickFirstCommand.Execute(null);

        Assert.Equal("2006", desk.Doubt("Prey").Picked!.Detail);
        Assert.Equal("2016", desk.Doubt("DOOM").Picked!.Detail);
        Assert.Null(desk.Doubt("Nada").Picked);
        Assert.Empty(desk.Library.SentTitles(FakeLibrary.Import));
        Assert.Equal("Juntar 2 jogos", desk.Doubts.ConfirmText);
        await desk.Doubts.ConfirmCommand.RunAsync();
        Assert.Equal(["Prey", "DOOM"], desk.Library.SentTitles(FakeLibrary.Import));
    }

    [AvaloniaFact]
    public async Task What_was_picked_survives_other_tabs_languages_and_searches()
    {
        using var desk = await TwoDoubtsAsync();
        desk.Doubt("Prey").Options[1].IsPicked = true;
        desk.Doubt("DOOM").Options[^1].IsPicked = true;

        desk.Main.FirstImport.OpenAppCommand.Execute(null);
        desk.Main.Library.ConfirmCommand.Execute(null);
        desk.Main.IsPreferences = true;
        desk.Main.Preferences.Language.IsEnglish = true;
        await desk.Main.Preferences.SearchCommand.RunAsync();
        desk.Main.IsLibrary = true;

        Assert.True(desk.Main.Library.IsConfirming);
        Assert.Equal("2006", desk.Doubt("Prey").Picked!.Detail);
        Assert.True(desk.Doubt("Prey").Options[1].IsPicked);
        Assert.Equal("Do not add", desk.Doubt("DOOM").Picked!.Title);
        Assert.Equal("Add 1 game", desk.Doubts.ConfirmText);
    }

    [AvaloniaFact]
    public async Task A_game_that_is_not_wanted_leaves_the_list_and_can_be_reviewed()
    {
        using var desk = await TwoDoubtsAsync();
        desk.Doubt("Prey").Options[^1].IsPicked = true;
        Assert.Equal("Guardar as escolhas", desk.Doubts.ConfirmText);
        await desk.Doubts.ConfirmCommand.RunAsync();

        Assert.Equal("não juntado", desk.Doubt("Prey").Result);
        Assert.Equal("Escolhas guardadas.", desk.Main.Announcer.Text);
        Assert.Empty(desk.Library.SentTitles(FakeLibrary.Import));
        desk.Main.FirstImport.OpenAppCommand.Execute(null);
        Assert.Equal(["DOOM"], desk.Main.Library.Games.Select(game => game.Title));
        Assert.Equal(["DOOM"], desk.Doubts.Items.Select(item => item.Title));
        var skipped = Assert.Single(desk.Main.Preferences.Skipped);
        Assert.Equal(("Prey", "Voltar a escolher Prey"), (skipped.Title, skipped.AskAgainName));

        await skipped.AskAgainCommand.RunAsync();

        Assert.False(desk.Main.Preferences.HasSkipped);
        Assert.True(desk.Doubt("Prey").IsOpen);
        Assert.Null(desk.Doubt("Prey").Picked);
        Assert.Equal(4, desk.Doubt("Prey").Options.Count);
    }

    [AvaloniaFact]
    public async Task Without_a_connection_the_choice_is_kept_and_sent_later()
    {
        using var desk = await TwoDoubtsAsync();
        desk.Library.Before = _ => TestDesk.Offline();
        desk.Doubt("Prey").Options[0].IsPicked = true;

        await desk.Doubts.ConfirmCommand.RunAsync();

        Assert.Equal("escolhido, por enviar", desk.Doubt("Prey").Result);
        Assert.True(new LocalState(desk.Data.Folder, desk.Log).Games.Single(game => game.Title == "Prey").IsDecided);
        desk.Library.Before = null;
        desk.Clock.Advance(TimeSpan.FromMinutes(1));
        await TestDesk.Until(() => desk.Kept("Prey").Status == LocalGameStatus.InLibrary && !desk.Session.IsSending);
        Assert.Equal("de 2017, juntado", desk.Doubt("Prey").Result);
    }

    [AvaloniaFact]
    public async Task A_shortcut_that_looks_like_a_known_game_still_waits_for_the_person()
    {
        using var desk = new TestDesk();
        desk.Library.Known("Pasta", 5, 2020);
        desk.Finder.Games.Add(TestDesk.Game("Pasta", store: GameStore.Heroic, asks: true));
        await desk.ImportAsync();

        Assert.Empty(desk.Library.SentTitles(FakeLibrary.Import));
        Assert.Equal("Pasta, 2020", desk.Doubt("Pasta").Options[0].Description);
        Assert.Equal("Nenhum jogo novo na biblioteca", desk.Main.FirstImport.Title);
    }
}
