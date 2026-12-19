using System.Globalization;

namespace SylverInk.XAML.Menus;

internal sealed class FileMenuViewModel : ViewModelBase
{
    private Import? _import;

    public ICommand BrowseFolderCommand { get; }
    public ICommand DeleteDatabaseCommand { get; }
    public ICommand ImportCommand { get; }
    public ICommand NewDatabaseCommand { get; }
    public ICommand OpenDatabaseCommand { get; }
    public ICommand OpenRecentFileCommand { get; }
    public ICommand SaveAsCommand { get; }
    public ICommand SaveLocalCommand { get; }

    internal event Action<string>? RequestSelectDatabase;

    internal FileMenuViewModel()
    {
        BrowseFolderCommand = new RelayCommand(MenuBrowseFolder);
        DeleteDatabaseCommand = new RelayCommand(MenuDelete, CanDeleteDatabase);
        ImportCommand = new RelayCommand(MenuImport);
        NewDatabaseCommand = new RelayCommand(MenuCreate);
        OpenDatabaseCommand = new RelayCommand(MenuOpen);
        OpenRecentFileCommand = new RelayCommand(MenuOpenRecent, CanOpenRecent);
        SaveAsCommand = new RelayCommand(MenuSaveAs);
        SaveLocalCommand = new RelayCommand(MenuSaveLocal, CanSaveLocal);
    }

    private static bool CanDeleteDatabase(object? param) => Databases.Count > 1;

    private static bool CanOpenRecent(object? param) => CommonUtils.Settings.RecentDatabases.Count > 0;

    private static bool CanSaveLocal(object? param) => !CurrentDatabase.DBFile.Contains(Subfolders[Subfolder.Databases]);

    private static void MenuBrowseFolder(object? param)
    {
        if (param is not string folder)
            return;

        var target = folder switch
        {
            _ when folder.Equals(Strings.Subfolder_Backups, SystemStringComparison) => Subfolders[Subfolder.Backups],
            _ when folder.Equals(Strings.Subfolder_Databases, SystemStringComparison) => Subfolders[Subfolder.Databases],
            _ => string.Empty
        };

        if (!Directory.Exists(target))
            return;

        Process.Start(new ProcessStartInfo
        {
            FileName = target,
            UseShellExecute = true,
            Verb = "open"
        });
    }

    private static void MenuCreate(object? param)
    {
        AddDatabase();
        EventBus.Publish(new NotesChangedEvent(CurrentDatabase));
    }

    private static void MenuDelete(object? param)
    {
        if (MessageBox.Show(Strings.Message_ConfirmDeleteDatabase, Strings.Title_Warning, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.No)
            return;

        RemoveDatabase(CurrentDatabase, true);
        EventBus.Publish(new NotesChangedEvent(CurrentDatabase));
    }

    private void MenuImport(object? param)
    {
        _import?.Close();
        _import = new();
        _import.Show();
    }

    private async void MenuOpen(object? param)
    {
        string dbFile = DialogDatabaseFileSelect(filterIndex: 2);
        if (string.IsNullOrWhiteSpace(dbFile))
            return;

        var path = Path.GetFullPath(dbFile);

        if (DatabaseFiles.Contains(path))
        {
            RequestSelectDatabase?.Invoke(path);
            return;
        }

        await Database.Create(dbFile);
        EventBus.Publish(new NotesChangedEvent(CurrentDatabase));
    }

    private async void MenuOpenRecent(object? param)
    {
        if (param is not string dbFile)
            return;

        var path = Path.GetFullPath(dbFile);

        if (DatabaseFiles.Contains(path))
        {
            RequestSelectDatabase?.Invoke(path);
            EventBus.Publish(new NotesChangedEvent(CurrentDatabase));
            return;
        }

        if (Path.Exists(path))
        {
            await Database.Create(dbFile);
            EventBus.Publish(new NotesChangedEvent(CurrentDatabase));
            return;
        }

        if (MessageBox.Show(string.Format(CultureInfo.CurrentCulture, CacheMessageFileMovedOrDeleted, path), Strings.Title_Warning, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.No)
            return;

        CommonUtils.Settings.RecentDatabases.Remove(new() { FullPath = path });
    }

    private static void MenuSaveAs(object? param)
    {
        var newPath = DialogDatabaseFileSelect(true, 2, CurrentDatabase.Name);
        if (string.IsNullOrWhiteSpace(newPath))
            return;

        CurrentDatabase.Format = HighestSIDBFormat;
        CurrentDatabase.Save(newPath, force: true);
    }

    private static void MenuSaveLocal(object? param)
    {
        CurrentDatabase.DBFile ??= GetDatabasePath(CurrentDatabase);
        CurrentDatabase.Format = HighestSIDBFormat;
        CurrentDatabase.Save(
            Path.Join(
                Subfolders[Subfolder.Databases],
                Path.GetFileNameWithoutExtension(CurrentDatabase.DBFile),
                Path.GetFileName(CurrentDatabase.DBFile)),
            force: true);
    }
}
