namespace SylverInk.XAML;

/// <summary>
/// Interaction logic for Help.xaml
/// </summary>
public sealed partial class About : Window
{
    internal AboutViewModel ViewModel => (AboutViewModel)DataContext;

    internal About()
    {
        DataContext = new AboutViewModel();
        ViewModel.RequestClose += (_, _) => Close();
        InitializeComponent();
    }

    private void Drag(object? sender, MouseButtonEventArgs e) => DragMove();

    private void FollowHyperlink(object? sender, System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                Close();
                e.Handled = true;
                break;
        }
    }
}
