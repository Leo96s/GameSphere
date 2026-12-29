using Avalonia.Headless.XUnit;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Sync;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>What the screens of the work in the background say and do.</summary>
[Collection(nameof(TestDesk))]
public sealed class BackgroundScreensTests
{
    private static Task<TestDesk> OpenAsync() => BackgroundScene.OpenAsync();

    private static LibraryViewModel Library(TestDesk desk) => desk.Main.Library;

    private static string StateOf(TestDesk desk, string title) => Library(desk).Games.Single(game => game.Title == title).State;

    private static void Ask(TestDesk desk, string title)
    {
        desk.Select(title);
        Library(desk).Detail.ChangeSaveCommand.Execute(null);
    }

    [AvaloniaFact]
    public async Task Each_game_of_the_list_says_what_happens_with_it()
    {
        using var desk = await OpenAsync();

        Assert.Equal(
            ("Atualizado", "Por escolher", "Save recusado", "Na biblioteca"),
            (StateOf(desk, "Hades"), StateOf(desk, "Dave the Diver"), StateOf(desk, "Elden Ring"), StateOf(desk, "Portal 2")));

        await desk.PlayAsync("Hades", "Dave the Diver");
        Assert.Equal(("A jogar agora", "A jogar agora"), (StateOf(desk, "Hades"), StateOf(desk, "Dave the Diver")));

        await desk.CloseGamesAsync();
        Assert.Equal("A ver o que mudou", StateOf(desk, "Hades"));
    }

    [AvaloniaFact]
    public async Task While_the_game_is_open_its_save_cannot_be_changed()
    {
        using var desk = await OpenAsync();
        desk.Select("Hades");
        Assert.True(Library(desk).Detail.CanChange);

        await desk.PlayAsync("Hades", "Dave the Diver", "Portal 2");

        Assert.Equal((false, "Enviamos quando fechares o jogo. A escolha pode mudar-se depois disso."),
            (Library(desk).Detail.CanChange, Library(desk).Detail.Hint));
        desk.Select("Dave the Diver");
        Assert.False(Library(desk).Detail.CanAnswer);
        Assert.Equal("Falta escolher 2 saves.", Library(desk).NoteText);
        desk.Select("Portal 2");
        Assert.Equal((false, "Ainda não sabemos qual é. Vemos isso quando fechares o jogo."),
            (Library(desk).Detail.CanChoose, Library(desk).Detail.SaveText));
    }

    [AvaloniaFact]
    public async Task The_game_page_says_what_was_sent_won_and_did_not_change()
    {
        using var desk = await OpenAsync();
        desk.Select("Hades");
        var detail = Library(desk).Detail;

        Assert.Equal(("user1.dat", "1 conquista", "+100 XP"), (detail.FileName, detail.Earned, detail.Xp));
        Assert.StartsWith("Último enviado: 15/12/2026, ", detail.Sent);
        desk.Select("Stardew Valley");
        Assert.Equal("Não mudou da última vez que jogaste. Se usas outra posição, muda a escolha.", detail.Hint);
    }

    [AvaloniaFact]
    public async Task The_top_message_is_only_the_most_urgent_one()
    {
        using var desk = await OpenAsync();
        var library = Library(desk);
        Assert.Equal(("Falta escolher 3 saves.", "Escolher"), (library.NoteText, library.NoteAction));

        desk.Main.TogglePauseCommand.Execute(null);
        Assert.Equal("Retomar", library.NoteAction);
        Assert.Equal("Em pausa. O tempo que já jogaste conta.", desk.Main.Announcer.Text);

        desk.Queue("Hades", 10);
        desk.Outbox.Hold();
        desk.Session.Background.Resume();
        Assert.Equal("Decidir", library.NoteAction);

        desk.Server.Send = () => Task.FromResult(new SendSummary(ApiFailure.Offline));
        desk.Queue("Portal 2", 10);
        await desk.Session.Background.SendAsync();
        Assert.StartsWith("Sem ligação ao site.", library.NoteText);
    }

    [AvaloniaFact]
    public async Task Answering_the_questions_goes_from_one_to_the_next()
    {
        using var desk = await OpenAsync();
        desk.Main.ChooseSavesCommand.Execute(null);
        var question = Library(desk).Question!;
        Assert.Equal(("Qual é o save de Dave the Diver?", "Pergunta 1 de 3"), (question.Title, question.Step));
        Assert.False(question.AnswerCommand.CanExecute(null));
        Assert.DoesNotContain(question.Likely, option => option.IsPicked);
        Assert.Equal("SteamSData", question.Likely[0].Folder);

        question.Likely[0].IsPicked = true;
        await question.AnswerCommand.RunAsync();

        Assert.Equal(("Qual é o save de The Last of Us Part I?", "Pergunta 1 de 2"), (question.Title, question.Step));
        Assert.True(question.HasSameNames);
        Assert.Equal(SaveChoiceKind.File, desk.Kept("Dave the Diver").SaveChoice!.Kind);
        Assert.Null(desk.Kept("Dave the Diver").SaveQuestion);
        Assert.Equal("Escolha guardada. O save vai a caminho.", desk.Main.Announcer.Text);
    }

