using Microsoft.Win32;
using SylverInk.XAML;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using System.Reflection;
using System.Threading;

namespace SylverInk;

/// <summary>
/// Static helper functions and properties serving multi- or general-purpose needs across the entire project.
/// </summary>
internal static partial class CommonUtils
{
    // Options for what to display in the tab header of opened NoteTab objects in a DatabaseControl.
    internal enum DisplayType
    {
        // Displays a short preview of the NoteTab's content.
        Content,

        // Displays the date and time the NoteTab's content was last modified.
        Change,

        // Displays the date and time the NoteTab's content was created.
        Creation,

        // Displays the propagated index number of the NoteTab's content.
        Index
    }

    // Options for how records in the recent notes box should be sorted.
    internal enum SortType
    {
        // Recent notes sort by propagated index number (with index 0 at the top).
        ByIndex,

        // Recent notes sort by date and time of last modification (with most recent at the top).
        ByChange,

        // Recent notes sort by date and time of creation (with most recent at the top).
        ByCreation,

        // Recent notes sort according to alphabetical order.
        ByText,
    }

    internal enum UUIDType
    {
        Database,
        Record,
        Revision
    }

    internal static bool AbortRun { get; set; }
    internal static string DateFormat { get; } = "yyyy-MM-dd HH:mm:ss";
    internal static Popout? FocusedQuery { get; set; }
    internal static bool InitComplete { get; set; }
    internal static ObservableCollection<ImageView> OpenImages { get; } = [];
    internal static ObservableCollection<StickyNote> OpenNotes { get; } = [];
    internal static List<Popout> OpenQueries { get; } = [];
    internal static NoteRecord? RecentSelection { get; set; }
    internal static string[] ResourceNames { get; }
    internal static ContextSettings Settings { get; } = new();
    internal static bool SettingsLoaded { get; set; }
    internal static StringComparison SystemStringComparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
    internal static bool UpdatesChecked { get; set; }
    internal static double WindowHeight { get; set; }
    internal static double WindowWidth { get; set; }

    static CommonUtils()
    {
        OpenImages.CollectionChanged += PopoutCollectionChanged;
        OpenNotes.CollectionChanged += PopoutCollectionChanged;
        ResourceNames = Assembly.GetExecutingAssembly().GetManifestResourceNames();
    }

    /// <summary>
    /// Dispatch an action to the main thread for synchronous execution.
    /// </summary>
    /// <param name="callback">The action to be performed on the main thread</param>
    internal static void Concurrent(Action callback) => Application.Current.Dispatcher.Invoke(callback);

    /// <summary>
    /// Dispatch an action with one argument and no return value to the main thread for synchronous execution.
    /// </summary>
    /// <param name="callback">The function to be executed on the main thread</param>
    internal static void Concurrent<T>(Action<T> callback, T arg) => Application.Current.Dispatcher.Invoke(callback, arg);

    /// <summary>
    /// Dispatch an action with two arguments and no return value to the main thread for synchronous execution.
    /// </summary>
    /// <param name="callback">The function to be executed on the main thread</param>
    internal static void Concurrent<T1, T2>(Action<T1, T2> callback, T1 arg1, T2 arg2) => Application.Current.Dispatcher.Invoke(callback, arg1, arg2);

    /// <summary>
    /// Dispatch an action with three arguments and no return value to the main thread for synchronous execution.
    /// </summary>
    /// <param name="callback">The function to be executed on the main thread</param>
    internal static void Concurrent<T1, T2, T3>(Action<T1, T2, T3> callback, T1 arg1, T2 arg2, T3 arg3) => Application.Current.Dispatcher.Invoke(callback, arg1, arg2, arg3);

    /// <summary>
    /// Dispatch a function with no arguments to the main thread for synchronous execution, and return the result of that execution.
    /// </summary>
    /// <param name="callback">The function to be executed on the main thread</param>
    internal static TResult Concurrent<TResult>(Func<TResult> callback) => Application.Current.Dispatcher.Invoke(callback);

