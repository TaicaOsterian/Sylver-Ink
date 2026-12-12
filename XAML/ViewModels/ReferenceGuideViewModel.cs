namespace SylverInk.XAML.ViewModels;

internal sealed class ReferenceGuideViewModel : ViewModelBase
{
    public ICommand CloseCommand { get; }

    public EventHandler? RequestClose;

    internal ReferenceGuideViewModel()
    {
        CloseCommand = new RelayCommand(_ => RequestClose?.Invoke(null, EventArgs.Empty));
    }
}
