using System.Globalization;
using System.Reflection;

namespace SylverInk.XAML;

/// <summary>
/// Interaction logic for Changelog.xaml
/// </summary>
public sealed partial class Changelog : Window
{
    internal bool IsClosed { get; private set; }
    internal ChangelogViewModel ViewModel => (ChangelogViewModel)DataContext;

    internal Changelog()
    {
        DataContext = new ChangelogViewModel();
        ViewModel.RequestClose += (_, _) => Close();
        InitializeComponent();
    }

    private void Drag(object? sender, MouseButtonEventArgs e) => DragMove();

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        IsClosed = true;
    }

    private void PreviewMouseLeftDown(object sender, MouseButtonEventArgs e) => ImageContainer.DetectImageDoubleClick(sender, e);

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

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        using Stream? stream = GetResourceStream("SylverInk.CHANGELOG");
        if (stream is null)
            return;

        using var reader = new StreamReader(stream);
        ViewBox.Document = TextConverter.Parse(reader.ReadToEnd(), TextFormat.Markdown);
        ViewBox.Document.IsHyphenationEnabled = true;

        TitleLabel.FontSize = CommonUtils.Settings.MainFontSize + 4.0;
        TitleLabelBlock.Text = string.Format(CultureInfo.CurrentCulture, CacheWhatsNewFormat.Format, Assembly.GetExecutingAssembly().GetName().Version?.ToString(3));
    }
}
