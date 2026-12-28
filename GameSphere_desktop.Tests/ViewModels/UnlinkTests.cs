using System.Collections.Concurrent;
using System.Diagnostics;
using Avalonia.Headless.XUnit;
using GameSphere_desktop.Storage;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>Criterion 106: a PC unlinked on the site, or here.</summary>
[Collection(nameof(TestDesk))]
public sealed class UnlinkTests
{
    private static Task<TestDesk> LinkedAsync() =>
        new TestDesk().With(TestDesk.Game("Hades")).WithTwoNamed("Prey", 2017, 2006).ImportAsync();

    private static void AssertLost(TestDesk desk)
    {
        Assert.Same(desk.Link, desk.Main.Screen);
        Assert.True(desk.Link.IsLost);
        Assert.Equal(LinkStep.Start, desk.Link.Step);
        Assert.False(desk.Session.IsLinked);
    }

    [AvaloniaFact]
    public async Task Refused_while_sending_goes_back_to_the_link_screen_and_keeps_the_games()
    {
        using var desk = await LinkedAsync();
        desk.Main.FirstImport.OpenAppCommand.Execute(null);
        desk.With(TestDesk.Game("Celeste"));
        desk.Library.Before = request => request.Path == FakeLibrary.Import ? FakeHandler.Error(401) : null;

        await desk.Main.Preferences.SearchCommand.RunAsync();

        AssertLost(desk);
        Assert.Null(desk.Library.Store.Saved);
        Assert.Equal(3, new LocalState(desk.Data.Folder, desk.Log).Games.Count);

        // The account can be another one, so everything is sent again.
        desk.Library.Before = null;
        desk.Library.Owned.Clear();
        desk.Server.Pair = _ =>
        {
            desk.State.ForgetLibrary();
            return Task.FromResult(PairingOutcome.Linked);
        };
        await desk.Link.LinkCommand.RunAsync();
        Assert.False(desk.Link.IsLost);
        Assert.Equal(LinkStep.Linked, desk.Link.Step);
    }

    [AvaloniaFact]
    public async Task Refused_while_confirming_keeps_the_choice()
    {
        using var desk = await LinkedAsync();
        desk.Library.Before = _ => FakeHandler.Error(401);
        desk.Doubt("Prey").Options[0].IsPicked = true;

        await desk.Doubts.ConfirmCommand.RunAsync();

        AssertLost(desk);
        Assert.Equal(LocalGameStatus.Waiting, desk.Kept("Prey").Status);
        Assert.True(desk.Kept("Prey").IsDecided);
    }

    [AvaloniaFact]
    public async Task Refused_when_the_app_opens_deletes_the_key()
    {
        using var desk = new TestDesk(prepare: state => state.Merge([TestDesk.Game("Hades")]));
        desk.Server.OnCheck = new ApiException(ApiFailure.Unauthorized);

        await desk.Main.StartAsync();
        await TestDesk.Until(() => desk.Server.ForgottenKeys == 1);

        AssertLost(desk);
        Assert.Single(desk.State.Games);
    }

    [AvaloniaFact]
    public void Refused_before_the_first_screen_is_chosen_still_says_so()
    {
        using var desk = new TestDesk();
        desk.Server.OnCheck = new ApiException(ApiFailure.Unauthorized);
        var window = SynchronizationContext.Current;
        var queue = new HeldBack();
        try
        {
            queue.Enter();
            var starting = desk.Main.StartAsync();
            // The refusal is handled while the end of the start still waits.
            queue.Run(until: () => desk.Server.ForgottenKeys == 1, alsoHeld: false);
            Assert.False(starting.IsCompleted);
            queue.Run(until: () => starting.IsCompleted, alsoHeld: true);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(window);
        }

        AssertLost(desk);
    }

    /// <summary>The queue of a window, where what the window itself leaves for later can wait for the answers of other threads.</summary>
    private sealed class HeldBack
    {
        private readonly int _window = Environment.CurrentManagedThreadId;
        private readonly ConcurrentQueue<Action> _answers = [];
        private readonly ConcurrentQueue<Action> _held = [];

        // Another one each time, as in the window, so that nothing continues at once.
        public void Enter() => SynchronizationContext.SetSynchronizationContext(new Context(this));

