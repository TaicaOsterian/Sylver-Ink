using Microsoft.Win32;
using SylverInk.Visuals;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Windows.Threading;

namespace SylverInk;

public sealed partial class App : Application
{
    public App()
    {
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture;
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentUICulture;

        Thread.CurrentThread.CurrentUICulture = CultureInfo.CurrentUICulture;
        Thread.CurrentThread.CurrentCulture = CultureInfo.CurrentUICulture;
    }

    private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
            LogException(ex);

        MessageBox.Show(Strings.Message_CriticalError, Strings.Title_Error, MessageBoxButton.OK, MessageBoxImage.Error);
        MainWindowUtils.Shutdown();
    }

    internal static void LogException(Exception ex, string? source = null)
    {
        try
        {
            source ??= $"{ex.TargetSite?.DeclaringType?.Assembly.FullName ?? "(unknown)"} : {ex.TargetSite?.DeclaringType?.FullName ?? "(unmanaged code)"}::{ex.TargetSite?.Name}";
            var dtNow = DateTime.UtcNow;

            StringBuilder sb = new();
            sb.AppendLine(new string('-', 20));
            sb.AppendLine(CultureInfo.InvariantCulture, $"Timestamp:  {dtNow.ToString(DateFormat, CultureInfo.InvariantCulture)} UTC");
            sb.AppendLine(CultureInfo.InvariantCulture, $"Source:     {source}");
            sb.AppendLine(CultureInfo.InvariantCulture, $"Message:    {ex.Message}");

            if (ex.InnerException != null)
                sb.AppendLine(CultureInfo.InvariantCulture, $"Inner Message: {ex.InnerException.Message}");

            sb.AppendLine(new string('-', 20));

#if DEBUG
            sb.AppendLine(CultureInfo.InvariantCulture, $"Stack trace:");
            sb.AppendLine(CultureInfo.InvariantCulture, $"{ex.StackTrace}");

            sb.AppendLine(new string('-', 20));
#endif

            var sbOut = sb.ToString();
            Debug.WriteLine(sbOut);
            File.AppendAllText(ErrorFile, sbOut);
        }
        catch
        {
            return;
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SavePaths();
        MutexUtils.Release();
        SystemEvents.SessionEnding -= OnSessionEnding;
        base.OnExit(e);
    }

    private async void OnSessionEnding(object sender, SessionEndingEventArgs e)
    {
        // Sylver Ink cannot guarantee that a save operation will take less than the provided five seconds during a soft reboot.
        // We accommodate as best as we can by briefly pausing the reboot and then re-initiating it when saving is done.

        e.Cancel = true;

        try
        {
            File.Create(SessionFile);
            Settings.Save();
            await AutosaveDatabases();
        }
        catch (Exception ex)
        {
            LogException(ex);
        }
        finally
        {
            SystemEvents.SessionEnding -= OnSessionEnding;

            switch (e.Reason)
            {
                case SessionEndReasons.Logoff:
                    break;
                case SessionEndReasons.SystemShutdown:
                    Process.Start("shutdown", "/t 0");
                    break;
                default:
                    Process.Start("shutdown", "/r /t 0");
                    break;
            }

            AbortRun = true;
            Current.MainWindow.Close();
        }
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        //AppContext.SetSwitch("Switch.System.Windows.Controls.Text.UseAdornerForTextboxSelectionRendering", false);

        SystemEvents.SessionEnding += OnSessionEnding;
        DispatcherUnhandledException += OnUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
        TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;

        // Clear error logs from previous session.
        Erase(ErrorFile);

        //Mutex registration
        if (await MutexUtils.Init())
        {
            if (MutexUtils.ShellVerbs < 2)
                MessageBox.Show(Strings.Error_InstanceRunning, Strings.Title_Error, MessageBoxButton.OK, MessageBoxImage.Error);

            // If shell verbs were passed to an existing instance, close this instance silently before a head is established.
            AbortRun = true;
            Shutdown();
            return;
        }

        // Path initialization
        LoadPaths();

        // Database initialization
        HandleCheckInit();

        // Settings initialization
        await Settings.Load();
        SettingsLoaded = true;

        // High-contrast theme detection
        SystemEvents.UserPreferenceChanged += SystemPreferenceChanged;
        if (SystemParameters.HighContrast && !Settings.HighContrast)
        {
            // If the user didn't previously have high contrast enabled, but the system reports that they now do, override existing theme settings and switch to high contrast.
            Settings.HighContrast = SystemParameters.HighContrast;
            SwitchTheme(Themes.HighContrast);
        }

        // Documents subdirectory initialization
        foreach (var folder in Subfolders)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(folder.Value))
                    Directory.CreateDirectory(folder.Value);
            }
            catch (Exception ex)
            {
                LogException(ex);
            }
        }

        // (If initialization was interrupted, prevent marking it as completed)
        if (!IsShuttingDown)
            UpdatesChecked = true;

        // Perform first run operations (if needed)
        await OnFirstRun();

        // Handle incoming command-line verbs.
        await MutexUtils.HandleShellVerbs();
        MutexUtils.StartPipeServer();

        // Finally, create and display the main window.
        MainWindow = new MainWindow();
        Settings.HelpCommand = new RelayCommand(((MainWindow)MainWindow).ViewModel.HelpMenu.OpenReferenceGuide);
        MainWindow.Show();
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        LogException(e.Exception, $"{e.Exception.TargetSite?.DeclaringType?.Assembly.FullName ?? "(unknown)"} : {e.Exception.TargetSite?.DeclaringType?.FullName ?? "(unmanaged code)"} (thread {e.Dispatcher.Thread.ManagedThreadId} \"{e.Dispatcher.Thread.Name}\")");
        e.Handled = true;
    }

    private void TaskScheduler_UnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        LogException(e.Exception);
        e.SetObserved();
    }
}
