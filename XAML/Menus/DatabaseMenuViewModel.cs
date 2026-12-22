using System.Globalization;

namespace SylverInk.XAML.Menus;

internal sealed class DatabaseMenuViewModel : ViewModelBase
{
    private Properties? _properties;
    private Trim? _trim;

    public ICommand BackupDatabaseCommand { get; }
    public ICommand CloseDatabaseCommand { get; }
    public ICommand PropertiesCommand { get; }
    public ICommand RenameDatabaseCommand { get; }
    public ICommand TrimDatabaseCommand { get; }

    internal DatabaseMenuViewModel()
    {
        BackupDatabaseCommand = new RelayCommand(MenuBackup);
        CloseDatabaseCommand = new RelayCommand(MenuClose, CanCloseDatabase);
        PropertiesCommand = new RelayCommand(MenuProperties);
        RenameDatabaseCommand = new RelayCommand(MenuRename);
        TrimDatabaseCommand = new RelayCommand(MenuTrim);
    }

    private static bool CanCloseDatabase(object? param) => Databases.Count > 1;

    private static void MenuBackup(object? param) => CurrentDatabase.MakeBackup();

    private static void MenuClose(object? param)
    {
        if (CurrentDatabase.Changed)
        {
            var res = MessageBox.Show(Strings.ExitMessage_SaveWork, Strings.Title_Notification, MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);
            if (res == MessageBoxResult.Cancel)
                return;
            if (res == MessageBoxResult.Yes)
                CurrentDatabase.Save();
        }

        RemoveDatabase(CurrentDatabase);
        EventBus.Publish(new NotesChangedEvent(CurrentDatabase));
    }

    private void MenuProperties(object? param)
    {
        _properties?.Close();
        _properties = new();
        _properties.Show();
    }

    private void MenuRename(object? param)
    {
        if (CurrentDatabase == null)
            return;

        var currentName = CurrentDatabase.Name;

        var dialog = new InputDialogViewModel()
        {
            AutomationHelpText = Strings.HelpText_Rename!,
            AutomationName = Strings.Word_Rename!,
            DialogText = currentName,
        };

        string? newName = DialogService.ShowDialog(dialog);
        if (newName is null || string.IsNullOrWhiteSpace(newName) || newName.Equals(currentName, StringComparison.OrdinalIgnoreCase))
            return;

        foreach (Database db in Databases)
        {
            if (!newName.Equals(db.Name, StringComparison.OrdinalIgnoreCase))
                continue;

            EventBus.Publish(new NotificationRequestedEvent(Strings.Message_DatabaseExists!));
            return;
        }

        foreach (char pc in InvalidPathChars)
        {
            if (!newName.Contains(pc))
                continue;

            MessageBox.Show(string.Format(CultureInfo.CurrentCulture, CacheMessageInvalidPath, pc), Strings.Title_Error, MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        CurrentDatabase.Rename(newName);
        EventBus.Publish(new NotesChangedEvent(CurrentDatabase));
    }

    private void MenuTrim(object? param)
    {
        _trim?.Close();
        _trim = new();
        _trim.Show();
    }
}
