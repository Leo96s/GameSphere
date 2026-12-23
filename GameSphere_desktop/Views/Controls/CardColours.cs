using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace GameSphere_desktop.Views.Controls;

/// <summary>The colours of the memory cards, by number. A negative number is the card of this PC.</summary>
public static class CardColours
{
    public static IValueConverter ToBrush { get; } = new FuncValueConverter<int, IBrush>(number => new ImmutableSolidColorBrush(Get(number)));

    public static Color Get(int number) => Find<Color>(number < 0 ? "CardColourPc" : "CardColour" + number.ToString(CultureInfo.InvariantCulture));

    public static T? Find<T>(string key) =>
        Application.Current is { } app && app.TryGetResource(key, null, out var value) && value is T found ? found : default;

    /// <summary>The same as <c>color-mix</c> of the design.</summary>
    public static IBrush Mix(Color colour, double share, Color with)
    {
        return new ImmutableSolidColorBrush(Color.FromRgb(Blend(colour.R, with.R), Blend(colour.G, with.G), Blend(colour.B, with.B)));

        byte Blend(byte one, byte other) => (byte)Math.Round((one * share) + (other * (1 - share)));
    }
}