    /// <summary>
    /// Dispatch a function with one argument to the main thread for synchronous execution, and return the result of that execution.
    /// </summary>
    /// <param name="callback">The function to be executed on the main thread</param>
    internal static TResult Concurrent<T, TResult>(Func<T, TResult> callback, T arg) => (TResult)Application.Current.Dispatcher.Invoke(callback, arg);

    /// <summary>
    /// Dispatch a function with two arguments to the main thread for synchronous execution, and return the result of that execution.
    /// </summary>
    /// <param name="callback">The function to be executed on the main thread</param>
    internal static TResult Concurrent<T1, T2, TResult>(Func<T1, T2, TResult> callback, T1 arg1, T2 arg2) => (TResult)Application.Current.Dispatcher.Invoke(callback, arg1, arg2);

    /// <summary>
    /// Dispatch a function with three arguments to the main thread for synchronous execution, and return the result of that execution.
    /// </summary>
    /// <param name="callback">The function to be executed on the main thread</param>
    internal static TResult Concurrent<T1, T2, T3, TResult>(Func<T1, T2, T3, TResult> callback, T1 arg1, T2 arg2, T3 arg3) => (TResult)Application.Current.Dispatcher.Invoke(callback, arg1, arg2, arg3);

    /// <summary>
    /// Format: {0} indicates where the localization identifier should be inserted.
    /// </summary>
    internal static Stream? GetResourceStream(string path) => Assembly.GetExecutingAssembly().GetManifestResourceStream(GetResourceUri(path));

    /// <summary>
    /// Format: {0} indicates where the localization identifier should be inserted.
    /// </summary>
    internal static string GetResourceUri(string path)
    {
        if (!path.Contains("{0}"))
            return path;

        string[] options = [
            string.Format(CultureInfo.InvariantCulture, path, CultureInfo.CurrentUICulture.Name),
            string.Format(CultureInfo.InvariantCulture, path, $"_{CultureInfo.CurrentUICulture.LCID}"),
            string.Format(CultureInfo.InvariantCulture, path, CultureInfo.CurrentUICulture.TwoLetterISOLanguageName),
            string.Format(CultureInfo.InvariantCulture, path, "en_US"),
            string.Format(CultureInfo.InvariantCulture, path, "_1033"),
            string.Format(CultureInfo.InvariantCulture, path, "en"),
         ];

        if (options.FirstOrDefault(s => ResourceNames.Contains(s)) is string uri)
            return uri;

        return path;
    }

    internal static Stream? GetHelpStream(string tag) => GetResourceStream(GetHelpUri(tag));

    internal static string GetHelpUri(string tag) => GetResourceUri($"SylverInk.Docs.{{0}}.{tag}.md");

    internal static async void HandleCheckInit()
    {
        using var tokenSource = new CancellationTokenSource();
        var token = tokenSource.Token;

        var initTask = Task.Run(() =>
        {
            try
            {
                do
                {
                    Thread.Sleep(500);

                    InitComplete = Databases.Count > 0
                        && SettingsLoaded
                        && UpdatesChecked;

                    if (Concurrent(GetDatabasesPanel) is null)
                        InitComplete = false;
                } while (!InitComplete && !token.IsCancellationRequested);
            }
            catch (Exception e)
            {
                App.LogException(e);
                return;
            }
        }, token);

        // Wait for crucial startup tasks to be completed before performing secondary initialization on the data those tasks return.
        // (See HandleFinalInit for those secondary tasks.)
        await initTask;
    }

