using Avalonia.Headless.XUnit;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Storage;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>Criterion 98 and the link screen of the plan.</summary>
[Collection(nameof(TestDesk))]
public sealed class LinkTests
{
    private static async Task<TestDesk> OpenAsync(Action<TestDesk>? prepare = null)
    {
        var desk = new TestDesk(isLinked: false);
        prepare?.Invoke(desk);
        return await desk.StartAsync();
    }

    [AvaloniaFact]
    public async Task The_first_screen_asks_for_the_language_the_name_and_the_link()
    {
        using var desk = await OpenAsync();

        Assert.Same(desk.Link, desk.Main.Screen);
        Assert.False(desk.Main.ShowsTabs);
        Assert.Equal("Sala", desk.Link.PcName);
        Assert.Equal("http://localhost:8080", desk.Link.Address);
        Assert.Equal("Liga este PC à tua conta", desk.Link.Title);
        Assert.Contains("nunca vê a tua palavra-passe", desk.Link.Body);
        desk.Link.Language.IsEnglish = true;
        Assert.Equal("Link this PC to your account", desk.Link.Title);
        Assert.Contains("never sees your password", desk.Link.Body);
    }

    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Without_a_name_no_code_is_asked_for(string name)
    {
        using var desk = await OpenAsync();
        desk.Link.PcName = name;

        await desk.Link.LinkCommand.RunAsync();

        Assert.Equal("Dá um nome a este PC.", desk.Link.PcNameError);
        Assert.Equal(LinkStep.Start, desk.Link.Step);
        Assert.Empty(desk.Server.PcNames);
        desk.Link.PcName = "Quarto";
        Assert.Null(desk.Link.PcNameError);
    }

    [AvaloniaFact]
    public async Task The_name_goes_without_spaces_around_it()
    {
        using var desk = await OpenAsync();
        desk.Link.PcName = "  Portátil da sala ";

        await desk.Link.LinkCommand.RunAsync();

        Assert.Equal(["Portátil da sala"], desk.Server.PcNames);
    }

    [AvaloniaFact]
    public async Task A_long_name_of_the_system_is_cut_at_60()
    {
        using var desk = await OpenAsync();
        var link = new LinkViewModel(
            desk.Session, desk.Texts, desk.Desktop, desk.Main.Announcer, desk.Log, new string('a', 80), () => { }, () => { });

        Assert.Equal(new string('a', 60), link.PcName);
    }

    [AvaloniaFact]
    public async Task The_code_is_shown_opened_again_and_copied()
    {
        var answer = new TaskCompletionSource<PairingOutcome>();
        var code = new TaskCompletionSource();
        using var desk = await OpenAsync(desk => (desk.Server.Pair, desk.Server.AskCode) = (_ => answer.Task, _ => code.Task));

        var linking = desk.Link.LinkCommand.RunAsync();
        Assert.Equal("A pedir um código", desk.Link.Title);
        Assert.Null(desk.Link.Code);
        code.SetResult();
        await TestDesk.Until(() => desk.Link.Step == LinkStep.Waiting && desk.Desktop.Opened.Count == 1);

        Assert.Equal("BTKZ-LMRD", desk.Link.Code);
        Assert.Equal("Confirma o código no site", desk.Link.Title);
        Assert.Contains("só se o código lá for igual", desk.Link.Body);
        await desk.Link.OpenPageCommand.RunAsync();
        Assert.Equal([FakeServer.Code.Page, FakeServer.Code.Page], desk.Desktop.Opened);
        await desk.Link.CopyCodeCommand.RunAsync();
        Assert.Equal(["BTKZ-LMRD"], desk.Desktop.Copied);
        Assert.Equal("Código copiado.", desk.Main.Announcer.Text);
        desk.Clock.Advance(TimeSpan.FromSeconds(6));
        Assert.Null(desk.Main.Announcer.Text);

        answer.SetResult(PairingOutcome.Linked);
        await linking;
        Assert.Equal(LinkStep.Linked, desk.Link.Step);
        Assert.Null(desk.Link.Code);
    }

    [AvaloniaFact]
    public async Task Without_a_browser_the_address_is_shown()
    {
        var answer = new TaskCompletionSource<PairingOutcome>();
        using var desk = await OpenAsync(desk => (desk.Server.Pair, desk.Desktop.HasNoBrowser) = (_ => answer.Task, true));

        var linking = desk.Link.LinkCommand.RunAsync();
        await TestDesk.Until(() => desk.Link.Step == LinkStep.Waiting && desk.Session.BrowserFailed);

        Assert.Contains("http://localhost:8080/profile/pc", desk.Link.Body);
        Assert.Equal("BTKZ-LMRD", desk.Link.Code);
        await desk.Link.OpenPageCommand.RunAsync();
        Assert.Contains("http://localhost:8080/profile/pc", desk.Main.Announcer.Text);
        answer.SetResult(PairingOutcome.Expired);
        await linking;
    }

