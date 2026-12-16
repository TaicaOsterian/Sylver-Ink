using Microsoft.Win32;
using System.Globalization;

namespace SylverInk.FileIO;

/// <summary>
/// Static functions serving specific needs in regards to file access.
/// </summary>
internal static class FileUtils
{
    internal enum Subfolder
    {
        Backups,
        Databases,
    }

    internal static string AppDataFolder { get; private set; } = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Sylver Ink");
    internal static string ErrorFile { get; private set; } = Path.Join(AppDataFolder, "error.log");
    internal static int HighestSIDBFormat { get; } = 17;
    internal static char[] InvalidPathChars { get; } = ['/', '\\', ':', '*', '"', '?', '<', '>', '|'];
    internal static string LocalAppDataFolder { get; } = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sylver Ink");
    internal static string LocalizationFile { get; private set; } = Path.Join(AppDataFolder, "loc.sis"); // A single source of truth for other file and folder targets.
    internal static string SessionFile { get; } = Path.Join(LocalAppDataFolder, "session.lock"); // On a soft reboot (subscribed in App.xaml.cs), we touch this file. This indicates to the next session that it should silently reload an autosave delta without prompting the user.
    internal static string SettingsFile { get; private set; } = Path.Join(AppDataFolder, $"{Strings.Word_Settings!.ToLower(CultureInfo.CurrentCulture)}.sis");
    internal static Dictionary<Subfolder, string> Subfolders { get; } = new([
        new(Subfolder.Backups, Path.Join(LocalAppDataFolder, Strings.Subfolder_Backups!)),
        new(Subfolder.Databases, Path.Join(AppDataFolder, Strings.Subfolder_Databases!)),
        ]);

    internal static string DialogDatabaseFileSelect(bool outgoing = false, int filterIndex = 3, string? defaultName = null)
    {
        FileDialog dialog = outgoing ? new SaveFileDialog()
        {
            FileName = defaultName ?? DefaultDatabase,
            Filter = Strings.FileFilter_Database,
        } : new OpenFileDialog()
        {
            CheckFileExists = true,
            Filter = Strings.FileFilter_DatabaseAndText,
            InitialDirectory = AppDataFolder,
        };

        dialog.FilterIndex = filterIndex;
        dialog.ValidateNames = true;

        return dialog.ShowDialog() is true ? dialog.FileName : string.Empty;
    }

    internal static string DialogNoteFileSelect(bool outgoing = false, int filterIndex = 1, string? defaultName = null)
    {
        FileDialog dialog = outgoing ? new SaveFileDialog()
        {
            FileName = defaultName ?? string.Empty,
            Filter = Strings.FileFilter_Note,
        } : new OpenFileDialog()
        {
            CheckFileExists = true,
            Filter = Strings.FileFilter_Note,
            InitialDirectory = AppDataFolder,
        };

        dialog.FilterIndex = filterIndex;
        dialog.ValidateNames = true;

        return dialog.ShowDialog() is true ? dialog.FileName : string.Empty;
    }

    /// <summary>
    /// Deletes a file if it exists.
    /// </summary>
    /// <returns><see langword="true"/> if the file existed and was deleted; else, <see langword="false"/>.</returns>
    internal static bool Erase(string filename)
    {
        try
        {
            if (!File.Exists(filename))
                return false;

            File.Delete(filename);
            return true;
        }
        catch (Exception e)
        {
            App.LogException(e);
            EventBus.Publish(new NotificationRequestedEvent(Strings.FailedDelete!));
            return false;
        }
    }

    internal static string GetBackupPath(Database db) => Path.Join(Subfolders[Subfolder.Backups], db.Name, db.Name);

    /// <summary>
    /// Get the default file path for a Sylver Ink database, based on its name and the working directory.
    /// </summary>
    internal static string GetDatabasePath(Database db)
    {
        db.FormatName();
        return Path.Join(Subfolders[Subfolder.Databases], db.Name, $"{db.Name}.sidb");
    }

    internal static string GetLockFile(string? dbFile = null) => Path.Join(Path.GetDirectoryName(dbFile ?? CurrentDatabase.DBFile) ?? ".", "_lock.sid_");

    internal static bool IsDirectoryWritable(string dirPath)
    {
        if (!Directory.Exists(dirPath))
            return false;

        try
        {
            string testFilePath = Path.Combine(dirPath, Path.GetRandomFileName());
            using FileStream fs = File.Create(testFilePath, bufferSize: 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch
        {
            return false;
        }
    }

    internal static void LoadPaths(string? source = null)
    {
        // Older versions of Sylver Ink worked with a data directory in the user's Documents folder. Newer versions work within AppData. If such a folder exists in Documents, move it to AppData.
        var documentsFolder = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Sylver Ink");
        try
        {
            if (Directory.Exists(documentsFolder) && new DirectoryInfo(documentsFolder).LinkTarget is null)
            {
                if (Directory.Exists(AppDataFolder))
                {
                    var fullBackupPath = Path.Join(Subfolders[Subfolder.Backups], $"Full Backup_{DateTime.UtcNow.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture)}");
                    Directory.Move(AppDataFolder, fullBackupPath);
                }

                Directory.Move(documentsFolder, AppDataFolder);
            }
        }
        catch (Exception ex)
        {
            App.LogException(ex);

            // In the event of a failed move, cooperate with the existing folder layout.
            AppDataFolder = documentsFolder;
            ErrorFile = Path.Join(AppDataFolder, "error.log");
            LocalizationFile = Path.Join(AppDataFolder, "loc.sis");
            SettingsFile = Path.Join(AppDataFolder, $"{Strings.Word_Settings!.ToLower(CultureInfo.CurrentCulture)}.sis");
            Subfolders[Subfolder.Databases] = Path.Join(AppDataFolder, Strings.Subfolder_Databases!);
        }

        source ??= LocalizationFile;

        if (!File.Exists(source))
            return;

        foreach (string setting in File.ReadAllLines(source))
        {
            string[] keyValue;

            try
            {
                keyValue = setting.Trim().Split(':', 2);

                if (keyValue.Length < 2)
                    continue;

                if (string.IsNullOrWhiteSpace(keyValue[0]))
                    continue;

                if (string.IsNullOrWhiteSpace(keyValue[1]))
                    continue;
            }
            catch (IndexOutOfRangeException)
            {
                continue;
            }
            catch (Exception ex)
            {
                App.LogException(ex);
                continue;
            }

            try
            {
                var target = keyValue[1].Replace("?\\", AppDataFolder);

                switch (keyValue[0])
                {
                    case "Settings":
                        SettingsFile = target;
                        break;
                    default:
                        if (!IsDirectoryWritable(target))
                            break;

                        if (!Enum.TryParse<Subfolder>(keyValue[0], true, out var folder))
                            break;

                        if (!Subfolders.ContainsKey(folder))
                            break;

                        Subfolders[folder] = target;
                        break;
                }
            }
            catch (Exception ex)
            {
                App.LogException(ex);
                continue;
            }
        }

        return;
    }

    internal static void SavePaths(string? target = null)
    {
        target ??= LocalizationFile;

        var items = Subfolders.ToList().Select(item => $"{Enum.GetName(item.Key)}:{item.Value.Replace(AppDataFolder, "?\\")}");
        items = items.Append($"Settings:{SettingsFile.Replace(AppDataFolder, "?\\")}");

        File.WriteAllLines(LocalizationFile, items);
    }
}
