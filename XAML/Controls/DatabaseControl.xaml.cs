using System.Windows.Threading;

namespace SylverInk.XAML.Controls;

/// <summary>
/// Interaction logic for DatabaseControl.xaml
/// </summary>
public sealed partial class DatabaseControl : UserControl
{
    private DispatcherTimer? _resizeTimer;

    internal static readonly DependencyProperty DatabaseProperty =
        DependencyProperty.RegisterAttached(
            "Database",
            typeof(Database),
            typeof(DatabaseControl),
            new PropertyMetadata(null, OnDatabaseChanged));

    internal double NoteListActualHeight => RecentNotesBox.ActualHeight;
    internal double NoteListActualWidth => RecentNotesBox.ActualWidth;
    internal DatabaseControlViewModel ViewModel => (DatabaseControlViewModel)DataContext;

    internal DatabaseControl()
    {
        DataContext = new DatabaseControlViewModel();
        InitializeComponent();
    }

    internal void ChangeView() => ViewModel.ChangeView();

    private void ContextDelete(object? sender, RoutedEventArgs e)
    {
        if (RecentSelection is null)
            return;

        if (MessageBox.Show(Strings.ConfirmDeleteNote, Strings.Title_Notification, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.No)
            return;

        CurrentDatabase.DeleteRecord(RecentSelection);
        ResetViewport();
    }

    private void ContextOpen(object? sender, RoutedEventArgs e)
    {
        if (RecentSelection is null)
            return;

        OpenQuery(RecentSelection);
    }

    private void Controller_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TabControl control)
            return;

        switch (e.Key)
        {
            case Key.Left when (Keyboard.Modifiers & ModifierKeys.Control) != 0:
                if (control.Items.Count < 2)
                    break;

                if (control.SelectedIndex == 0)
                    control.SelectedIndex = control.Items.Count - 1;
                else
                    control.SelectedIndex--;

                e.Handled = true;
                break;

            case Key.Right when (Keyboard.Modifiers & ModifierKeys.Control) != 0:
                if (control.Items.Count < 2)
                    break;

                if (control.SelectedIndex == control.Items.Count - 1)
                    control.SelectedIndex = 0;
                else
                    control.SelectedIndex++;

                e.Handled = true;
                break;
        }
    }

    private void Controller_SelectionChanged(object sender, SelectionChangedEventArgs e) => ResetViewport();

    internal static Database GetDatabase(DependencyObject source) => (Database)source.GetValue(DatabaseProperty);

    private void ListItemChosen(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ListBox { SelectedItem: NoteRecord record })
            return;

        RecentSelection = record;

        // We set the recent selection on any click, but only open it on a left button click. This makes it easier for the context menu to grab the affected note when needed.
        if (e.ChangedButton == MouseButton.Right)
            return;

        OpenQuery(RecentSelection);
    }

    private static void OnDatabaseChanged(DependencyObject source, DependencyPropertyChangedEventArgs e)
    {
        if (source is not DatabaseControl)
            return;

        EventBus.Publish(new NotesChangedEvent(GetDatabase(source)));
    }

    private void PlusTab_IsKeyboardFocusWithinChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        // When a tab is switched via keyboard, the controller defaults to inner-focusing the toolbar buttons.
        // This isn't very useful, and can cause visual disorientation, so substitute it for focusing the recent notes pane.
        if (e.Property != IsKeyboardFocusWithinProperty)
            return;

        if (e.NewValue is false)
            return;

        RecentNotesBox.Focus();
    }

    private void RecentNoteKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not ListBox { SelectedItem: NoteRecord record })
            return;

        switch (e.Key)
        {
            case Key.D when (Keyboard.Modifiers & ModifierKeys.Control) != 0:
                var db = record.DB;
                db?.DeleteRecord(record);
                EventBus.Publish(new NotesChangedEvent(db));
                e.Handled = true;
                break;
            case Key.Enter:
            case Key.Space:
                RecentSelection = record;
                OpenQuery(record);
                e.Handled = true;
                break;
        }
    }

    private void ResetViewport()
    {
        var window = Window.GetWindow(this);
        if (window is null)
            return;

        var viewModel = (MainWindowViewModel)window.DataContext;
        var dpi = VisualTreeHelper.GetDpi(this);
        viewModel.OnViewportMetricsChanged(NoteListActualWidth, NoteListActualHeight, dpi.PixelsPerInchY);
    }

    private void RecentNotesBox_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        e.Handled = true;

        if (e.NewSize == e.PreviousSize)
            return;

        if (_resizeTimer == null)
        {
            _resizeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            _resizeTimer.Tick += (s, args) =>
            {
                _resizeTimer.Stop();
                ResetViewport();
            };
        }

        _resizeTimer.Stop();
        _resizeTimer.Start();
    }

    internal static void SetDatabase(DependencyObject source, Database value) => source.SetValue(DatabaseProperty, value);
}
