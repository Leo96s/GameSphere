using Avalonia.Headless.XUnit;
using GameSphere_desktop.Copies;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.ViewModels;

public sealed class CopyFoldersTests
{
    [AvaloniaFact]
    public async Task The_copies_of_a_folder_used_before_are_found_again_without_the_index()
    {
        using var desk = new TestDesk();
        var first = desk.Minecraft.At("first");
        Directory.CreateDirectory(first);
        Directory.CreateDirectory(desk.Minecraft.At("second"));
        await desk.Session.SetCopiesFolderAsync(first);
        var world = desk.Minecraft.World(".minecraft", "Mill", "Mill", seed: 1);
        desk.State.Merge([new FoundGame("Minecraft", GameStore.Minecraft, world, null, null, false)]);
        desk.Session.Copies.Request(new CopyRequest("Mill", CopyKind.World, desk.State.Games[0].Id, "Mill", null, world));
        await desk.Session.Copies.Retry();
        await desk.Session.SetCopiesFolderAsync(desk.Minecraft.At("second"));
        File.Delete(desk.Data.Folder.FilePath("copies.json"));

        using var again = new CopyService(
            desk.Data.Folder, new LocalState(desk.Data.Folder, desk.Log), desk.Minecraft.Folders, desk.Clock, desk.Log,
            action => action());
        await again.StartAsync();

        Assert.Single(Assert.Single(again.Subjects).Copies);
    }
}
