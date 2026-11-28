namespace SylverInk.XAML;

/// <summary>
/// Interaction logic for Trim.xaml
/// </summary>
public sealed partial class Trim : Window
{
    internal TrimViewModel ViewModel => (TrimViewModel)DataContext;

    internal Trim()
    {
        DataContext = new TrimViewModel();
        ViewModel.RequestClose += (_, _) => Close();
        InitializeComponent();
    }

    private void Drag(object? sender, MouseButtonEventArgs e) => DragMove();
}
