using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.VisualTree;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.ViewModels;
using GameSphere_desktop.Views;
using GameSphere_desktop.Views.Controls;

namespace GameSphere_desktop.Tests.Views;

/// <summary>What the try of the real app found: the looks and the way around.</summary>
[Collection(nameof(TestDesk))]
public sealed class Pr4LooksTests
{
    private static readonly Color Earned = Color.Parse("#FFE234");

    private static RadioButton Section(ShownWindow shown, string name) =>
        shown.Visible<RadioButton>().First(button => button.Content as string == name);

    private static void Choose(ShownWindow shown, RadioButton button)
    {
        button.Focus(NavigationMethod.Tab);
        shown.Press(Key.Space);
    }

    /// <summary>How many pixels of the earned colour a part of the window has.</summary>
    private static int EarnedPixels(ShownWindow shown, Rect place)
    {
        shown.Settle();
        using var frame = shown.Window.CaptureRenderedFrame()!;
        var size = frame.PixelSize;
        var stride = size.Width * 4;
        var bytes = new byte[stride * size.Height];
        var handle = System.Runtime.InteropServices.GCHandle.Alloc(bytes, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            frame.CopyPixels(new PixelRect(size), handle.AddrOfPinnedObject(), bytes.Length, stride);
        }
        finally
        {
            handle.Free();
        }

        var found = 0;
        for (var y = Math.Max(0, (int)place.Top); y < Math.Min(size.Height, (int)place.Bottom); y++)
        {
            for (var x = Math.Max(0, (int)place.Left); x < Math.Min(size.Width, (int)place.Right); x++)
            {
                var at = (y * stride) + (x * 4);
                // Red and blue trade places between platforms; the earned colour is told apart either way.
                var (first, green, third) = (bytes[at], bytes[at + 1], bytes[at + 2]);
                if (green == Earned.G && Math.Max(first, third) == Earned.R && Math.Min(first, third) == Earned.B)
                {
                    found++;
                }
            }
        }

        return found;
    }

    [AvaloniaTheory]
    [InlineData("site, game")]
    [InlineData("site, library")]
    public async Task The_library_section_goes_back_to_the_cards(string screen)
    {
        using var shown = await ShownWindow.OpenAsync(screen);
        var library = shown.Desk.Main.Library;
        if (screen == "site, library")
        {
            library.ShowPc(library.Games[0]);
            shown.Settle();
        }

        Choose(shown, Section(shown, "Biblioteca"));

        Assert.True(library.ShowsCards);
    }

    [AvaloniaFact]
    public async Task The_library_section_is_marked_while_validating_and_leads_back()
    {
        using var shown = await ShownWindow.OpenAsync("site, validate");
        var section = Section(shown, "Biblioteca");
        Assert.True(section.IsChecked);
        Assert.Same(shown.Desk.Main.Validate, shown.Desk.Main.Screen);

        Choose(shown, section);

        Assert.Same(shown.Desk.Main.Library, shown.Desk.Main.Screen);
    }

    [AvaloniaFact]
    public async Task The_views_of_the_library_and_of_the_achievements_are_kept()
    {
        using var shown = await ShownWindow.OpenAsync("site, library");
        var library = Assert.Single(shown.Visible<LibraryView>());
        Choose(shown, Section(shown, "Conquistas"));
        var achievements = Assert.Single(shown.Visible<AchievementsView>());
        Assert.False(library.IsEffectivelyVisible);

        Choose(shown, Section(shown, "Biblioteca"));
        Assert.Same(library, Assert.Single(shown.Visible<LibraryView>()));
        Choose(shown, Section(shown, "Conquistas"));
        Assert.Same(achievements, Assert.Single(shown.Visible<AchievementsView>()));
    }

    [AvaloniaTheory]
    [InlineData(1000)]
    [InlineData(970)]
    [InlineData(700)]
    [InlineData(481)]
    public async Task The_shelf_has_the_same_space_on_both_sides(int width)
    {
        using var shown = await ShownWindow.OpenAsync("site, library", new Size(width, 720));
        var rack = Assert.Single(shown.Visible<CardRack>());
        var frame = shown.PlaceOf(rack.FindAncestorOfType<Border>()!);
        var slots = shown.Visible<Border>().Where(border => border.Classes.Contains("slot")).Select(shown.PlaceOf).ToList();
        var first = slots.Where(slot => slot.Top == slots[0].Top).ToList();

        // Whole pixels: one of them can be left over, none can go past the other side.
        var (left, right) = (first.Min(slot => slot.Left) - frame.Left, frame.Right - first.Max(slot => slot.Right));
        Assert.InRange(right, left - 1.01, left + 1.01);
        Assert.All(first, slot => Assert.Equal(first[0].Width, slot.Width, 1.01));
    }

