using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace WinScrub.Gui.Helpers;

/// <summary>
/// Minimal friendly base for bindable row objects.
/// </summary>
public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void RaisePropertyChanged(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    /// <summary>
    /// Alias used across view models for brevity.
    /// </summary>
    protected void Raise(string propertyName)
    {
        RaisePropertyChanged(propertyName);
    }

    /// <summary>
    /// Public raise so related rows can refresh computed properties from view models.
    /// </summary>
    public void OnPropertyChangedPublic(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        if (!string.IsNullOrEmpty(propertyName))
        {
            RaisePropertyChanged(propertyName!);
        }

        return true;
    }
}