    [AvaloniaFact]
    public async Task A_game_can_be_said_to_keep_no_saves()
    {
        using var desk = await OpenAsync();
        Ask(desk, "Dave the Diver");
        var question = Library(desk).Question!;

        question.NoSaves.IsPicked = true;
        Assert.Equal(("Guardar a resposta", "Nenhum save deste jogo será enviado."), (question.AnswerText, question.Status));
        await question.AnswerCommand.RunAsync();

        Assert.False(Library(desk).IsAsking);
        Assert.Equal(SaveChoiceKind.None, desk.Kept("Dave the Diver").SaveChoice!.Kind);
        Assert.Equal("Dave the Diver", Library(desk).Selected!.Title);
    }

    [AvaloniaFact]
    public async Task Another_file_is_chosen_in_the_window_of_the_system()
    {
        using var desk = await OpenAsync();
        Ask(desk, "Dave the Diver");
        var question = Library(desk).Question!;
        desk.Desktop.File = desk.Kept("Hades").SaveChoice!.Path;

        await question.PickOtherCommand.RunAsync();

        var other = Assert.Single(question.Other);
        Assert.Equal(("user1.dat", true), (other.Name, other.IsPicked));
        await question.AnswerCommand.RunAsync();
        Assert.Equal(desk.Desktop.File, desk.Kept("Dave the Diver").SaveChoice!.Path);
    }

    [AvaloniaFact]
    public async Task A_file_that_cannot_be_a_save_keeps_the_question()
    {
        using var desk = await OpenAsync();
        Ask(desk, "Dave the Diver");
        var question = Library(desk).Question!;
        desk.Desktop.File = Path.Combine(desk.Data.Folder.Path, "notes.txt");
        File.WriteAllText(desk.Desktop.File, "notes");

        await question.PickOtherCommand.RunAsync();
        await question.AnswerCommand.RunAsync();

        Assert.True(Library(desk).IsAsking);
        Assert.Equal((true, "O site não aceita este tipo de ficheiro. Escolhe outro."), (question.HasError, question.Status));
        Assert.Null(desk.Kept("Dave the Diver").SaveChoice);
    }

    [AvaloniaFact]
    public async Task A_screen_that_was_left_no_longer_moves_the_app()
    {
        using var desk = await OpenAsync();
        Ask(desk, "Dave the Diver");
        var old = Library(desk).Question!;
        old.BackCommand.Execute(null);
        Ask(desk, "The Last of Us Part I");

        await desk.PlayAsync("Dave the Diver");

        Assert.True(Library(desk).IsAsking);
        Assert.Equal("Qual é o save de The Last of Us Part I?", Library(desk).Question!.Title);
    }

    [AvaloniaFact]
    public async Task What_waits_from_an_earlier_link_is_only_sent_when_the_person_says()
    {
        using var desk = await OpenAsync();
        desk.Queue("Dave the Diver", 80);
        desk.QueueSave("Dave the Diver");
        desk.Outbox.Hold();
        desk.Session.Background.Resume();
        Library(desk).NoteCommand.Execute(null);
        var held = Library(desk).Held!;
        Assert.Equal("23/12/2026, 1 h 20 min e 1 save", Assert.Single(held.Rows).Detail);

        held.BackCommand.Execute(null);
        Assert.Equal(2, desk.Session.Background.HeldCount);
        Library(desk).NoteCommand.Execute(null);
        await Library(desk).Held!.SendCommand.RunAsync();

        Assert.Equal(0, desk.Session.Background.HeldCount);
    }

    [AvaloniaFact]
    public async Task Deleting_what_waits_asks_first()
    {
        using var desk = await OpenAsync();
        desk.Queue("Dave the Diver", 80);
        desk.Outbox.Hold();
        desk.Session.Background.Resume();
        Library(desk).NoteCommand.Execute(null);
        var held = Library(desk).Held!;

        held.DeleteCommand.Execute(null);
        Assert.Equal(1, desk.Session.Background.HeldCount);
        Assert.Equal(("Apagar o que ficou por enviar?", true), (desk.Main.Dialog!.Title, desk.Main.Dialog.IsDelete));
        await desk.Main.ConfirmDialogCommand.RunAsync();

        Assert.Equal((0, HeldStep.Deleted), (desk.Session.Background.HeldCount, held.Step));
    }