    [AvaloniaTheory]
    [InlineData("site, library", 1000, 16)]
    [InlineData("site, achievements", 1000, 16)]
    [InlineData("site, game", 1000, 16)]
    [InlineData("site, library", 480, 12)]
    public async Task The_content_starts_close_to_the_top(string screen, int width, int space)
    {
        using var shown = await ShownWindow.OpenAsync(screen, new Size(width, 700));
        var line = shown.PlaceOf(Section(shown, "Biblioteca").FindAncestorOfType<Grid>()!).Bottom + 12;
        var page = shown.Visible<StackPanel>().First(panel => panel.Classes.Contains("page"));
        var first = page.Children.First(child => child.IsVisible && child.Bounds.Height > 0);

        Assert.InRange(shown.PlaceOf(first).Top - line, 0, space + 1);
    }

    [AvaloniaFact]
    public async Task The_fields_and_the_bars_have_the_look_of_the_design()
    {
        using var shown = await ShownWindow.OpenAsync("site, library");
        var box = shown.Visible<ComboBox>().First();
        var face = box.GetVisualDescendants().OfType<Border>().First(border => border.Name == "border");
        Assert.Equal(new CornerRadius(7), face.CornerRadius);
        box.Focus(NavigationMethod.Tab);
        shown.Press(Key.Enter);
        Assert.True(box.IsDropDownOpen);
        var popup = box.GetVisualDescendants().OfType<Popup>().Single();
        var list = Assert.IsType<Border>(popup.Child);
        Assert.Equal(new CornerRadius(7), list.CornerRadius);
    }

    [AvaloniaFact]
    public async Task The_row_of_cards_of_the_page_has_a_thin_bar()
    {
        using var shown = await ShownWindow.OpenAsync("site, game", ShownWindow.Smallest);
        var bar = shown.Window.GetVisualDescendants().OfType<ScrollBar>()
            .First(found => found.Orientation == Avalonia.Layout.Orientation.Horizontal && found.IsVisible);

        Assert.InRange(bar.Bounds.Height, 1, 8);
    }

    [AvaloniaFact]
    public async Task The_box_to_pick_a_folder_has_the_look_of_the_design()
    {
        var desk = new TestDesk(texts: Texts.Shared);
        desk.With(new GameSphere_desktop.Discovery.FoundGame(
            "Farol", GameSphere_desktop.Discovery.GameStore.Folder, "/pc/disk/Farol", null, null, false));
        await desk.ImportAsync();
        desk.Main.ShowValidate();
        using var shown = new ShownWindow(desk);
        var box = shown.Visible<CheckBox>().First();

        var face = box.GetVisualDescendants().OfType<Border>().First(border => border.Name == "box");

        Assert.Equal((22d, new CornerRadius(3)), (face.Bounds.Width, face.CornerRadius));
    }

    [AvaloniaTheory]
    [InlineData("All")]
    [InlineData("Done")]
    public async Task The_chosen_filter_of_the_page_is_the_marked_one(string value)
    {
        using var shown = await ShownWindow.OpenAsync("site, game");
        var sheet = shown.Desk.Main.Library.Sheet;
        sheet.Filter = sheet.Filters.Single(filter => filter.Value == value);
        shown.Settle();

        var marked = shown.Visible<RadioButton>()
            .Where(button => button.GroupName == "achievements" && button.IsChecked == true)
            .Select(button => ((FilterOption)button.DataContext!).Value);

        Assert.Equal([value], marked);
    }

    [AvaloniaFact]
    public async Task What_was_won_is_yellow_in_the_card_the_page_and_the_level()
    {
        using var shown = await ShownWindow.OpenAsync("site, library");
        var account = shown.Visible<Button>().First(button => button.Classes.Contains("account"));
        Assert.True(EarnedPixels(shown, shown.PlaceOf(account)) > 0);

        var card = shown.Visible<Button>().Where(button => button.Classes.Contains("gameCard"))
            .First(button => ((LibraryCardViewModel)button.DataContext!).Title == "Hades");
        var drawn = card.GetVisualDescendants().OfType<MemoryCard>().Single();
        var place = shown.PlaceOf(drawn);
        // Under the label, on the body of the card.
        Assert.True(EarnedPixels(shown, place.WithY(place.Y + (place.Height * 0.78)).WithHeight(place.Height * 0.2)) > 0);
        Assert.Empty(drawn.GetVisualDescendants().OfType<BlockBar>());

        shown.Desk.Main.Library.OpenCard((LibraryCardViewModel)card.DataContext!);
        await TestDesk.Until(() => !shown.Desk.Session.Library.IsReadingGame);
        shown.Settle();
        var bar = shown.Visible<BlockBar>().First();
        Assert.True(EarnedPixels(shown, shown.PlaceOf(bar)) > 0);
    }

