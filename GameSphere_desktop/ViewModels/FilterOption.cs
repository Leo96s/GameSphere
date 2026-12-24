namespace GameSphere_desktop.ViewModels;

/// <summary>One of a few choices, with a text that follows the language. The same instance stays selected.</summary>
/// <param name="choose">Runs when a button marks it as the chosen one.</param>
public sealed class FilterOption(string value, Func<string> text, Action<FilterOption>? choose = null) : ObservableObject
{
    private bool _isChosen;

    public string Value { get; } = value;

    public string Text => text();

    public bool IsChosen
    {
        get => _isChosen;
        set
        {
            if (Set(ref _isChosen, value) && value)
            {
                choose?.Invoke(this);
            }
        }
    }

    public void Refresh() => Raise(nameof(Text));

    public override string ToString() => Text;
}