    [AvaloniaFact]
    public async Task Unlinking_says_what_is_still_to_be_sent_and_offline_deletes_nothing()
    {
        using var desk = await OpenAsync();
        desk.Queue("Hades", 125);
        desk.QueueSave("Hades");
        desk.Server.OnUnlink = new ApiException(ApiFailure.Offline);

        desk.Main.Preferences.UnlinkCommand.Execute(null);
        Assert.Equal("Ainda há 2 h 5 min de jogo e 1 save por enviar.", desk.Main.Dialog!.Lead);
        Assert.Equal("Desligar e apagar", desk.Main.Dialog.ConfirmText);
        await desk.Main.ConfirmDialogCommand.RunAsync();

        Assert.Equal(2, desk.Session.Background.PendingCount);
        Assert.Contains("nada foi apagado", desk.Main.Preferences.UnlinkError);
    }

    [AvaloniaFact]
    public async Task The_tray_follows_the_order_of_the_design()
    {
        using var desk = await OpenAsync();
        string[] Menu() => [.. desk.Main.TrayEntries.Select(entry => entry.Action == TrayAction.Separator ? "-" : entry.Text)];

        Assert.Equal(
            ["Nenhum jogo aberto", "Escolher 3 saves", "-", "Abrir a janela", "Procurar jogos", "Abrir o site", "Pausar", "-", "Sair"],
            Menu());
        await desk.PlayAsync("Hades");
        Assert.Equal("A acompanhar Hades", Menu()[0]);
        await desk.PlayAsync("Hades", "Portal 2");
        Assert.Equal("A acompanhar 2 jogos", Menu()[0]);
        desk.Main.TogglePauseCommand.Execute(null);
        Assert.Equal(("Em pausa", "Retomar"), (Menu()[0], Menu()[^3]));
    }

    [AvaloniaFact]
    public async Task Notices_can_be_turned_off_and_the_choice_is_kept()
    {
        using var desk = await OpenAsync();
        Assert.True(desk.Main.Preferences.NoticesOn);

        desk.Main.Preferences.NoticesOff = true;
        await TestDesk.Until(() => new LocalState(desk.Data.Folder, desk.Log).Settings.NoticesOff);
    }

    [AvaloniaFact]
    public async Task Refused_hours_are_said_in_the_list_and_in_the_game_page()
    {
        using var desk = await BackgroundScene.OpenAsync(change: games =>
            [.. games.Select(game => game.Title is "Hades" or "Dave the Diver" ? game with { SessionRefusal = "session_invalid" } : game)]);

        Assert.Equal("Horas recusadas", StateOf(desk, "Hades"));
        foreach (var title in new[] { "Hades", "Dave the Diver" })
        {
            desk.Select(title);
            var detail = Library(desk).Detail;
            Assert.Equal(
                (true, "O site recusou as horas da última sessão", (string?)null),
                (detail.HasRefusal, detail.RefusedTitle, detail.RefusedAction));
            Assert.Equal(
                "A data ou a hora deste PC pode estar errada. Acerta o relógio. As próximas sessões seguem normalmente.",
                detail.RefusedText);
        }

        desk.Texts.Language = Language.English;
        Assert.Equal("Hours refused", StateOf(desk, "Hades"));
        Assert.Equal("The site refused the hours of the last session", Library(desk).Detail.RefusedTitle);
    }

    [AvaloniaTheory]
    [InlineData(SaveFlaw.Unreadable, "Não conseguimos ler o ficheiro. Pode estar aberto ou já não existir. Nada foi enviado.")]
    [InlineData(SaveFlaw.Changing, "O ficheiro ainda está a mudar. Tenta de novo daqui a pouco.")]
    public async Task The_game_page_says_why_the_chosen_save_did_not_go(SaveFlaw problem, string expected)
    {
        using var desk = await BackgroundScene.OpenAsync(change: games =>
            [.. games.Select(game => game.Title == "Stardew Valley" ? game with { SaveProblem = problem } : game)]);

        desk.Select("Stardew Valley");

        Assert.Equal(expected, Library(desk).Detail.Hint);
    }

