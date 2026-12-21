using SylverInk.Mvvm.Services;

namespace SylverInk.XAML.ViewModels;

internal sealed class InputDialogViewModel : ViewModelBase, IDialogViewModel
{
    private string _automationHelpText = string.Empty;
    private string _automationName = string.Empty;
    private string? _cancelButtonContent = Strings.Word_Cancel;
    private string? _dialogText = string.Empty;
    private string? _saveButtonContent = Strings.Word_Save;

    public string AutomationHelpText
    {
        get => _automationHelpText;
        set
        {
            _automationHelpText = value;
            OnPropertyChanged();
        }
    }

    public string AutomationName
    {
        get => _automationName;
        set
        {
            _automationName = value;
            OnPropertyChanged();
        }
    }

    public string? CancelButtonContent
    {
        get => _cancelButtonContent;
        set
        {
            _cancelButtonContent = value;
            OnPropertyChanged();
        }
    }

    public string? DialogText
    {
        get => _dialogText;
        set
        {
            _dialogText = value;
            OnPropertyChanged();
        }
    }

    public string? SaveButtonContent
    {
        get => _saveButtonContent;
        set
        {
            _saveButtonContent = value;
            OnPropertyChanged();
        }
    }

    public ICommand CancelCommand { get; }
    public ICommand SaveCommand { get; }

    public event Action<bool?>? RequestClose;

    internal InputDialogViewModel()
    {
        CancelCommand = new RelayCommand(_ => RequestClose?.Invoke(false));
        SaveCommand = new RelayCommand(_ => RequestClose?.Invoke(true));
    }
}