    [AvaloniaFact]
    public void One_of_twelve_already_shows_some_of_a_block()
    {
        var window = new Window
        {
            Width = 200, Height = 60, Content = new BlockBar { Ratio = 1.0 / 500, Width = 120, Height = 20, IsEarned = true },
        };
        window.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using var frame = window.CaptureRenderedFrame()!;
        var stride = frame.PixelSize.Width * 4;
        var bytes = new byte[stride * frame.PixelSize.Height];
        var handle = System.Runtime.InteropServices.GCHandle.Alloc(bytes, System.Runtime.InteropServices.GCHandleType.Pinned);
        frame.CopyPixels(new PixelRect(frame.PixelSize), handle.AddrOfPinnedObject(), bytes.Length, stride);
        handle.Free();
        window.Close();

        var yellow = Enumerable.Range(0, bytes.Length / 4)
            .Count(i => bytes[(i * 4) + 1] == Earned.G && Math.Max(bytes[i * 4], bytes[(i * 4) + 2]) == Earned.R
                && Math.Min(bytes[i * 4], bytes[(i * 4) + 2]) == Earned.B);

        Assert.True(yellow >= 10, $"{yellow} pixels");
    }

    [AvaloniaTheory]
    [InlineData(480, false)]
    [InlineData(1000, true)]
    public async Task The_first_step_of_the_smallest_window_has_no_big_card(int width, bool isShown)
    {
        using var shown = await ShownWindow.OpenAsync("link", new Size(width, 560));

        var card = Assert.Single(shown.Visible<Border>(), border => border.Classes.Contains("linkCard"));
        Assert.Equal(isShown, card.Bounds.Height > 0);
    }

    [AvaloniaFact]
    public async Task The_menu_of_the_account_and_the_tips_have_the_look_of_the_design()
    {
        using var shown = await ShownWindow.OpenAsync("site, library");
        var account = shown.Visible<Button>().First(button => button.Classes.Contains("account"));
        account.Focus(NavigationMethod.Tab);
        shown.Press(Key.Enter);
        var content = (Control)((Flyout)account.Flyout!).Content!;
        var presenter = content.FindAncestorOfType<FlyoutPresenter>()!;
        Assert.Equal((new CornerRadius(7), new Thickness(1)), (presenter.CornerRadius, presenter.BorderThickness));
        Assert.All(
            content.GetVisualDescendants().OfType<Button>(),
            button => Assert.Equal(content.Bounds.Width, button.Bounds.Width, 0.5));
        account.Flyout.Hide();

        var card = shown.Visible<Button>().First(button => button.Classes.Contains("gameCard"));
        ToolTip.SetIsOpen(card, true);
        shown.Settle();
        var tip = (ToolTip)card.GetValue(Avalonia.Controls.Diagnostics.ToolTipDiagnostics.ToolTipProperty)!;
        Assert.Equal(new CornerRadius(7), tip.CornerRadius);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task What_is_chosen_in_the_menu_of_the_account_is_done_and_closes_it(bool isUnlink)
    {
        using var shown = await ShownWindow.OpenAsync("site, library");
        var account = shown.Visible<Button>().Single(button => button.Flyout is not null);
        account.Flyout!.ShowAt(account);
        shown.Settle();
        var content = (Control)((Flyout)account.Flyout).Content!;
        var item = content.GetVisualDescendants().OfType<Button>()
            .Single(button => button.Content as string == Texts.Shared[isUnlink ? TextKey.Unlink : TextKey.SeeProfile]);
        var root = TopLevel.GetTopLevel(item)!;
        var at = item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), root)!.Value;

        root.MouseDown(at, MouseButton.Left);
        root.MouseUp(at, MouseButton.Left);
        shown.Settle();

        Assert.False(account.Flyout.IsOpen);
        if (isUnlink)
        {
            Assert.True(shown.Desk.Main.HasDialog);
        }
        else
        {
            Assert.Single(shown.Desk.Desktop.Opened);
        }
    }
}
