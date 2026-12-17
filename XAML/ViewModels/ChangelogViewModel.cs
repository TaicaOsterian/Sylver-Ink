namespace SylverInk.XAML.ViewModels;

internal sealed class ChangelogViewModel : ViewModelBase
{
    public ICommand CloseCommand { get; }

    public EventHandler? RequestClose;

    internal ChangelogViewModel()
    {
        CloseCommand = new RelayCommand(_ => RequestClose?.Invoke(null, EventArgs.Empty));
    }
}
