namespace SylverInk.XAML;

public sealed partial class Import : Window
{
    internal ImportViewModel ViewModel => (ImportViewModel)DataContext;

    internal Import()
    {
        DataContext = new ImportViewModel();
        ViewModel.RequestClose += (_, _) => Close();
        InitializeComponent();
    }

    private void Drag(object? sender, MouseButtonEventArgs e) => DragMove();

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
