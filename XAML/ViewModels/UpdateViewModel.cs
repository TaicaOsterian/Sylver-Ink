namespace SylverInk.XAML.ViewModels;

internal sealed class UpdateViewModel : ViewModelBase
{
    private double _progress;

    public double Progress
    {
        get => _progress;
        set
        {
            _progress = value;
            OnPropertyChanged();
        }
    }

    internal event EventHandler? RequestClose;

    public ICommand CancelCommand { get; }
    public ICommand CloseCommand { get; }

    internal UpdateViewModel()
    {
        CancelCommand = new RelayCommand(Cancel);
        CloseCommand = new RelayCommand(_ => RequestClose?.Invoke(null, EventArgs.Empty));
    }

    private void Cancel(object? param = null)
    {
        UpdateHandler.CancelUpdate();
        CloseCommand.Execute(null);
    }
}
