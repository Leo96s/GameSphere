using Avalonia.Headless.XUnit;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Notices;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>What the screens of Minecraft and of the full copies say and do.</summary>
[Collection(nameof(TestDesk))]
public sealed class CopyScreensTests
{
    [AvaloniaFact]
    public async Task The_gear_of_Minecraft_lists_the_worlds_and_where_it_was_found()
    {
        using var desk = await CopyScene.OpenAsync();

        var page = await desk.ShowMinecraftAsync();

        Assert.True(desk.Main.Library.ShowsMinecraft);
        Assert.False(desk.Main.Library.ShowsPc);
        Assert.Equal(
            new[] { CopyScene.First, CopyScene.Lighthouse, CopyScene.Mill }.Order(), page.Worlds.Select(world => world.Name).Order());
        var lost = page.Worlds[^1];
        Assert.Equal(CopyScene.First, lost.Name);
        Assert.EndsWith("Já não está no jogo, mas a cópia fica.", lost.From);
        Assert.StartsWith("Copiado: hoje, ", lost.Status.Text);
        Assert.Equal("Modrinth, Fabric 1.21", page.Worlds.Single(world => world.Name == CopyScene.Mill).From);
        Assert.Equal(["Launcher oficial", "Modrinth"], page.Places.Select(place => place.Name).Order());
    }

    [AvaloniaFact]
    public async Task The_copies_of_a_world_are_listed_saved_elsewhere_and_deleted_after_asking()
    {
        using var desk = await CopyScene.OpenAsync();
        var page = await desk.ShowCopiesAsync(CopyScene.Mill);
        Assert.Equal((3, "Modrinth, Fabric 1.21. Ficam as 3 cópias mais recentes."), (page.Rows.Count, page.Subtitle));
        desk.Desktop.Destination = desk.Data.Folder.FilePath("kept.zip");

        await page.Rows[0].SaveCommand.RunAsync();

        Assert.True(File.Exists(desk.Desktop.Destination));
        Assert.Equal("Cópia guardada na pasta escolhida.", desk.Main.Announcer.Text);

        page.Rows[0].DeleteCommand.Execute(null);
        Assert.Equal("Apagar esta cópia?", desk.Main.Dialog!.Title);
        Assert.Contains("As outras 2 cópias ficam", desk.Main.Dialog.Body);
        await desk.Main.ConfirmDialogCommand.RunAsync();

        Assert.Equal((2, "Cópia apagada."), (page.Rows.Count, desk.Main.Announcer.Text));
        page.BackCommand.Execute(null);
        Assert.True(desk.Main.Library.ShowsMinecraft);
    }

    [AvaloniaFact]
    public async Task The_only_copy_of_a_world_that_is_gone_is_said_to_be_the_last_of_it()
    {
        using var desk = await CopyScene.OpenAsync();
        var page = await desk.ShowCopiesAsync(CopyScene.First);

        page.Rows[0].DeleteCommand.Execute(null);

        Assert.Equal("Apagar a única cópia?", desk.Main.Dialog!.Title);
        Assert.Contains("o mundo perde-se de vez", desk.Main.Dialog.Body);
    }

    [AvaloniaFact]
    public async Task A_missing_file_can_be_taken_off_the_list()
    {
        using var desk = await CopyScene.OpenAsync();
        var oldest = desk.Copied(CopyScene.Mill).Copies[^1].Copy;
        File.Delete(Path.Combine(oldest.Folder, oldest.FileName));

        var page = await desk.ShowCopiesAsync(CopyScene.Mill);

        var row = page.Rows[^1];
        Assert.Equal(("Ficheiro em falta", true, false), (row.Status.Text, row.CanRemove, row.IsThere));
        row.RemoveCommand.Execute(null);
        Assert.Equal((2, "Saiu da lista."), (page.Rows.Count, desk.Main.Announcer.Text));
    }

    [AvaloniaFact]
    public async Task The_question_of_the_player_is_counted_with_the_others_and_answered_once()
    {
        using var desk = await CopyScene.OpenAsync(players: true);
        var library = desk.Main.Library;
        Assert.Equal("Há 4 perguntas por responder.", library.NoteText);
        Assert.Contains(desk.Main.TrayEntries, entry => entry.Text == "Responder a 4 perguntas");
        var page = await desk.ShowMinecraftAsync();
        Assert.True(page.CanAnswer);

        page.AnswerCommand.Execute(null);

        var question = library.PlayerAsked!;
        Assert.Equal("Quem és tu em Vale do Moinho?", question.Title);
        Assert.Equal(["Rita_318", "TomasBlocos", "Jogador sem nome conhecido"], question.Options.Select(option => option.Name));
        Assert.Equal(("118 h neste mundo", ""), (question.Options[0].Hours, question.Options[2].Hours));
        Assert.False(question.AnswerCommand.CanExecute(null));
        question.Options[0].IsPicked = true;
        await question.AnswerCommand.RunAsync();

        Assert.False(library.IsAskingPlayer);
        Assert.Equal("Resposta guardada. As estatísticas vão a caminho.", desk.Main.Announcer.Text);
        Assert.Equal(["a"], desk.Kept(MinecraftSource.Title).Players);
        Assert.Equal("Falta escolher 3 saves.", library.NoteText);
    }

