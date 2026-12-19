using SylverInk.XAML;

namespace SylverInk.Mvvm;

internal sealed class DialogService : IDialogService
{
    public string? ShowDialog<TViewModel>(TViewModel viewModel, Window? owner = null) where TViewModel : IDialogViewModel
    {
        var dialogWindow = new InputDialog
        {
            DataContext = viewModel,
            Owner = owner ?? Application.Current.MainWindow,
        };

        void OnRequestClose(bool? dialogResult)
        {
            viewModel.RequestClose -= OnRequestClose;
            if (dialogResult is not true)
                viewModel.DialogResult = string.Empty;
            dialogWindow.Close(dialogResult);
        }

        viewModel.RequestClose += OnRequestClose;

        return dialogWindow.ShowDialog() is true ? viewModel.DialogResult : null;
    }
}
