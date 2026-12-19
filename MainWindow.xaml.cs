using SylverInk.XAML.Controls;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Markup;

namespace SylverInk;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
public sealed partial class MainWindow : Window
{
    internal MainWindowViewModel ViewModel => (MainWindowViewModel)DataContext;

    internal MainWindow()
    {
        Language = XmlLanguage.GetLanguage(CultureInfo.CurrentCulture.Name);

        DataContext = new MainWindowViewModel();
        ViewModel.FileMenu.RequestSelectDatabase += SelectDatabaseTab;
        InitializeComponent();

        EventBus.Subscribe<NotificationRequestedEvent>(e =>
        {
            ShowTooltip(e.Message);

            // LiveSetting fires on text change only. Toggle a zero-width space if the same message arrives twice so screen readers re-announce.
            if (StatusAnnouncer.Text.Equals(e.Message, StringComparison.OrdinalIgnoreCase))
                StatusAnnouncer.Text = e.Message + "\u200B";
            else
                StatusAnnouncer.Text = e.Message;
        });
    }

    private void Drag(object? sender, MouseButtonEventArgs e) => DragMove();

    private async void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (IsShuttingDown) // Prevent redundant event handling.
            return;

        if (AbortRun)
        {
            Shutdown();
            return;
        }

        Settings.Save();

        if (!DatabaseChanged)
        {
            switch (MessageBox.Show(Strings.ExitMessage, Strings.Title_Notification, MessageBoxButton.YesNo, MessageBoxImage.Information))
            {
                case MessageBoxResult.No:
                    e.Cancel = true;
                    return;
                case MessageBoxResult.Yes:
                    Settings.GridEnabled = false;

                    foreach (Database db in Databases)
                    {
                        if (!File.Exists(db.DBFile))
                            db.Save();
                    }

                    Shutdown();
                    return;
            }
        }

        switch (MessageBox.Show(Strings.ExitMessage_SaveWork, Strings.Title_Notification, MessageBoxButton.YesNoCancel, MessageBoxImage.Information))
        {
            case MessageBoxResult.Cancel:
                e.Cancel = true;
                return;
            case MessageBoxResult.Yes:
                e.Cancel = true;
                Settings.GridEnabled = false;

                foreach (Database db in Databases)
                    Erase(GetLockFile(db.DBFile));

                await SaveDatabases();

                DatabaseChanged = false;
                Settings.Save();
                Shutdown();
                return;
            case MessageBoxResult.No:
                foreach (Database db in Databases)
                    Erase(GetLockFile(db.DBFile));
                Shutdown();
                return;
        }
    }

    private void MainWindow_SizeChanged(object? sender, SizeChangedEventArgs e) => PushViewportMetrics();

    private void MenuTabChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (DatabasesPanel.SelectedItem is not TabItem item)
            return;

        if (item.Content is not DatabaseControl dbControl)
            return;

        if (DatabaseControl.GetDatabase(dbControl) is not Database newDB)
            return;

        if (newDB.Equals(CurrentDatabase))
            return;

        CurrentDatabase = newDB;
        Settings.SearchResults.Clear();
        PushViewportMetrics();
        EventBus.Publish(new NotesChangedEvent(CurrentDatabase));
    }

    protected override void OnClosed(EventArgs e)
    {
        Microsoft.Win32.SystemEvents.UserPreferenceChanged -= SystemPreferenceChanged;
        HotKeyUtils.Release();
        base.OnClosed(e);
    }

    protected override async void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // Hotkey registration
        HotKeyUtils.Init();

        // Perform secondary initialization once the settings have been loaded and the environment configured.
        await HandleFinalInit();

        // If there are no active notes from last run, open an empty note and focus it.
        if (OpenQueries.Count == 0)
            CreateNewNote();

        // Refresh the display
        PushViewportMetrics();
        EventBus.Publish(new NotesChangedEvent(CurrentDatabase));

        File.Create(UpdateHandler.UpdateLockUri, 0).Close();

        // Check if we've just updated. If so, display the changelog and forego checking for another update.
        if (File.Exists(UpdateHandler.UpdateLockUri))
        {
            Erase(UpdateHandler.UpdateLockUri);
            ViewModel.HelpMenu.OpenChangelog(null);
            return;
        }

        // Check for updates. This is a blocking call, so it has to be the very last thing that we do on startup.
        Erase(SessionFile);
        Erase(UpdateHandler.TempUri);
        await UpdateHandler.CheckForUpdates();
    }

    private void PushViewportMetrics()
    {
        if (DatabasesPanel?.SelectedItem is not TabItem { Content: DatabaseControl control })
            return;

        var dpi = VisualTreeHelper.GetDpi(this);
        ViewModel.OnViewportMetricsChanged(
            control.NoteListActualWidth,
            control.NoteListActualHeight,
            dpi.PixelsPerInchY);
    }

    private void SelectDatabaseTab(string filePath)
    {
        foreach (TabItem item in DatabasesPanel.Items)
        {
            if (item.Content is not DatabaseControl dbControl)
                continue;

            if (DatabaseControl.GetDatabase(dbControl) is not Database db)
                continue;

            if (Path.GetFullPath(db.DBFile) != filePath)
                continue;

            DatabasesPanel.SelectedItem = item;
            EventBus.Publish(new NotesChangedEvent(db));
            break;
        }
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

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Shift) == 0)
            return;

        switch (e.Key)
        {
            case Key.Left when (Keyboard.Modifiers & ModifierKeys.Control) != 0:
                if (DatabasesPanel.Items.Count < 2)
                    break;

                if (DatabasesPanel.SelectedIndex == 0)
                    DatabasesPanel.SelectedIndex = DatabasesPanel.Items.Count - 1;
                else
                    DatabasesPanel.SelectedIndex--;

                e.Handled = true;
                break;

            case Key.Right when (Keyboard.Modifiers & ModifierKeys.Control) != 0:
                if (DatabasesPanel.Items.Count < 2)
                    break;

                if (DatabasesPanel.SelectedIndex == DatabasesPanel.Items.Count - 1)
                    DatabasesPanel.SelectedIndex = 0;
                else
                    DatabasesPanel.SelectedIndex++;

                e.Handled = true;
                break;
        }
    }
}