    [AvaloniaFact]
    public async Task Alone_the_question_of_the_player_has_its_own_words_and_the_notice_opens_it()
    {
        using var desk = await CopyScene.OpenAsync(players: true);
        var game = desk.Kept(MinecraftSource.Title).Id;
        foreach (var title in new[] { "Dave the Diver", "The Last of Us Part I", BackgroundScene.Long })
        {
            await desk.Session.Background.AnswerAsync(desk.Kept(title).Id, new GameSphere_desktop.Saves.SaveChoice(GameSphere_desktop.Saves.SaveChoiceKind.None, null));
        }

        Assert.Equal("Falta dizer quem és em 1 mundo.", desk.Main.Library.NoteText);
        Assert.Contains(desk.Main.TrayEntries, entry => entry.Text == "Dizer quem és no Minecraft");

        desk.Main.OpenNotice(new Notice(NoticeKind.Question, "", "", null, game, 0));

        Assert.True(desk.Main.Library.IsAskingPlayer);
    }

    [AvaloniaFact]
    public async Task A_big_save_is_information_on_the_gear_of_its_game_with_its_copies()
    {
        using var desk = await CopyScene.OpenAsync();

        await desk.ShowBigAsync(2);

        var detail = desk.Main.Library.Detail;
        Assert.StartsWith("Este save tem 50 MB e o site aceita até 50 MB.", detail.BigNote);
        Assert.Equal((true, "2 cópias", false), (detail.ShowsCopies, detail.CopiesTitle, detail.HasRefusal));
        detail.SeeCopiesCommand.Execute(null);
        var page = desk.Main.Library.CopiesPage;
        Assert.Equal((CopyScene.Big, "Voltar às definições do jogo"), (page.Title, page.BackText));
        Assert.All(page.Rows, row => Assert.Null(row.File));
        page.BackCommand.Execute(null);
        Assert.True(desk.Main.Library.ShowsPc);
    }

    [AvaloniaFact]
    public async Task Copies_of_two_saves_of_a_game_are_listed_together_and_each_says_its_file()
    {
        using var desk = await CopyScene.OpenAsync();
        await desk.ShowBigAsync(2);
        var game = desk.Kept(CopyScene.Big);
        var other = desk.Data.Folder.FilePath(Path.Combine("slot9", "other.sav"));
        Directory.CreateDirectory(Path.GetDirectoryName(other)!);
        await File.WriteAllTextAsync(other, "other", TestContext.Current.CancellationToken);
        desk.Clock.Advance(TimeSpan.FromMinutes(1));
        desk.Session.Copies.Request(GameSphere_desktop.Copies.CopyRequest.OfSave(game.Id, game.Title, other));
        await desk.Session.Copies.Retry();

        var detail = desk.Main.Library.Detail;
        await TestDesk.Until(() => detail.CopiesTitle == "3 cópias");
        detail.SeeCopiesCommand.Execute(null);
        var page = desk.Main.Library.CopiesPage;

        Assert.Equal("slot9/other.sav", page.Rows[0].File);
        Assert.All(page.Rows, row => Assert.NotNull(row.File));
        Assert.Equal("2 saves deste jogo. Ficam as 3 cópias mais recentes de cada um.", page.Subtitle);
        // The only one of its file is said to be the only one.
        page.Rows[0].DeleteCommand.Execute(null);
        Assert.Equal("Apagar a única cópia?", desk.Main.Dialog!.Title);
        Assert.Contains("slot9/other.sav", desk.Main.Dialog.Body);
    }

    [AvaloniaFact]
    public async Task The_limits_of_the_copies_are_kept_and_said_once()
    {
        using var desk = await CopyScene.OpenAsync();
        desk.Main.IsPreferences = true;
        var settings = desk.Main.Preferences.Copies;
        await TestDesk.Until(() => !settings.IsMeasuring);
        Assert.EndsWith(" de 10 GB", settings.Used);

        settings.Size = settings.SizeOptions.Single(option => option.Value == "25");
        await TestDesk.Until(() => desk.Session.Settings.CopiesMaxGb == 25);
        await TestDesk.Until(() => desk.Main.Announcer.Text == "Limite guardado.");
        settings.Number = settings.NumberOptions.Single(option => option.Value == "5");
        await TestDesk.Until(() => desk.Main.Announcer.Text == "Vale a partir da próxima cópia.");

        Assert.Equal(5, desk.Session.Settings.CopiesPerItem);
    }

    [Fact]
    public void Sizes_over_1024_MB_are_in_GB()
    {
        var texts = new Texts(Language.Portuguese);

        Assert.Equal(
            (1024.ToString("N0", texts.Culture) + " MB", "1,99 GB"),
            (texts.Size(1024L * 1024 * 1024), texts.Size(2038L * 1024 * 1024)));
    }
}
