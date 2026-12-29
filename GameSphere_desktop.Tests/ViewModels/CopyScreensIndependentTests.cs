using Avalonia.Headless.XUnit;
using GameSphere_desktop.Copies;
using GameSphere_desktop.Saves;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>Written from the contract, D5, D6 and E1: what each state says and which buttons work.</summary>
[Collection(nameof(TestDesk))]
public sealed class CopyScreensIndependentTests
{
    private static async Task<MinecraftWorld> WorldAsync(TestDesk desk, string name) =>
        (await desk.Session.MinecraftWorldsAsync()).Single(world => world.Name == name);

    [AvaloniaFact]
    public async Task Without_space_the_row_says_the_earlier_copy_is_still_good()
    {
        using var desk = await CopyScene.OpenAsync();
        desk.CopySpace = 0;
        await desk.CopyAsync(await WorldAsync(desk, CopyScene.Mill));

        var page = await desk.ShowMinecraftAsync();

        var row = page.Worlds.Single(world => world.Name == CopyScene.Mill);
        Assert.StartsWith("Sem espaço para a nova cópia. A de ", row.Status.Text);
        Assert.True(row.Status.IsWarn);
        Assert.StartsWith("Não há espaço para a cópia", page.Note);
        Assert.NotNull(page.NoteAction);
    }

    [AvaloniaFact]
    public async Task An_unplugged_folder_is_said_and_nothing_leaves_the_list()
    {
        using var desk = await CopyScene.OpenAsync();
        var disk = desk.Data.Folder.FilePath("disk");
        Directory.CreateDirectory(disk);
        Assert.Equal(CopyFolderAnswer.Kept, await desk.Session.SetCopiesFolderAsync(disk));
        await desk.CopyAsync(await WorldAsync(desk, CopyScene.Mill));
        var page = await desk.ShowCopiesAsync(CopyScene.Mill);
        var before = page.Rows.Count;
        page.Rows[0].DeleteCommand.Execute(null);
        Directory.Delete(disk, recursive: true);

        await desk.Main.ConfirmDialogCommand.RunAsync();

        Assert.NotNull(desk.Main.Dialog);
        page.Refresh();
        Assert.Equal(before, page.Rows.Count);
        var gone = page.Rows[0];
        Assert.Equal((false, false), (gone.IsThere, gone.CanRemove));
        await desk.CopyAsync(await WorldAsync(desk, CopyScene.Mill));
        var minecraft = await desk.ShowMinecraftAsync();
        Assert.StartsWith("Não encontramos a pasta das cópias.", minecraft.Note);
        desk.Main.IsPreferences = true;
        var settings = desk.Main.Preferences.Copies;
        Assert.Equal((true, false), (settings.IsGone, settings.CanOpen));
    }

    [AvaloniaFact]
    public async Task A_refused_folder_and_a_refused_destination_are_said_and_change_nothing()
    {
        using var desk = await CopyScene.OpenAsync();
        desk.Main.IsPreferences = true;
        var settings = desk.Main.Preferences.Copies;
        var before = settings.Folder;
        var world = (await WorldAsync(desk, CopyScene.Lighthouse)).Path;
        desk.Desktop.Folder = world;

        await settings.ChangeCommand.RunAsync();

        Assert.StartsWith("Essa pasta não serve", settings.Error);
        Assert.Equal(before, settings.Folder);
        desk.Main.IsPreferences = false;
        var page = await desk.ShowCopiesAsync(CopyScene.Mill);
        desk.Desktop.Destination = Path.Combine(world, "c.zip");

        await page.Rows[0].SaveCommand.RunAsync();

        Assert.StartsWith("Não podemos guardar aí", page.Error);
        Assert.Equal((true, false), (page.CanChooseAgain, page.IsSaving));
        Assert.False(File.Exists(desk.Desktop.Destination));
    }

    [AvaloniaFact]
    public async Task While_one_copy_is_saved_the_others_cannot_be_saved_or_deleted()
    {
        using var desk = await CopyScene.OpenAsync();
        var page = await desk.ShowCopiesAsync(CopyScene.Mill);
        desk.Desktop.Destination = desk.Data.Folder.FilePath("kept.zip");
        Task saving = Task.CompletedTask;

        await desk.HoldCopyAsync(() => saving = page.Rows[0].SaveCommand.RunAsync(), () => page.IsSaving);

        Assert.All(page.Rows, row => Assert.False(row.IsIdle));
        page.Rows[1].DeleteCommand.Execute(null);
        Assert.Null(desk.Main.Dialog);
        desk.CopyDisk.Set();
        await saving;
        Assert.All(page.Rows, row => Assert.True(row.IsIdle));
    }
}
