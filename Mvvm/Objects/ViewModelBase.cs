using SylverInk.Mvvm.Services;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SylverInk.Mvvm.Objects;

public abstract class ViewModelBase : INotifyPropertyChanged
{
    public static ContextSettings AppSettings => Settings;
    public static readonly IDialogService DialogService = new DialogService();

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? name = null)
    {
        try
        {
            if (PropertyChanged is null)
                return;

            if (IsShuttingDown)
                return;

            Concurrent(PropertyChanged.Invoke, this, new PropertyChangedEventArgs(name));
        }
        catch (Exception e)
        {
            App.LogException(e);
            return;
        }
    }
}
