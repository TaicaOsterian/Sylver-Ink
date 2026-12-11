namespace SylverInk.XAML;

/// <summary>
/// Interaction logic for Update.xaml
/// </summary>
public sealed partial class Update : Window
{
    internal UpdateViewModel ViewModel => (UpdateViewModel)DataContext;

    internal Update()
    {
        DataContext = new UpdateViewModel();
        InitializeComponent();
    }

    private void Drag(object? sender, MouseButtonEventArgs e) => DragMove();

    private void Update_Loaded(object sender, RoutedEventArgs e)
    {
        CancelButton.Focus();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape when ViewModel.CancelCommand.CanExecute(null):
                ViewModel.CancelCommand.Execute(null);
                Close();
                e.Handled = true;
                break;
        }
    }
}
