using Avalonia;
using Avalonia.Controls;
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

    private void MakeRows() => ItemsSource = (Cards ?? []).Chunk(_columns).Select(cards => new CardRow(cards, _columns)).ToList();
}
