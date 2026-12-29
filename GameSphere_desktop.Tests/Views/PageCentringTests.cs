using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using GameSphere_desktop.Tests.ViewModels;

namespace GameSphere_desktop.Tests.Views;

/// <summary>In a wide window the column of a page is in its middle.</summary>
[Collection(nameof(TestDesk))]
public sealed class PageCentringTests
{
    [AvaloniaTheory]
    [InlineData("preferences")]
    [InlineData("contact")]
    [InlineData("steam")]
    [InlineData("steam games")]
    [InlineData("pcs")]
    [InlineData("add")]
    [InlineData("epic games")]
    [InlineData("minecraft")]
    [InlineData("copies")]
    [InlineData("player")]
    public async Task The_column_of_the_page_has_the_same_margin_on_both_sides(string screen)
    {
        foreach (var width in new[] { 1000, 1920 })
        {
            using var shown = await ShownWindow.OpenAsync(screen, new Size(width, 1080));

            var panel = Assert.Single(shown.Visible<Panel>(), found => found.Classes.Contains("page"));
            // A grid holds its column inside; any other panel is the column.
            var column = panel is Grid grid ? grid.Children[0] : panel;
            var page = panel.FindAncestorOfType<ScrollViewer>()!;
            var left = shown.PlaceOf(column).Left - shown.PlaceOf(page).Left;
            // Without the scroll bar, when there is one.
            var right = page.Viewport.Width - left - column.Bounds.Width;

            Assert.True(Math.Abs(left - right) <= 1, $"At {width} wide the margins are {left} and {right}.");
        }
    }
}