    [AvaloniaTheory]
    [InlineData(PairingOutcome.Linked, "PC ligado", "Nenhum save é enviado", "PC linked")]
    [InlineData(PairingOutcome.NoLongerValid, "O código já não é válido", "pede outro código", "The code is no longer valid")]
    [InlineData(PairingOutcome.Expired, "O código expirou", "Passaram 10 minutos", "The code expired")]
    [InlineData(PairingOutcome.Limited, "Já tens 10 PCs ligados", "Desliga um no teu perfil", "You already have 10 linked PCs")]
    [InlineData(PairingOutcome.KeyNotSaved, "Não conseguimos guardar a chave", "não ficou ligado", "We could not store the key")]
    public async Task Each_outcome_has_its_text(PairingOutcome outcome, string title, string body, string english)
    {
        using var desk = await OpenAsync(desk => desk.Server.Pair = _ => Task.FromResult(outcome));

        await desk.Link.LinkCommand.RunAsync();

        Assert.Equal(title, desk.Link.Title);
        Assert.Contains(body, desk.Link.Body);
        Assert.Equal(outcome == PairingOutcome.Linked, desk.Session.IsLinked);
        desk.Texts.Language = Language.English;
        Assert.Equal(english, desk.Link.Title);
    }

    [AvaloniaTheory]
    [InlineData(ApiFailure.Offline, "Não chegamos ao GameSphere", "se o endereço está certo", true)]
    [InlineData(ApiFailure.Limited, "Demasiados pedidos", "O site pediu para esperar", true)]
    [InlineData(ApiFailure.Server, "O site não conseguiu responder", "o site falhou", true)]
    [InlineData(ApiFailure.Unauthorized, "O site não conseguiu responder", "o site falhou", true)]
    [InlineData(ApiFailure.Rejected, "O site não aceitou o pedido", "Confirma o nome deste PC", false)]
    public async Task Each_failure_has_its_text_and_a_way_out(ApiFailure failure, string title, string body, bool canTryAgain)
    {
        using var desk = await OpenAsync(desk => desk.Server.AskCode = _ => throw new ApiException(failure));

        await desk.Link.LinkCommand.RunAsync();

        Assert.Equal(title, desk.Link.Title);
        Assert.Contains(body, desk.Link.Body);
        Assert.False(desk.Session.IsLinked);
        Assert.Equal(canTryAgain, desk.Link.CanTryAgain);
        Assert.True(desk.Link.CanGoBack);
        desk.Server.AskCode = _ => Task.CompletedTask;
        await desk.Link.LinkCommand.RunAsync();
        Assert.Equal(LinkStep.Linked, desk.Link.Step);
    }

    [AvaloniaFact]
    public async Task Cancelling_stops_waiting_and_goes_back_to_the_start()
    {
        CancellationToken asked = default;
        using var desk = await OpenAsync(desk => desk.Server.Pair = async token =>
        {
            asked = token;
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return PairingOutcome.Linked;
        });
        var linking = desk.Link.LinkCommand.RunAsync();
        await TestDesk.Until(() => desk.Link.Step == LinkStep.Waiting && asked.CanBeCanceled);

        desk.Link.CancelCommand.Execute(null);
        await linking;

        Assert.True(asked.IsCancellationRequested);
        Assert.Equal(LinkStep.Start, desk.Link.Step);
        Assert.Null(desk.Link.Code);
        Assert.False(desk.Session.IsLinked);
        desk.Server.Pair = _ => Task.FromResult(PairingOutcome.Linked);
        await desk.Link.LinkCommand.RunAsync();
        Assert.Equal(LinkStep.Linked, desk.Link.Step);
    }

    [AvaloniaFact]
    public async Task When_the_disk_fails_after_the_key_is_kept_the_pc_is_linked_and_the_person_is_told()
    {
        using var desk = await OpenAsync(desk => desk.Server.Pair = _ => throw new IOException("The disk is full."));

        await desk.Link.LinkCommand.RunAsync();

        Assert.True(desk.Session.IsLinked);
        Assert.Equal(LinkStep.Linked, desk.Link.Step);
        Assert.StartsWith("Não conseguimos guardar a lista de jogos", desk.Main.Problem);
        Assert.Equal(0, desk.Server.ForgottenKeys);
        desk.Main.DismissProblemCommand.Execute(null);
        Assert.Null(desk.Main.Problem);
    }

    [AvaloniaFact]
    public async Task A_locked_keyring_at_the_start_deletes_nothing_and_can_be_tried_again()
    {
        using var desk = new TestDesk(prepare: state => state.Merge([TestDesk.Game("Hades")]));
        desk.State.Save();
        desk.Server.OnLoadKey = new KeyStoreException("Locked.");

        await desk.Main.StartAsync();

        Assert.Same(desk.Link, desk.Main.Screen);
        Assert.Equal("Não conseguimos ler a chave deste PC", desk.Link.Title);
        Assert.Contains("Não apagámos nada", desk.Link.Body);
        Assert.Equal(0, desk.Server.ForgottenKeys);
        Assert.NotNull(desk.Library.Store.Saved);
        Assert.Single(new LocalState(desk.Data.Folder, desk.Log).Games);

        await desk.Link.ReadKeyCommand.RunAsync();
        Assert.Equal(LinkStep.KeyUnreadable, desk.Link.Step);
        desk.Server.OnLoadKey = null;
        await desk.Link.ReadKeyCommand.RunAsync();
        Assert.Same(desk.Main.Library, desk.Main.Screen);
        Assert.True(desk.Session.IsLinked);
    }

