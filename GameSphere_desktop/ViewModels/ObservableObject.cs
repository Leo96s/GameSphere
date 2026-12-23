using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace GameSphere_desktop.ViewModels;

/// <summary>Tells the window when a value changes.</summary>
public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        Raise(name);
        return true;
    }

    protected void Raise(string? name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    /// <summary>Everything can be different, as after the language changes.</summary>
    protected void RaiseAll() => Raise(string.Empty);
}
