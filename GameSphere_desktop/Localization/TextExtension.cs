using System.ComponentModel;
using Avalonia.Data;
using Avalonia.Markup.Xaml;

namespace GameSphere_desktop.Localization;

/// <summary>A text in a view, as <c>{l:Text Cancel}</c>. Follows the language.</summary>
public sealed class TextExtension(TextKey key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) =>
        CompiledBinding.Create<LiveText, string>(text => text.Value, LiveText.For(key), mode: BindingMode.OneWay);
}

/// <summary>One text of <see cref="Texts.Shared"/>. There is a single one for each key, whatever the number of views.</summary>
internal sealed class LiveText : INotifyPropertyChanged
{
    private static readonly Dictionary<TextKey, LiveText> Known = [];
    private readonly TextKey _key;

    private LiveText(TextKey key)
    {
        _key = key;
        Texts.Shared.PropertyChanged += (_, _) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Value => Texts.Shared[_key];

    /// <summary>Only for the thread of the window.</summary>
    public static LiveText For(TextKey key) => Known.TryGetValue(key, out var text) ? text : Known[key] = new LiveText(key);
}
