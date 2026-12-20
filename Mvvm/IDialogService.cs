namespace SylverInk.Mvvm;

public interface IDialogService
{
    string? ShowDialog<TViewModel>(TViewModel viewModel, Window? owner = null) where TViewModel : IDialogViewModel;
}

public interface IDialogViewModel
{
    public string? DialogText { get; set; }
    event Action<bool?>? RequestClose;
}