    internal static async Task HandleFinalInit()
    {
        // Assign the UI a main type face.
        Settings.MainTypeFace = new(Settings.MainFontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        // Open the user's databases, or create a new one if none were set.
        foreach (var file in Settings.LastDatabases)
        {
            if (!Databases.Any(db => Path.GetFullPath(db.DBFile).Equals(Path.GetFullPath(file), SystemStringComparison)))
                await Database.Create(file);
        }

        if (Databases.Count == 0)
            await Database.Create(Path.Join(Subfolders[Subfolder.Databases], DefaultDatabase, $"{DefaultDatabase}.sidb"));

        // Answer incoming shell verbs, if any were given.
        await Concurrent(MutexUtils.HandleShellVerbs, Environment.GetCommandLineArgs());

        // Swap to the user's last active database, if one was set.
        if (string.IsNullOrEmpty(ShellDB))
            SwitchDatabase($"~N:{Settings.LastActiveDatabase}");
        else
            SwitchDatabase($"~F:{ShellDB}");

        // Reopen the user's last active notes, if any were set.
        Settings.RestoreActiveNotes();

        // Finally, unlock the main window and hand over control to the user.
        CanResize = true;
        Application.Current.MainWindow.ResizeMode = ResizeMode.CanResize;
    }

    internal static int IntFromBytes(byte[] data) =>
        (data[0] << 24)
        + (data[1] << 16)
        + (data[2] << 8)
        + data[3];

    internal static double Lerp(double x, double y, double a)
    {
        a = a > 1.0 ? 1.0 : a < 0.0 ? 0.0 : a;
        return (a * y) + ((1.0 - a) * x);
    }

    internal static Guid MakeUUID(UUIDType type = UUIDType.Record)
    {
        var uuid = Guid.NewGuid().ToString("N");
        uuid = $"{uuid[..14]}{(byte)type:X2}{uuid[16..]}";
        return Guid.Parse(uuid);
    }

    // Deprecated. (Possibly temporarily.)
    internal static async Task OnFirstRun()
    {
        if (!Settings.FirstRun)
            return;
    }

    private static void PopoutCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Remove)
        {
            OpenQueries.RemoveAll(q => e.OldItems?.Contains(q) is true);
            return;
        }

        if (e.NewItems is null)
            return;

        if (ReferenceEquals(sender, OpenImages) && FocusedQuery is StickyNote note)
        {
            OpenQueries.InsertRange(OpenQueries.IndexOf(note) + 1, e.NewItems.Cast<Popout>());
            return;
        }

        OpenQueries.AddRange(e.NewItems.Cast<Popout>());
        return;
    }

    internal static async void RefreshRecentNotes()
    {
        if (DelayVisualUpdates)
            return;

        try
        {
            var viewModel = Concurrent(() =>
            {
                var window = Application.Current.MainWindow;
                return (MainWindowViewModel?)window?.DataContext;
            });

            if (viewModel is null)
                return;

            await viewModel.RefreshRecentNotesAsync();
        }
        catch (Exception e)
        {
            App.LogException(e);
            return;
        }
    }

    internal static void ShowTooltip(string text) => _ = new ToolTip()
    {
        Background = Settings.MenuBackground,
        Content = text,
        FontFamily = Settings.MainFontFamily,
        FontSize = Settings.MainFontSize,
        Foreground = Settings.MenuForeground,
        IsOpen = true,
        Placement = System.Windows.Controls.Primitives.PlacementMode.Mouse,
        StaysOpen = false
    };

    internal static void SystemPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.General)
            return;

        Settings.HighContrast = SystemParameters.HighContrast;
    }

    internal static byte[] ToByteArray(this int data) => [
        (byte)((data >> 24) & 0xFF),
        (byte)((data >> 16) & 0xFF),
        (byte)((data >> 8) & 0xFF),
        (byte)(data & 0xFF)
    ];

    internal static byte[] ToByteArray(this uint data) => [
        (byte)((data >> 24) & 0xFF),
        (byte)((data >> 16) & 0xFF),
        (byte)((data >> 8) & 0xFF),
        (byte)(data & 0xFF)
    ];

    [GeneratedRegex(@"\((\p{Nd}+)\)$")]
    internal static partial Regex IndexDigits();
}