    [AvaloniaFact]
    public async Task With_a_locked_keyring_the_disks_are_watched_as_soon_as_it_opens()
    {
        using var desk = new TestDesk(prepare: state => state.Settings = state.Settings with { HasSearched = true });
        desk.Server.OnLoadKey = new KeyStoreException("Locked.");
        await desk.Main.StartAsync();
        await desk.NextDiskWatchAsync();
        Assert.Empty(desk.Finder.Calls);

        desk.Server.OnLoadKey = null;
        await desk.Link.ReadKeyCommand.RunAsync();
        await desk.NextDiskWatchAsync();

        await TestDesk.Until(() => desk.Finder.Calls.Count == 1 && desk.Session.Work == SessionWork.None);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_address_waits_for_a_cancelled_link_and_stays_if_it_ended_linked(bool endsLinked)
    {
        var answer = new TaskCompletionSource<PairingOutcome>();
        using var desk = await OpenAsync(desk => desk.Server.Pair = _ => answer.Task);
        var linking = desk.Link.LinkCommand.RunAsync();
        await TestDesk.Until(() => desk.Link.Step == LinkStep.Waiting);
        desk.Link.CancelCommand.Execute(null);
        desk.Link.EditAddressCommand.Execute(null);
        desk.Link.AddressDraft = "https://games.example.com";

        var saving = desk.Link.SaveAddressCommand.RunAsync();
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(saving.IsCompleted);
        Assert.Single(desk.Connected);
        if (endsLinked)
        {
            answer.SetResult(PairingOutcome.Linked);
        }
        else
        {
            answer.SetException(new OperationCanceledException());
        }

        await saving;
        await linking;

        Assert.False(desk.Link.IsEditingAddress);
        Assert.Same(desk.Link, desk.Main.Screen);
        Assert.Equal(endsLinked, desk.Session.IsLinked);
        Assert.Equal(endsLinked ? LinkStep.Linked : LinkStep.Start, desk.Link.Step);
        Assert.Equal(endsLinked ? "http://localhost:8080" : "https://games.example.com", desk.Link.Address);
        Assert.Equal(endsLinked ? 1 : 2, desk.Connected.Count);
    }

    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("games.example.com")]
    [InlineData("http://games.example.com")]
    [InlineData("http://192.168.1.10:8080")]
    [InlineData("https://games.example.com/profile")]
    [InlineData("https://me:secret@games.example.com")]
    [InlineData("ftp://games.example.com")]
    public async Task An_address_that_is_not_allowed_is_refused_with_the_reason(string typed)
    {
        using var desk = await OpenAsync();
        desk.Link.EditAddressCommand.Execute(null);
        Assert.Equal("http://localhost:8080", desk.Link.AddressDraft);
        desk.Link.AddressDraft = typed;

        await desk.Link.SaveAddressCommand.RunAsync();

        Assert.True(desk.Link.IsEditingAddress);
        Assert.Contains("O http só serve para um site neste PC", desk.Link.AddressError);
        Assert.Equal("http://localhost:8080", desk.Link.Address);
        Assert.Single(desk.Connected);
        desk.Link.AddressDraft = typed + "x";
        Assert.Null(desk.Link.AddressError);
    }

    [AvaloniaTheory]
    [InlineData("https://games.example.com/", "https://games.example.com")]
    [InlineData("http://127.0.0.1:9000", "http://127.0.0.1:9000")]
    public async Task An_allowed_address_is_kept_and_used(string typed, string kept)
    {
        using var desk = await OpenAsync();
        desk.Link.EditAddressCommand.Execute(null);
        desk.Link.AddressDraft = typed;

        await desk.Link.SaveAddressCommand.RunAsync();

        Assert.False(desk.Link.IsEditingAddress);
        Assert.Equal(kept, desk.Link.Address);
        Assert.Equal(kept, desk.Connected[^1].ToString());
        Assert.Equal(kept, new LocalState(desk.Data.Folder, desk.Log).Settings.Address.ToString());
    }

    [AvaloniaFact]
    public async Task The_address_cannot_change_while_the_pc_is_linked()
    {
        using var desk = await new TestDesk().StartAsync();
        Assert.True(ServerAddress.TryParse("https://games.example.com", out var other));

        await Assert.ThrowsAsync<InvalidOperationException>(() => desk.Session.ChangeAddressAsync(other));

        Assert.Equal("http://localhost:8080", desk.Main.Preferences.Address);
    }

    [AvaloniaFact]
    public async Task Leaving_the_search_for_later_opens_the_app_without_searching()
    {
        using var desk = await OpenAsync();
        await desk.Link.LinkCommand.RunAsync();

        desk.Link.NotNowCommand.Execute(null);

        Assert.Same(desk.Main.Library, desk.Main.Screen);
        Assert.Equal("O primeiro cartão entra aqui", desk.Main.Library.EmptyTitle);
        Assert.Empty(desk.Finder.Calls);
    }
}
