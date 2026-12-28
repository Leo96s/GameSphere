using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Views.Controls;

public sealed record CardRow(IReadOnlyList<LibraryCardViewModel> Cards, int Columns);

/// <summary>
/// The cards of the library, as many in a row as the width takes. Works by rows, so that hundreds of games only make those
/// on the screen.
/// </summary>
public sealed class CardRack : ItemsControl
{
    private const double CardWidth = 190;
    private const double Gap = 16;
    private const int Fewest = 2;

    public static readonly StyledProperty<IReadOnlyList<LibraryCardViewModel>?> CardsProperty =
        AvaloniaProperty.Register<CardRack, IReadOnlyList<LibraryCardViewModel>?>(nameof(Cards));

    private int _columns = Fewest;

    public IReadOnlyList<LibraryCardViewModel>? Cards
    {
        get => GetValue(CardsProperty);
        set => SetValue(CardsProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(ItemsControl);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == CardsProperty)
        {
            MakeRows();
        }
        else if (change.Property == BoundsProperty && Bounds.Width > 0)
        {
            var columns = Math.Max(Fewest, (int)((Bounds.Width + Gap) / (CardWidth + Gap)));
            if (columns != _columns)
            {
                _columns = columns;
                MakeRows();
            }
        }
    }

    private void MakeRows()
    {
        // Known before, because the cards of now leave with their rows.
        var card = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Button focused && this.IsVisualAncestorOf(focused)
            ? focused.DataContext as LibraryCardViewModel
            : null;
        ItemsSource = (Cards ?? []).Chunk(_columns).Select(cards => new CardRow(cards, _columns)).ToList();
        if (card is not null)
        {
            // The card is made again, so the keyboard goes to the new one, after the layout.
            Dispatcher.UIThread.Post(() => GiveBack(card), DispatcherPriority.Loaded);
        }
    }

    private void GiveBack(LibraryCardViewModel card)
    {
        // The person may have gone somewhere else meanwhile.
        if (TopLevel.GetTopLevel(this)?.FocusManager is not { } manager
            || manager.GetFocusedElement() is Visual { IsEffectivelyVisible: true } now && now.IsAttachedToVisualTree())
        {
            return;
        }

        var cards = this.GetVisualDescendants().OfType<Button>().Where(button => button.DataContext is LibraryCardViewModel).ToList();
        (cards.FirstOrDefault(button => button.DataContext == card) ?? cards.FirstOrDefault())?.Focus(NavigationMethod.Tab);
    }
}