        public void Run(Func<bool> until, bool alsoHeld)
        {
            var watch = Stopwatch.StartNew();
            while (!until())
            {
                Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), "It did not happen.");
                if (_answers.TryDequeue(out var next) || (alsoHeld && _held.TryDequeue(out next)))
                {
                    Enter();
                    next();
                }
                else
                {
                    Thread.Sleep(1);
                }
            }
        }

        private sealed class Context(HeldBack queue) : SynchronizationContext
        {
            public override void Post(SendOrPostCallback callback, object? state) =>
                (Environment.CurrentManagedThreadId == queue._window ? queue._held : queue._answers).Enqueue(() => callback(state));
        }
    }

    [AvaloniaTheory]
    [InlineData(ApiFailure.Offline)]
    [InlineData(ApiFailure.Server)]
    [InlineData(ApiFailure.Limited)]
    public async Task A_site_that_does_not_answer_when_the_app_opens_does_not_unlink(ApiFailure failure)
    {
        using var desk = new TestDesk();
        desk.Server.OnCheck = new ApiException(failure);

        await desk.StartAsync();

        Assert.True(desk.Session.IsLinked);
        Assert.Same(desk.Main.Library, desk.Main.Screen);
        Assert.Equal(0, desk.Server.ForgottenKeys);
    }

    [AvaloniaFact]
    public async Task Unlinking_asks_first_and_can_be_refused()
    {
        using var desk = await LinkedAsync();

        desk.Main.Preferences.UnlinkCommand.Execute(null);

        Assert.Equal("Desligar este PC?", desk.Main.Dialog!.Title);
        Assert.Contains("Não apagamos nada", desk.Main.Dialog.Body);
        Assert.True(desk.Main.Dialog.IsDangerous);
        Assert.True(desk.Main.Dialog.CanCancel);
        desk.Main.CancelDialogCommand.Execute(null);
        Assert.False(desk.Main.HasDialog);
        Assert.Equal(0, desk.Server.Unlinks);
        Assert.True(desk.Session.IsLinked);
    }

    [AvaloniaFact]
    public async Task Unlinking_deletes_the_key_keeps_the_games_and_asks_to_link()
    {
        using var desk = await LinkedAsync();
        desk.Main.Preferences.UnlinkCommand.Execute(null);

        await desk.Main.ConfirmDialogCommand.RunAsync();

        Assert.Equal((1, 1), (desk.Server.Unlinks, desk.Server.ForgottenKeys));
        Assert.Same(desk.Link, desk.Main.Screen);
        Assert.False(desk.Link.IsLost);
        Assert.Equal("PC desligado.", desk.Main.Announcer.Text);
        Assert.Equal(2, desk.State.Games.Count);
        Assert.False(desk.Main.SearchCommand.CanExecute(null));
        await desk.Session.SearchAsync();
        Assert.Single(desk.Finder.Calls);
    }

    [AvaloniaTheory]
    [InlineData(ApiFailure.Offline, "Não chegamos ao site, por isso este PC continua ligado")]
    [InlineData(ApiFailure.Server, "O site não conseguiu desligar este PC")]
    public async Task Without_the_site_the_pc_stays_linked_and_the_person_is_told(ApiFailure failure, string text)
    {
        using var desk = await LinkedAsync();
        desk.Main.FirstImport.OpenAppCommand.Execute(null);
        desk.Main.IsPreferences = true;
        desk.Server.OnUnlink = new ApiException(failure);
        desk.Main.Preferences.UnlinkCommand.Execute(null);

        await desk.Main.ConfirmDialogCommand.RunAsync();

        Assert.StartsWith(text, desk.Main.Preferences.UnlinkError);
        Assert.Contains("no teu perfil, no site", desk.Main.Preferences.UnlinkError);
        Assert.Same(desk.Main.Preferences, desk.Main.Screen);
        Assert.True(desk.Session.IsLinked);
        Assert.Equal(0, desk.Server.ForgottenKeys);
        desk.Main.Preferences.UnlinkCommand.Execute(null);
        Assert.Null(desk.Main.Preferences.UnlinkError);
    }

    [AvaloniaFact]
    public async Task A_key_that_the_system_does_not_delete_is_told()
    {
        using var desk = await LinkedAsync();
        desk.Server.OnForgetKey = new KeyStoreException("Locked.");
        desk.Main.Preferences.UnlinkCommand.Execute(null);

        await desk.Main.ConfirmDialogCommand.RunAsync();

        Assert.False(desk.Session.IsLinked);
        Assert.StartsWith("O sistema não apagou a chave antiga", desk.Main.Problem);
    }

    [AvaloniaFact]
    public async Task Unlinking_stops_a_search_and_the_tries()
    {
        using var desk = await LinkedAsync();
        desk.Finder.Hold();
        var search = desk.Main.Preferences.SearchCommand.RunAsync();
        await TestDesk.Until(() => desk.Finder.Calls.Count == 2);
        desk.Main.Preferences.UnlinkCommand.Execute(null);

        await desk.Main.ConfirmDialogCommand.RunAsync();
        await search;

        Assert.Equal(SessionWork.None, desk.Session.Work);
        var sent = desk.Library.Handler.Requests.Count;
        desk.Clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(sent, desk.Library.Handler.Requests.Count);
    }
}
