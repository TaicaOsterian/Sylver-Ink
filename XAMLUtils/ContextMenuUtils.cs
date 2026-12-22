namespace SylverInk.XAMLUtils;

internal static class ContextMenuUtils
{
    internal static void ContextDelete(object? sender, RoutedEventArgs e)
    {
        if (RecentSelection is null)
            return;

        if (MessageBox.Show(Strings.ConfirmDeleteNote, Strings.Title_Notification, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.No)
            return;

        CommonUtils.Settings.SearchResults.Remove(RecentSelection);
        CurrentDatabase.DeleteRecord(RecentSelection);
        EventBus.Publish(new NotesChangedEvent(CurrentDatabase));
    }

    internal static void ContextOpen(object? sender, RoutedEventArgs e)
    {
        if (RecentSelection is null)
            return;

        OpenQuery(RecentSelection);
        EventBus.Publish(new NotesChangedEvent(CurrentDatabase));
    }
}
