using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.Views;

namespace GameSphere_desktop.Tests.Views;

/// <summary>The page to link is the only thing in the window, so it stays in the middle at every width.</summary>
[Collection(nameof(TestDesk))]
public sealed class LinkCentringTests
{
    [AvaloniaTheory]
    [InlineData("link", 480)]
    [InlineData("link", 600)]
    [InlineData("link", 720)]
    [InlineData("link", 721)]
    [InlineData("link", 1000)]
    [InlineData("link", 1920)]
    [InlineData("code", 1920)]
    [InlineData("linked", 600)]
    [InlineData("linked", 2560)]
    public async Task The_card_and_the_texts_are_in_the_middle(string screen, int width)
    {
        using var shown = await ShownWindow.OpenAsync(screen, new Size(width, 800));
        var view = Assert.Single(shown.Visible<LinkView>());
        var card = Assert.Single(view.GetVisualDescendants().OfType<Border>(), border => border.Classes.Contains("linkCard"));
        var title = Assert.Single(view.GetVisualDescendants().OfType<TextBlock>(), text => text.Classes.Contains("h1"));
        var column = shown.PlaceOf((Visual)title.GetVisualParent()!);

        AssertCentred(column.Union(shown.PlaceOf(card)), width);
        // Under each other in a narrow window.
        if (width <= 720)
        {
            AssertCentred(shown.PlaceOf(card), width);
            AssertCentred(column, width);
        }
    }

    private static void AssertCentred(Rect place, int width) => Assert.Equal(place.Left, width - place.Right, 1.5);
}