    [AvaloniaFact]
    public async Task A_chosen_save_over_50_MB_is_said_as_information_and_not_as_a_refusal()
    {
        using var desk = await BackgroundScene.OpenAsync(change: games =>
            [.. games.Select(game => game.Title == "Hades" ? game with { SaveProblem = SaveFlaw.TooLarge } : game)]);
        using (var file = File.OpenWrite(desk.Kept("Hades").SaveChoice!.Path!))
        {
            file.SetLength(SaveRules.MaxBytes + 1);
        }

        desk.Select("Hades");

        var detail = Library(desk).Detail;
        Assert.Equal((false, (string?)null), (detail.HasRefusal, detail.Hint));
        Assert.EndsWith("Fica guardado inteiro neste PC. As horas seguem para o site, mas as conquistas deste save não.", detail.BigNote);
    }

    private static HeldViewModel Held(TestDesk desk, string title)
    {
        desk.Queue(title, 80);
        desk.Outbox.Hold();
        desk.Session.Background.Resume();
        Library(desk).NoteCommand.Execute(null);
        return Library(desk).Held!;
    }

    [AvaloniaFact]
    public async Task What_waits_from_an_earlier_link_sees_that_the_hours_were_refused()
    {
        using var desk = await BackgroundScene.OpenAsync(change: games =>
            [.. games.Select(game => game.Title == "Hades" ? game with { SessionRefusal = "session_invalid" } : game)]);
        var held = Held(desk, "Hades");
        desk.Server.Send = () =>
        {
            desk.Outbox.DropSession(Assert.Single(desk.Outbox.Sessions).Key);
            return Task.FromResult(new SendSummary());
        };

        await held.SendCommand.RunAsync();

        Assert.Equal((HeldStep.Partial, "Horas recusadas"), (held.Step, Assert.Single(held.Rows).End));
        Assert.Contains("O site recusou as horas", held.RefusedText);
    }

    [AvaloniaFact]
    public async Task It_only_says_that_it_went_when_it_arrived()
    {
        using var desk = await OpenAsync();
        var held = Held(desk, "Hades");
        desk.Server.Send = () =>
        {
            desk.Outbox.Accept(Assert.Single(desk.Outbox.Sessions).Key, 80, []);
            return Task.FromResult(new SendSummary());
        };

        await held.SendCommand.RunAsync();

        Assert.Equal(HeldStep.Sent, held.Step);
    }

    [AvaloniaTheory]
    [InlineData(ApiFailure.Unauthorized)]
    [InlineData(ApiFailure.Rejected)]
    public async Task What_did_not_arrive_is_not_said_to_have_gone(ApiFailure failure)
    {
        using var desk = await OpenAsync();
        var held = Held(desk, "Hades");
        desk.Server.Send = () => Task.FromResult(new SendSummary(failure));

        await held.SendCommand.RunAsync();

        Assert.NotEqual(HeldStep.Sent, held.Step);
    }

    [AvaloniaTheory]
    [InlineData(ApiFailure.Offline, "Fica para quando houver ligação", "O site não respondeu.")]
    [InlineData(ApiFailure.Limited, "Segue mais tarde", "O site pediu para esperar um pouco.")]
    [InlineData(ApiFailure.Server, "Segue mais tarde", "O site teve um erro.")]
    [InlineData(null, "Segue mais tarde", "Não foi possível enviar tudo agora.")]
    public async Task What_stays_for_later_says_the_true_reason(ApiFailure? failure, string title, string reason)
    {
        using var desk = await OpenAsync();
        var held = Held(desk, "Hades");
        desk.Server.Send = () => Task.FromResult(new SendSummary(failure));

        await held.SendCommand.RunAsync();

        Assert.Equal((HeldStep.Offline, title), (held.Step, held.Title));
        Assert.StartsWith(reason, held.Body);
    }

    [AvaloniaTheory]
    [InlineData(3, "Seguiu quase tudo")]
    [InlineData(1, "Nem tudo seguiu")]
    [InlineData(0, "Nada foi enviado")]
    public async Task It_only_says_almost_everything_when_most_of_it_arrived(int arrived, string title)
    {
        using var desk = await OpenAsync();
        foreach (var game in new[] { "Hades", "Portal 2", "Dave the Diver" })
        {
            desk.Queue(game, 80);
        }

        var held = Held(desk, "Stardew Valley");
        desk.Server.Send = () =>
        {
            foreach (var (session, index) in desk.Outbox.Sessions.Select((session, index) => (session, index)).ToList())
            {
                if (index < arrived)
                {
                    desk.Outbox.Accept(session.Key, 80, []);
                }
                else
                {
                    desk.Outbox.DropSession(session.Key);
                }
            }

            return Task.FromResult(new SendSummary());
        };

        await held.SendCommand.RunAsync();

        Assert.Equal((HeldStep.Partial, title), (held.Step, held.Title));
    }

