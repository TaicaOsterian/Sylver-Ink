using SylverInk.Visuals;
using System.Globalization;

namespace SylverInk.XAML.ViewModels;

internal sealed class SettingsViewModel : ViewModelBase
{
    private int? _defaultFontIndex;
    private bool _smartAssistChecked = true;

    public int? DefaultFontIndex
    {
        get => _defaultFontIndex;
        set
        {
            _defaultFontIndex = value;
            OnPropertyChanged();
        }
    }

    public bool SmartAssistChecked
    {
        get => _smartAssistChecked;
        set
        {
            _smartAssistChecked = value;
            OnPropertyChanged();
        }
    }

    public ICommand ChooseHotKeyCommand { get; }
    public ICommand CloseCommand { get; }
    public ICommand FontSizeChangedCommand { get; }
    public ICommand ResetCommand { get; }
    public ICommand SmartAssistCommand { get; }

    internal event EventHandler? RequestClose;

    internal SettingsViewModel()
    {
        ChooseHotKeyCommand = new RelayCommand(ChooseHotKey);
        CloseCommand = new RelayCommand(_ => RequestClose?.Invoke(this, EventArgs.Empty));
        FontSizeChangedCommand = new RelayCommand(FontSizeChanged);
        ResetCommand = new RelayCommand(Reset);
        SmartAssistCommand = new RelayCommand(SmartAssistChanged);
    }

    private void ChooseHotKey(object? param = null)
    {
        if (param is not HotKey hotKey)
            return;

        switch (hotKey.KeyID)
        {
            case HotKeyUtils.NewNoteHotKeyID:
                if (AppSettings.PreviousNoteHotKey.CombinationEquals(hotKey))
                {
                    EventBus.Publish(new NotificationRequestedEvent(string.Format(CultureInfo.CurrentCulture, CacheKeyInUse, hotKey)));
                    return;
                }
                AppSettings.NewNoteHotKey = hotKey;
                break;
            case HotKeyUtils.PreviousNoteHotKeyID:
                if (AppSettings.NewNoteHotKey.CombinationEquals(hotKey))
                {
                    EventBus.Publish(new NotificationRequestedEvent(string.Format(CultureInfo.CurrentCulture, CacheKeyInUse, hotKey)));
                    return;
                }
                AppSettings.PreviousNoteHotKey = hotKey;
                break;
        }
    }

    private void FontSizeChanged(object? param = null)
    {
        if (param is not Button button)
            return;

        CommonUtils.Settings.MainFontSize += button.Content.Equals("+") ? 0.5 : -0.5;
    }

    private void Reset(object? param = null)
    {
        using (new ContextFreeze(CommonUtils.Settings))
        {
            var theme = CommonUtils.Settings.HighContrast ? Themes.HighContrast : CommonUtils.Settings.SelectedTheme;

            CommonUtils.Settings.AccentBackground = theme.AccentBackground;
            CommonUtils.Settings.AccentForeground = theme.AccentForeground;
            CommonUtils.Settings.ListBackground = theme.ListBackground;
            CommonUtils.Settings.ListForeground = theme.ListForeground;
            //CommonUtils.Settings.MainFontFamily = CommonUtils.Settings.DefaultFont;
            //CommonUtils.Settings.MainFontSize = 11.0;
            CommonUtils.Settings.MenuBackground = theme.MenuBackground;
            CommonUtils.Settings.MenuForeground = theme.MenuForeground;
            CommonUtils.Settings.NewNoteHotKey = new()
            {
                Key = Key.N,
                KeyID = HotKeyUtils.NewNoteHotKeyID,
                Modifiers = ModifierKeys.Control
            };
            CommonUtils.Settings.NoteClickthrough = 0.0;
            CommonUtils.Settings.NoteTransparency = 0.0;
            CommonUtils.Settings.PreviousNoteHotKey = new()
            {
                Key = Key.T,
                KeyID = HotKeyUtils.PreviousNoteHotKeyID,
                Modifiers = ModifierKeys.Control | ModifierKeys.Shift
            };
            CommonUtils.Settings.PromptOnUnsaved = true;
            RecentEntriesSortMode = SortType.ByChange;
            RibbonTabContent = DisplayType.Content;
            CommonUtils.Settings.SelectionBackground = theme.SelectionBackground;
            CommonUtils.Settings.SelectionForeground = theme.SelectionForeground;
            CommonUtils.Settings.StickyNotesOnTop = true;
            CommonUtils.Settings.SnapStickyNotes = true;
        }

        EventBus.Publish(new NotesChangedEvent(CurrentDatabase));
    }

    private void SmartAssistChanged(object? param = null) => CommonUtils.Settings.HighContrastAssist = SmartAssistChecked;
}
