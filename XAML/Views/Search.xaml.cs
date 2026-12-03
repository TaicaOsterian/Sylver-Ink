namespace SylverInk.XAML;

/// <summary>
/// Interaction logic for Search.xaml
/// </summary>
public sealed partial class Search : Window
{
    internal SearchViewModel ViewModel => (SearchViewModel)DataContext;

    internal Search()
    {
        DataContext = new SearchViewModel();
        ViewModel.RequestClose += (_, _) => Close();
        InitializeComponent();
        CreateContextMenu();
    }

    private void ContextDelete(object? sender, RoutedEventArgs e)
    {
        if (RecentSelection is null)
            return;

        if (MessageBox.Show(Strings.ConfirmDeleteNote, Strings.Title_Notification, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.No)
            return;

        CommonUtils.Settings.SearchResults.Remove(RecentSelection);
        CurrentDatabase.DeleteRecord(RecentSelection);
        EventBus.Publish(new NotesChangedEvent(CurrentDatabase));
    }

    private void ContextOpen(object? sender, RoutedEventArgs e)
    {
        if (RecentSelection is null)
            return;

        OpenQuery(RecentSelection);
        EventBus.Publish(new NotesChangedEvent(CurrentDatabase));
    }
    private void CreateContextMenu()
    {
        ContextMenu menu = new()
        {
            DataContext = CommonUtils.Settings
        };

        MenuItem itemOpen = new()
        {
            Header = Strings.Word_Open,
            Style = (Style)Application.Current.FindResource("ContextMenuItemStyle")
        };

        MenuItem itemDelete = new()
        {
            Header = Strings.Word_Delete,
            Style = (Style)Application.Current.FindResource("ContextMenuItemStyle")
        };

        itemOpen.Click += ContextOpen;
        itemDelete.Click += ContextDelete;

        menu.Items.Add(itemOpen);
        menu.Items.Add(itemDelete);

        Results.ContextMenu = menu;
    }

    private void Drag(object? sender, MouseButtonEventArgs e) => DragMove();

    private void ListItemChosen(object? sender, MouseButtonEventArgs e)
    {
        if (sender is not ListBox box)
            return;

        if (box.SelectedItem is not NoteRecord record)
            return;

        RecentSelection = record;

        if (e.ChangedButton == MouseButton.Right)
            return;

        OpenQuery(record, scrollTo: ViewModel.QueryString);
        EventBus.Publish(new NotesChangedEvent(CurrentDatabase));
    }

    private void OnClose(object? sender, EventArgs e)
    {
        ViewModel.CancelSearch();
        CommonUtils.Settings.SearchResults.Clear();
        EventBus.Publish(new NotesChangedEvent(CurrentDatabase));
    }

    protected override async void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        EventBus.Publish(new NotesChangedEvent(CurrentDatabase));

        if (string.IsNullOrWhiteSpace(ViewModel.QueryString))
        {
            CommonUtils.Settings.SearchResults.Clear();

            var token = ViewModel.StartNewSearch();
            try
            {
                await ViewModel.SearchCurrentDatabase(token);
            }
            catch (Exception ex)
            {
                App.LogException(ex);
                return;
            }
        }
    }
}
