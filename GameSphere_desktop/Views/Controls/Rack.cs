using Avalonia;
using Avalonia.Controls;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Views.Controls;

/// <param name="Game">Null for an empty place.</param>
public sealed record RackCell(GameViewModel? Game)
{
    public bool HasGame => Game is not null;
}

public sealed record RackRow(IReadOnlyList<RackCell> Cells, int Columns);

/// <summary>The rack of memory cards. Works by rows, so that a rack of hundreds only makes the rows that are on the screen.</summary>
public sealed class Rack : ItemsControl
{
    public static readonly StyledProperty<IReadOnlyList<GameViewModel>?> GamesProperty =
        AvaloniaProperty.Register<Rack, IReadOnlyList<GameViewModel>?>(nameof(Games));

    public static readonly StyledProperty<int> HolesProperty = AvaloniaProperty.Register<Rack, int>(nameof(Holes));

    public static readonly StyledProperty<int> ColumnsProperty = AvaloniaProperty.Register<Rack, int>(nameof(Columns), 8);

    public IReadOnlyList<GameViewModel>? Games
    {
        get => GetValue(GamesProperty);
        set => SetValue(GamesProperty, value);
    }

    /// <summary>The empty places after the games.</summary>
    public int Holes
    {
        get => GetValue(HolesProperty);
        set => SetValue(HolesProperty, value);
    }

    public int Columns
    {
        get => GetValue(ColumnsProperty);
        set => SetValue(ColumnsProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == GamesProperty || change.Property == HolesProperty || change.Property == ColumnsProperty)
        {
            MakeRows();
        }
    }

    private void MakeRows() => ItemsSource = (Games ?? [])
        .Select(game => new RackCell(game))
        .Concat(Enumerable.Repeat(new RackCell(null), Holes))
        .Chunk(Columns)
        .Select(cells => new RackRow(cells, Columns))
        .ToList();
}