    [AvaloniaFact]
    public async Task What_waits_for_the_game_to_be_in_the_library_says_so_and_offers_to_add_it()
    {
        using var desk = await BackgroundScene.OpenAsync(change: games => [.. games.Select(game =>
            game.Title == "Portal 2" ? game with { GameId = null, Status = LocalGameStatus.ToConfirm } : game)]);
        var held = Held(desk, "Portal 2");

        await held.SendCommand.RunAsync();

        Assert.Equal(
            ("Falta juntar estes jogos à biblioteca", "O que jogaste segue logo a seguir."), (held.Title, held.Body));
        Assert.Equal("Confirmar", held.ImportText);
        await held.ImportCommand.RunAsync();
        Assert.True(Library(desk).IsConfirming);
    }

    [AvaloniaTheory]
    [InlineData("empty.sav", "", "O ficheiro estava vazio. Escolhe outro ou volta a jogar, e tentamos de novo.")]
    [InlineData("program.sav", "MZ program", "O site não aceita este tipo de ficheiro. Escolhe outro.")]
    [InlineData("link.sav", "link", "Este ficheiro é um atalho. Escolhe o ficheiro verdadeiro.")]
    public async Task A_file_that_is_not_kept_says_why(string name, string content, string expected)
    {
        using var desk = await OpenAsync();
        Ask(desk, "Dave the Diver");
        var question = Library(desk).Question!;
        var path = Path.Combine(desk.Data.Folder.Path, name);
        if (content == "link")
        {
            try
            {
                File.CreateSymbolicLink(path, desk.Kept("Hades").SaveChoice!.Path!);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Assert.Skip("This system does not allow creating links.");
            }
        }
        else
        {
            File.WriteAllText(path, content);
        }

        desk.Desktop.File = path;
        await question.PickOtherCommand.RunAsync();
        await question.AnswerCommand.RunAsync();

        Assert.Equal((true, expected), (question.HasError, question.Status));
    }

    [AvaloniaFact]
    public async Task A_file_over_50_MB_chosen_in_the_question_is_kept_on_this_PC()
    {
        using var desk = await OpenAsync();
        Ask(desk, "Dave the Diver");
        var question = Library(desk).Question!;
        var path = desk.Data.Folder.FilePath("big.sav");
        using (var file = File.Create(path))
        {
            file.SetLength(SaveRules.MaxBytes + 1);
        }

        desk.Desktop.File = path;
        await question.PickOtherCommand.RunAsync();
        Assert.Equal(
            ("Guardar a resposta", "Este save passa dos 50 MB. Fica neste PC, e as horas seguem para o site."),
            (question.AnswerText, question.Status));
        await question.AnswerCommand.RunAsync();

        Assert.False(Library(desk).IsAsking);
        Assert.Equal("Escolha guardada. O save fica neste PC.", desk.Main.Announcer.Text);
        var game = desk.Kept("Dave the Diver");
        Assert.Equal((SaveFlaw.TooLarge, 0), (game.SaveProblem, desk.Outbox.Saves.Count));
        await TestDesk.Until(() => desk.Session.Copies.Subjects.Any(subject => subject.Game == game.Id && subject.Copies.Count == 1));
    }

    [Fact]
    public void A_state_of_before_keeps_everything_and_has_notices_on()
    {
        using var data = new GameSphere_desktop.Tests.Sync.TemporaryData();
        File.WriteAllText(data.Folder.FilePath("state.json"), """
            {"version":1,"settings":{"language":"pt","address":"http://localhost:8080","folders":[],"trayNoticeShown":true},
             "games":[{"id":"11111111-1111-1111-1111-111111111111","title":"Hades","store":"steam","path":"/games/hades",
             "needsConfirmation":false,"status":"inLibrary","lastSession":{"startedAt":"2026-12-23T10:00:00+00:00","minutes":5}}]}
            """);

        var state = new LocalState(data.Folder, new GameSphere_desktop.Tests.Sync.MemoryLog());

        Assert.False(state.Settings.NoticesOff);
        var last = Assert.Single(state.Games).LastSession!;
        Assert.Equal((5, 0, false), (last.Minutes, last.Achievements, last.IsSaveUnchanged));
    }

    [AvaloniaFact]
    public async Task The_new_texts_follow_the_language_while_a_question_is_open()
    {
        using var desk = await OpenAsync();
        Ask(desk, "Dave the Diver");

        desk.Texts.Language = Language.English;

        Assert.Equal("Which one is the save of Dave the Diver?", Library(desk).Question!.Title);
        Assert.Equal("Changed today, ", Library(desk).Question!.Likely[0].Changed[..15]);
    }
}
