using SylverInk.XAML;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;

namespace SylverInk.Interop;

/// <summary>
/// Static functions serving global hotkey registration.
/// </summary>
internal static class HotKeyUtils
{
    [DllImport("User32.dll")]
    private static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("User32.dll")]
    private static extern bool UnregisterHotKey(nint hWnd, int id);

    public const int CycleOpenNotesHotKeyID = 106025119;
    internal static readonly DependencyProperty HotKeyCommandProperty =
        DependencyProperty.RegisterAttached(
            "HotKeyCommand",
            typeof(ICommand),
            typeof(HotKeyUtils),
            new PropertyMetadata(null, OnCommandChanged));
    private static readonly (int Id, Func<HotKey> Get, Action<HotKey> Set)[] HotKeyEntries;
    private static WindowInteropHelper? hWndHelper;
    public const int NewNoteHotKeyID = 114455722;
    public const int PreviousNoteHotKeyID = 180604626;
    private static readonly Dictionary<int, bool> RegistrationStatus = new([
        new(CycleOpenNotesHotKeyID, false),
        new(NewNoteHotKeyID, false),
        new(PreviousNoteHotKeyID, false),
    ]);
    private static HwndSource? WindowSource;

    static HotKeyUtils()
    {
        HotKeyEntries =
        [
            (CycleOpenNotesHotKeyID,
                static () => CommonUtils.Settings.CycleOpenNotesHotKey,
                static v => CommonUtils.Settings.CycleOpenNotesHotKey = v),
            (NewNoteHotKeyID,
                static () => CommonUtils.Settings.NewNoteHotKey,
                static v => CommonUtils.Settings.NewNoteHotKey = v),
            (PreviousNoteHotKeyID,
                static () => CommonUtils.Settings.PreviousNoteHotKey,
                static v => CommonUtils.Settings.PreviousNoteHotKey = v),
        ];
    }

    private static void Button_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton button)
            return;

        button.IsChecked = false;
    }

    private static void Button_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        var button = (ToggleButton)sender;
        Key key = (e.Key == Key.System) ? e.SystemKey : e.Key;

        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift)
            return;

        if (key is Key.Escape)
        {
            button.IsChecked = false;
            return;
        }

        var command = GetHotKeyCommand(button);

        ModifierKeys modifiers = Keyboard.Modifiers;

        var result = new HotKey()
        {
            Key = key,
            KeyID = (int)button.Tag,
            Modifiers = modifiers,
        };

        if (command?.CanExecute(result) == true)
            command.Execute(result);

        button.IsChecked = false;
    }

    internal static ICommand GetHotKeyCommand(DependencyObject obj) => (ICommand)obj.GetValue(HotKeyCommandProperty);

    private static nint HwndHook(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        switch (msg)
        {
            case 0x0312: // WM_HOTKEY
                switch (wParam.ToInt32())
                {
                    case CycleOpenNotesHotKeyID:
                        OnCycleOpenNotesHotKey();
                        break;
                    case NewNoteHotKeyID:
                        OnNewNoteHotKey();
                        break;
                    case PreviousNoteHotKeyID:
                        OnPreviousNoteHotKey();
                        break;
                }
                break;
            default:
                return default;
        }

        handled = true;
        return default;
    }

    internal static void Init()
    {
        hWndHelper = new WindowInteropHelper(Application.Current.MainWindow);
        WindowSource = HwndSource.FromHwnd(hWndHelper.Handle);
        WindowSource.AddHook(HwndHook);
        RegisterHotKeys();
    }

    private static void OnCommandChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ToggleButton button)
            return;

        button.Checked += (s, ae) =>
        {
            UnregisterHotKeys();
            button.Focus();
            Keyboard.Focus(button);
            button.LostFocus += Button_LostFocus;
            button.PreviewKeyDown += Button_PreviewKeyDown;
        };

        button.Unchecked += (s, ae) =>
        {
            button.PreviewKeyDown -= Button_PreviewKeyDown;
            button.LostFocus -= Button_LostFocus;
            RegisterHotKeys();
        };
    }

    private static void OnCycleOpenNotesHotKey()
    {
        if (OpenQueries.Count == 0)
            return;

        if (FocusedQuery is null)
        {
            OpenQueries[0].NoteBox.Focus();
            return;
        }

        if (FocusedQuery is StickyNote query)
        {
            var index = OpenQueries.IndexOf(query);
            index++; // If FocusedQuery isn't found, IndexOf will always return -1. This is convenient for our purposes.

            if (index >= OpenQueries.Count)
                index = 0;

            OpenQueries[index].Activate();
            OpenQueries[index].NoteBox.Focus();
            return;
        }

        if (FocusedQuery is ImageView imgView)
        {
            var index = OpenImages.IndexOf(imgView);
            index++;

            if (index >= OpenImages.Count)
                index = 0;

            OpenImages[index].Activate();
            OpenImages[index].Focus();
            return;
        }
    }

    private static void OnNewNoteHotKey() => CreateNewNote();

    private static void OnPreviousNoteHotKey() => CurrentDatabase.PopPreviousNote();

    private static void RegisterHotKeys()
    {
        RegisterHotKey(CycleOpenNotesHotKeyID, CommonUtils.Settings.CycleOpenNotesHotKey);
        RegisterHotKey(NewNoteHotKeyID, CommonUtils.Settings.NewNoteHotKey);
        RegisterHotKey(PreviousNoteHotKeyID, CommonUtils.Settings.PreviousNoteHotKey);
    }

    internal static bool RegisterHotKey(int hotKeyID, HotKey gesture)
    {
        if (hWndHelper is null)
            return false;

        if (RegistrationStatus.TryGetValue(hotKeyID, out var register) && register)
            return true;

        if (!TestHotKey(gesture))
            return false;

        register = RegisterHotKey(hWndHelper.Handle, hotKeyID, (uint)gesture.Modifiers, (uint)KeyInterop.VirtualKeyFromKey(gesture.Key));
        RegistrationStatus[hotKeyID] = register;
        return register;
    }

    internal static void Release()
    {
        try
        {
            WindowSource?.RemoveHook(HwndHook);
            WindowSource = null;
            UnregisterHotKeys();
        }
        catch (Exception ex)
        {
            App.LogException(ex);
        }
    }

    internal static bool ReRegisterHotKey(int hotKeyID, HotKey gesture)
    {
        if (!UnregisterHotKey(hotKeyID))
            return false;

        if (!RegisterHotKey(hotKeyID, gesture))
            return false;

        return true;
    }

    internal static void SetHotKeyCommand(DependencyObject obj, ICommand value) => obj.SetValue(HotKeyCommandProperty, value);

    private static bool TestHotKey(HotKey gesture)
    {
        if (hWndHelper is null)
            return false;

        var result = RegisterHotKey(hWndHelper.Handle, 99999, (uint)gesture.Modifiers, (uint)KeyInterop.VirtualKeyFromKey(gesture.Key));
        if (result)
        {
            UnregisterHotKey(hWndHelper.Handle, 99999);
            return true;
        }

        return false;
    }

    internal static void TryBind(HotKey key)
    {
        var (Id, Get, Set) = HotKeyEntries.FirstOrDefault(e => e.Id == key.KeyID);
        if (Id == default)
            return;

        if (HotKeyEntries.Any(e => e.Id != key.KeyID && e.Get().CombinationEquals(key)))
        {
            // Conflict: the combination is already bound to some other hotkey.
            EventBus.Publish(new NotificationRequestedEvent(string.Format(CultureInfo.CurrentCulture, CacheKeyInUse, key)));
            return;
        }

        Set(key);
        return;
    }

    private static void UnregisterHotKeys()
    {
        UnregisterHotKey(CycleOpenNotesHotKeyID);
        UnregisterHotKey(NewNoteHotKeyID);
        UnregisterHotKey(PreviousNoteHotKeyID);
    }

    internal static bool UnregisterHotKey(int hotKeyID)
    {
        if (hWndHelper is null)
            return false;

        if (RegistrationStatus.TryGetValue(hotKeyID, out var unregister) && !unregister)
            return true;

        unregister = UnregisterHotKey(hWndHelper.Handle, hotKeyID);
        RegistrationStatus[hotKeyID] = !unregister;
        return unregister;
    }
}
