using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.ViewModels;
using GameSphere_desktop.Views;
using GameSphere_desktop.Views.Controls;

namespace GameSphere_desktop.Tests.Views;

/// <summary>Contract A3: a closed window and its images are released, and a start in the background makes none.</summary>
public sealed class MemoryAfterCloseTests : IDisposable
{
    private readonly TemporaryData _pictures = new();
    private readonly List<TestDesk> _desks = [];

    [AvaloniaFact]
    public async Task Opened_in_the_background_no_window_is_made()
    {
        var desk = Keep(new TestDesk());
        var (keeper, main, made) = Wire(desk);

        await main.StartAsync(inBackground: true);
        await TestDesk.Until(() => desk.Server.Checks > 0 && !desk.Session.IsSending);
        Settle();

        Assert.Equal(0, made());
        Assert.Null(keeper.Window);
        Assert.True(new WindowDesktop(keeper, () => { }).IsWindowHidden);
    }

    [AvaloniaFact]
    public async Task A_start_that_needs_the_person_makes_the_window()
    {
        var desk = Keep(new TestDesk(isLinked: false));
        var (keeper, main, made) = Wire(desk);

        await main.StartAsync(inBackground: true);
        Settle();

        Assert.Equal(1, made());
        Assert.True(keeper.Window!.IsVisible);
        keeper.Release();
    }

    [AvaloniaFact]
    public async Task Closing_releases_the_window_the_views_and_the_images()
    {
        var desk = Keep(await Screens.OpenAsync("library"));
        desk.CoverFile = Picture();
        var (keeper, main, _) = Wire(desk);
        keeper.Show();
        main.ShowLibraryCommand.Execute(null);
        await TestDesk.Until(() => Draw(keeper) && Images(keeper).Count > 0);

        var (alive, closed) = CloseAndWatch(keeper, main);
        await Collect(alive);

        Assert.True(closed);
        Assert.Null(keeper.Window);
        Assert.Empty(alive.Where(found => found.Reference.IsAlive).Select(found => found.Name));

        // And they come back.
        keeper.Show();
        await TestDesk.Until(() => Draw(keeper) && Images(keeper).Count > 0);
        keeper.Release();
    }

    [AvaloniaFact]
    public async Task A_control_that_left_the_window_and_returns_has_its_image_again()
    {
        var picture = Picture();
        var cover = new CoverImage { Path = picture, Width = 20, Height = 20 };
        var window = new Window { Content = cover };
        window.Show();
        await TestDesk.Until(() => ImageOf(cover) is not null);

        window.Content = null;
        Assert.Null(ImageOf(cover));
        window.Content = cover;

        await TestDesk.Until(() => ImageOf(cover) is not null);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("contact")]
    [InlineData("add a game")]
    [InlineData("library")]
    public async Task Opened_again_it_shows_the_same_screen_with_what_was_typed(string screen)
    {
        var desk = Keep(new TestDesk().With(TestDesk.Game("Hades"), TestDesk.Game("Celeste")));
        await desk.ImportAsync();
        var (keeper, main, _) = Wire(desk);
        keeper.Show();
        switch (screen)
        {
            case "contact":
                main.ShowContact();
                main.Contact.Message = "Something went wrong.";
                main.Contact.Subject = main.Contact.Subjects[^1];
                break;
            case "add a game":
                main.ShowAddGame();
                main.AddGame.Title = "Outer Wilds";
                main.AddGame.Status = main.AddGame.Statuses[^1];
                break;
            default:
                main.ShowLibraryCommand.Execute(null);
                main.Library.Search = "Had";
                break;
        }

        Settle(keeper);
        var shown = main.Screen;
        var typed = Typed(main);
        var texts = TextsOf(keeper);

        keeper.Release();
        Settle();
        Assert.Equal(typed, Typed(main));
        keeper.Show();
        Settle(keeper);

        Assert.Same(shown, main.Screen);
        Assert.Equal(typed, Typed(main));
        Assert.Equal(texts, TextsOf(keeper));
        keeper.Release();
    }

    [AvaloniaFact]
    public async Task Closing_without_a_tray_keeps_the_window()
    {
        var desk = Keep(new TestDesk());
        var (keeper, main, made) = Wire(desk, hasTray: false);
        keeper.Show();
        var window = keeper.Window!;

        window.Close();
        Settle();
        await TestDesk.Until(() => window.WindowState == WindowState.Minimized);

        Assert.Same(window, keeper.Window);
        Assert.Equal(1, made());
        keeper.Release();
    }

    public void Dispose()
    {
        _desks.ForEach(desk => desk.Dispose());
        _pictures.Dispose();
        Texts.Shared.Language = Language.Portuguese;
    }

    private static string Typed(MainViewModel main) =>
        $"{main.Contact.Message}|{main.Contact.Subject?.Value}|{main.AddGame.Title}|{main.AddGame.Status?.Value}|{main.Library.Search}";

    private static string TextsOf(WindowKeeper keeper) => string.Join('|', keeper.Window!.GetVisualDescendants().OfType<TextBox>()
        .Where(box => box.IsEffectivelyVisible).Select(box => box.Text));

    private TestDesk Keep(TestDesk desk)
    {
        _desks.Add(desk);
        return desk;
    }

    // As the app does: the window is made by the keeper, for a model whose desktop is that keeper.
    internal static (WindowKeeper Keeper, MainViewModel Main, Func<int> Made) Wire(TestDesk desk, bool hasTray = true)
    {
        MainViewModel? main = null;
        var keeper = new WindowKeeper(() => main!, () => Task.FromResult(hasTray));
        var made = 0;
        keeper.Made += _ => made++;
        main = new MainViewModel(
            desk.Session, desk.Texts, new WindowDesktop(keeper, () => { }), desk.Clock, desk.Log, action => action(), "Sala");
        desk.State.Settings = desk.State.Settings with { TrayNoticeShown = true };
        return (keeper, main, () => made);
    }

    private string Picture()
    {
        var path = _pictures.Folder.FilePath("cover.png");
        using var picture = new RenderTargetBitmap(new PixelSize(32, 32));
        picture.Save(path, PngBitmapEncoderOptions.Default);
        return path;
    }

    private static void Settle(WindowKeeper? keeper = null)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static bool Draw(WindowKeeper keeper)
    {
        Settle(keeper);
        return true;
    }

    private static object? ImageOf(Control control) =>
        control.GetType().GetField("_image", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(control);

    private static List<object> Images(WindowKeeper keeper) => [.. keeper.Window!.GetVisualDescendants()
        .Where(found => found is CoverImage or AchievementIcon).Select(found => ImageOf((Control)found)).OfType<object>()];

    // Apart, so that nothing of it stays held by the method that asks if it is gone.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (List<(string Name, WeakReference Reference)> Alive, bool Closed) CloseAndWatch(WindowKeeper keeper, MainViewModel main)
    {
        var window = keeper.Window!;
        var alive = new List<(string, WeakReference)> { ("window", new WeakReference(window)) };
        alive.AddRange(window.GetVisualDescendants().Where(found => found is UserControl or CoverImage or AchievementIcon)
            .Select(found => (found.GetType().Name, new WeakReference(found))));
        alive.AddRange(Images(keeper).Select(image => ("image", new WeakReference(image))));
        var closed = false;
        window.Closed += (_, _) => closed = true;
        window.Close();
        Dispatcher.UIThread.RunJobs();
        return (alive, closed);
    }

    private static async Task Collect(List<(string Name, WeakReference Reference)> alive)
    {
        for (var i = 0; i < 100 && alive.Any(found => found.Reference.IsAlive); i++)
        {
            Settle();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }
}
