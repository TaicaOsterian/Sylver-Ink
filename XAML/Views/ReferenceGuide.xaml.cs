namespace SylverInk.XAML;

/// <summary>
/// Interaction logic for ReferenceGuide.xaml
/// </summary>
public sealed partial class ReferenceGuide : Window
{
    internal ReferenceGuideViewModel ViewModel => (ReferenceGuideViewModel)DataContext;

    internal ReferenceGuide()
    {
        DataContext = new ReferenceGuideViewModel();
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
