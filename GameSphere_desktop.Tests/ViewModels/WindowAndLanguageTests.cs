using Avalonia.Headless.XUnit;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>Criterion 107: the tray and the language.</summary>
[Collection(nameof(TestDesk))]
public sealed class WindowAndLanguageTests
{
    [AvaloniaFact]
    public async Task The_first_time_it_closes_it_says_that_it_stays_in_the_tray_and_never_again()
    {
        using var data = new TemporaryData();
        using (var desk = await new TestDesk(data).StartAsync())
        {
            desk.Main.CloseWindow(hasTray: true);
            Assert.Equal("A app continua na bandeja", desk.Main.Dialog!.Title);
            Assert.False(desk.Main.Dialog.CanCancel);
            Assert.Equal(0, desk.Desktop.Hidden);

            await desk.Main.ConfirmDialogCommand.RunAsync();
            Assert.Equal(1, desk.Desktop.Hidden);
            desk.Main.CloseWindow(hasTray: true);
            Assert.False(desk.Main.HasDialog);
            Assert.Equal(2, desk.Desktop.Hidden);
        }

        using var later = await new TestDesk(data).StartAsync();
        later.Main.CloseWindow(hasTray: true);
        Assert.False(later.Main.HasDialog);
        Assert.Equal(1, later.Desktop.Hidden);
    }

    [AvaloniaFact]
    public async Task Without_a_tray_it_minimises_and_promises_nothing()
    {
        using var desk = await new TestDesk().StartAsync();

        desk.Main.CloseWindow(hasTray: false);

        Assert.Equal((0, 1), (desk.Desktop.Hidden, desk.Desktop.Minimised));
        Assert.False(desk.Main.HasDialog);
        Assert.False(desk.State.Settings.TrayNoticeShown);
    }

    [AvaloniaFact]
    public async Task The_chosen_language_is_kept_for_the_next_time()
    {
        using var desk = await new TestDesk().StartAsync();
        Assert.Null(desk.State.Settings.Language);

        desk.Main.Preferences.Language.IsEnglish = true;

        await TestDesk.Until(() => new LocalState(desk.Data.Folder, desk.Log).Settings.Language == "en");
        Assert.Equal(Language.English, desk.Texts.Language);
        Assert.True(desk.Link.Language.IsEnglish);
    }

    [AvaloniaFact]
    public async Task An_open_question_changes_language_too()
    {
        using var desk = await new TestDesk().StartAsync();
        desk.Main.Preferences.UnlinkCommand.Execute(null);

        desk.Texts.Language = Language.English;

        Assert.Equal("Unlink this PC?", desk.Main.Dialog!.Title);
        Assert.Equal("Cancel", desk.Main.Dialog.CancelText);
    }

    [AvaloniaFact]
    public async Task The_tray_searches_and_opens_the_site()
    {
        using var desk = await new TestDesk().With(TestDesk.Game("Hades")).StartAsync();
        desk.Main.IsPreferences = true;

        await desk.Main.SearchCommand.RunAsync();
        await desk.Main.OpenSiteCommand.RunAsync();

        Assert.Same(desk.Main.Library, desk.Main.Screen);
        Assert.Equal([TestDesk.Home, TestDesk.Disk], Assert.Single(desk.Finder.Calls));
        Assert.Equal(new Uri("http://localhost:8080/library"), Assert.Single(desk.Desktop.Opened));
    }

    [AvaloniaFact]
    public async Task A_disk_that_cannot_be_written_is_told()
    {
        using var desk = await new TestDesk().StartAsync();
        // A folder in the place of the file: no system lets it be replaced.
        var file = Path.Combine(desk.Data.Folder.Path, "state.json");
        // What the start leaves being written can still put the file there.
        await TestDesk.Until(() =>
        {
            try
            {
                File.Delete(file);
                Directory.CreateDirectory(Path.Combine(file, "inside"));
                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        });

        await desk.Session.SetTrayNoticeShownAsync();

        Assert.StartsWith("Não conseguimos guardar a lista de jogos neste PC", desk.Main.Problem);
    }
}
