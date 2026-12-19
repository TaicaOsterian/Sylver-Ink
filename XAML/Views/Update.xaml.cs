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
        ViewModel.RequestClose += (_, _) => Close();
        InitializeComponent();
    }

    private void Drag(object? sender, MouseButtonEventArgs e) => DragMove();

    private void Update_Loaded(object sender, RoutedEventArgs e)
    {
        CancelButton.Focus();
    }
}
