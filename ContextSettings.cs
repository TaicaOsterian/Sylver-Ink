using SylverInk.FileIO;
using SylverInk.Visuals;
using SylverInk.XAML;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace SylverInk;

/// <summary>
/// For values which must be cleanly overwritten on a major properties sweep, ContextFreeze prevents cascading behavior.
/// </summary>
internal readonly ref struct ContextFreeze
{
    private readonly ContextSettings _context;
    private readonly bool _highContrastAssist;

    internal ContextFreeze(ContextSettings context)
    {
        _context = context;

        _highContrastAssist = context.HighContrastAssist;
        _context.HighContrastAssist = false;
    }

    internal void Dispose() => _context.HighContrastAssist = _highContrastAssist;
}

public sealed class ContextSettings : ViewModelBase
{
    private Brush? _accentBackground = Themes.Default.AccentBackground;
    private Brush? _accentForeground = Themes.Default.AccentForeground;
    private HotKey _cycleOpenNotesHotKey = new()
    {
        Key = Key.S,
        Modifiers = ModifierKeys.Control | ModifierKeys.Alt
    };
    private bool _firstRun = true;
    private bool _gridEnabled = true;
    private bool _highContrast;
    private bool _highContrastAssist = true;
    private int _lineTolerance;
    private Brush? _listBackground = Themes.Default.ListBackground;
    private Brush? _listForeground = Themes.Default.ListForeground;
    private FontFamily? _mainFontFamily = Fonts.SystemFontFamilies.ElementAt(0); // This is unclean, but a proper default font will be selected before the head is established.
    private double _mainFontSize = 11.0;
    private Typeface? _mainTypeFace;
    private Brush? _menuBackground = Themes.Default.MenuBackground;
    private Brush? _menuForeground = Themes.Default.MenuForeground;
    private HotKey _newNoteHotKey = new()
    {
        Key = Key.N,
        Modifiers = ModifierKeys.Control
    };
    private double _noteClickthrough;
    private double _noteClickthroughInverse = 4.0;
    private double _noteTransparency;
    private HotKey _previousNoteHotKey = new()
    {
        Key = Key.T,
        Modifiers = ModifierKeys.Control | ModifierKeys.Shift
    };
    private bool _promptForUpdate = true;
    private bool _promptOnUnsaved = true;
    private bool _queryAllDatabases;
    private IReadOnlyList<NoteRecord> _recentNotes = [];
    private Theme _selectedTheme = Themes.Default;
    private Brush? _selectionBackground = Themes.Default.SelectionBackground;
    private Brush? _selectionForeground = Themes.Default.SelectionForeground;
    private bool _stickyNotesOnTop = true;
    private bool _stickyNotesInTaskbar;
    private bool _snapStickyNotes = true;

    public Brush? AccentBackground
    {
        get => _accentBackground;
        set
        {
            _accentBackground = value;

            if (HighContrast)
                HighContrastSmartAssist();

            OnPropertyChanged(null);
        }
    }

    public Brush? AccentForeground
    {
        get => _accentForeground;
        set
        {
            _accentForeground = value;

            if (HighContrast)
                HighContrastSmartAssist();

            OnPropertyChanged(null);
        }
    }

    public List<FontFamily> AvailableFonts { get; } = [];

    public HotKey CycleOpenNotesHotKey
    {
        get => _cycleOpenNotesHotKey;
        set
        {
            if (!HotKeyUtils.ReRegisterHotKey(HotKeyUtils.CycleOpenNotesHotKeyID, value))
            {
                EventBus.Publish(new NotificationRequestedEvent(Strings.BadHotKey!));
                return;
            }
            _cycleOpenNotesHotKey = value;
            OnPropertyChanged();
        }
    }

    public FontFamily? DefaultFont { get; private set; }

    private readonly string[] DefaultFonts = ["Segoe UI", "Helvetica Neue", "Arial", "Noto Sans", "Liberation Sans", "DejaVu Sans", "sans‑serif"];

    public bool FirstRun
    {
        get => _firstRun;
        set
        {
            _firstRun = value;
            OnPropertyChanged();
        }
    }

    public Brush? DisabledBackground
    {
        get => Desaturate(ListBackground as SolidColorBrush);
    }

    public Brush? DisabledForeground
    {
        get => Desaturate(ListForeground as SolidColorBrush);
    }

    public bool GridEnabled
    {
        get => _gridEnabled;
        set
        {
            _gridEnabled = value;
            OnPropertyChanged();
        }
    }

    public ICommand? HelpCommand { get; set; }

    public bool HighContrast
    {
        get => _highContrast;
        set
        {
            _highContrast = value;
            OnPropertyChanged(null);
        }
    }

    public bool HighContrastAssist
    {
        get => _highContrastAssist;
        set
        {
            _highContrastAssist = value;
            OnPropertyChanged();
        }
    }

    private bool HighContrastAssistInProgress;

    public string LastActiveDatabase { get; set; } = string.Empty;

    public List<string> LastActiveNotes { get; } = [];

    public Dictionary<string, double> LastActiveNotesHeight { get; } = [];

    public Dictionary<string, double> LastActiveNotesLeft { get; } = [];

    public Dictionary<string, double> LastActiveNotesTop { get; } = [];

    public Dictionary<string, double> LastActiveNotesWidth { get; } = [];

    public List<string> LastDatabases { get; } = [];

    public long LastUpdate { get; set; }

    public int LineTolerance
    {
        get => _lineTolerance;
        set
        {
            _lineTolerance = Math.Min(36, Math.Max(0, value));
            OnPropertyChanged();
        }
    }

    public Brush? ListBackground
    {
        get => _listBackground;
        set
        {
            _listBackground = value;

            if (HighContrast)
                HighContrastSmartAssist();

            OnPropertyChanged(null);
        }
    }

    public Brush? ListForeground
    {
        get => _listForeground;
        set
        {
            _listForeground = value;

            if (HighContrast)
                HighContrastSmartAssist();

            OnPropertyChanged(null);
        }
    }

    public FontFamily? MainFontFamily
    {
        get => _mainFontFamily;
        set
        {
            _mainFontFamily = value;
            MainTypeFace = new(value, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            OnPropertyChanged(null);
            EventBus.Publish(new NotesChangedEvent(CurrentDatabase));
        }
    }

    public double MainFontSize
    {
        get => _mainFontSize;
        set
        {
            _mainFontSize = Math.Min(22.0, Math.Max(9.0, value));
            OnPropertyChanged(null);
            EventBus.Publish(new NotesChangedEvent(CurrentDatabase));
        }
    }

    public Typeface? MainTypeFace
    {
        get => _mainTypeFace;
        set
        {
            _mainTypeFace = value;
            OnPropertyChanged(null);
            EventBus.Publish(new NotesChangedEvent(CurrentDatabase));
        }
    }

    public Brush? MenuBackground
    {
        get => _menuBackground;
        set
        {
            _menuBackground = value;

            if (HighContrast)
                HighContrastSmartAssist();

            OnPropertyChanged(null);
        }
    }

    public Brush? MenuForeground
    {
        get => _menuForeground;
        set
        {
            _menuForeground = value;

            if (HighContrast)
                HighContrastSmartAssist();

            OnPropertyChanged(null);
        }
    }

    public HotKey NewNoteHotKey
    {
        get => _newNoteHotKey;
        set
        {
            if (!HotKeyUtils.ReRegisterHotKey(HotKeyUtils.NewNoteHotKeyID, value))
            {
                EventBus.Publish(new NotificationRequestedEvent(Strings.BadHotKey!));
                return;
            }
            _newNoteHotKey = value;
            OnPropertyChanged();
        }
    }

    public double NoteClickthrough
    {
        get => _noteClickthrough;
        set
        {
            _noteClickthrough = value;
            NoteClickthroughInverse = value == 0.0 ? -1.0 : 1.0 / value;
            OnPropertyChanged();
        }
    }

    public double NoteClickthroughInverse
    {
        get => _noteClickthroughInverse;
        set
        {
            _noteClickthroughInverse = value;
            OnPropertyChanged();
        }
    }

    public double NoteTransparency
    {
        get => _noteTransparency;
        set
        {
            _noteTransparency = value;

            foreach (StickyNote note in OpenQueries)
            {
                if (!note.IsActive)
                    note.Opacity = 1.0 - (value * 0.01);
            }

            OnPropertyChanged();
        }
    }

    public HotKey PreviousNoteHotKey
    {
        get => _previousNoteHotKey;
        set
        {
            if (!HotKeyUtils.ReRegisterHotKey(HotKeyUtils.PreviousNoteHotKeyID, value))
            {
                EventBus.Publish(new NotificationRequestedEvent(Strings.BadHotKey!));
                return;
            }
            _previousNoteHotKey = value;
            OnPropertyChanged();
        }
    }

    public bool PromptForUpdate
    {
        get => _promptForUpdate;
        set
        {
            _promptForUpdate = value;
            OnPropertyChanged();
        }
    }

    public bool PromptOnUnsaved
    {
        get => _promptOnUnsaved;
        set
        {
            _promptOnUnsaved = value;
            OnPropertyChanged();
        }
    }

    public bool QueryAllDatabases
    {
        get => _queryAllDatabases;
        set
        {
            _queryAllDatabases = value;
            OnPropertyChanged();
        }
    }

    public ObservableCollection<PathItem> RecentDatabases { get; } = [];

    public IReadOnlyList<NoteRecord> RecentNotes
    {
        get => _recentNotes;
        set
        {
            _recentNotes = value ?? [];
            OnPropertyChanged();
        }
    }

    public ObservableCollection<NoteRecord> SearchResults { get; } = [];

    public Brush? SelectionBackground
    {
        get => _selectionBackground;
        set
        {
            _selectionBackground = value;

            if (HighContrast)
                HighContrastSmartAssist();

            OnPropertyChanged(null);
        }
    }

    public Brush? SelectionForeground
    {
        get => _selectionForeground;
        set
        {
            _selectionForeground = value;

            if (HighContrast)
                HighContrastSmartAssist();

            OnPropertyChanged(null);
        }
    }

    public bool StickyNotesOnTop
    {
        get => _stickyNotesOnTop;
        set
        {
            _stickyNotesOnTop = value;
            StickyNotesInTaskbar = !value;
            OnPropertyChanged();
        }
    }

    public bool StickyNotesInTaskbar
    {
        get => _stickyNotesInTaskbar;
        set
        {
            _stickyNotesInTaskbar = value;
            OnPropertyChanged();
        }
    }

    public Theme SelectedTheme
    {
        get => _selectedTheme;
        set
        {
            _selectedTheme = value;
            OnPropertyChanged();

            SwitchTheme(value);
        }
    }

    public double SmallFontSize => MainFontSize - 1.0;

    public bool SnapStickyNotes
    {
        get => _snapStickyNotes;
        set
        {
            _snapStickyNotes = value;
            OnPropertyChanged();
        }
    }
    public List<Theme> ThemeCollection { get; } = [];

    public string VersionString { get; } = $"v. {Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)} © Taica, {GetBuildYear(Assembly.GetExecutingAssembly())}";

    private static int GetBuildYear(Assembly assembly)
    {
        const string prefix = "+build";
        var attr = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();

        string? value = attr?.InformationalVersion;
        int index = value?.IndexOf(prefix, StringComparison.OrdinalIgnoreCase) ?? 0;
        if (index > 0 && DateTime.TryParseExact(value?[(index + prefix.Length)..], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var result))
            return result.Year;

        return default;
    }

    private void HighContrastSmartAssist([CallerMemberName] string? name = null)
    {
        if (!HighContrastAssist)
            return;

        if (name is null)
            return;

        if (HighContrastAssistInProgress)
            return;

        HighContrastAssistInProgress = true;

        try
        {
            var type = GetType();

            SolidColorBrush GetBrush(string p) => type.GetProperty(p)?.GetValue(this) as SolidColorBrush ?? Brushes.Black;
            void SetBrush(string p, Brush? v) => type.GetProperty(p)?.SetValue(this, v);

            string otherName = name switch
            {
                "AccentForeground" => "AccentBackground",
                "AccentBackground" => "AccentForeground",
                "ListForeground" => "ListBackground",
                "ListBackground" => "ListForeground",
                "MenuForeground" => "MenuBackground",
                "MenuBackground" => "MenuForeground",
                "SelectionForeground" => "SelectionBackground",
                "SelectionBackground" => "SelectionForeground",
                _ => string.Empty
            };

            if (otherName.Length == 0)
                return;

            Color fixedColor = GetBrush(name).Color;
            Color otherColor = GetBrush(otherName).Color;

            double Lfixed = GetRelativeLuminance(fixedColor);
            double Lother = GetRelativeLuminance(otherColor);

            double currentRatio = (Math.Max(Lfixed, Lother) + 0.05) / (Math.Min(Lfixed, Lother) + 0.05);

            if (currentRatio >= 7.0)
                return;

            double darkTarget = (Lfixed + 0.05) / 7.0 - 0.05;
            double lightTarget = 7.0 * (Lfixed + 0.05) - 0.05;

            bool canDarken = darkTarget >= 0.0;
            bool canLighten = lightTarget <= 1.0;

            Color newColor;

            if (canDarken && canLighten)
            {
                bool otherWasLighter = Lother > Lfixed;
                newColor = otherWasLighter
                    ? SetLuminance(otherColor, lightTarget, lighten: true)
                    : SetLuminance(otherColor, darkTarget, lighten: false);
            }
            else if (canLighten)
            {
                newColor = SetLuminance(otherColor, lightTarget, lighten: true);
            }
            else if (canDarken)
            {
                newColor = SetLuminance(otherColor, darkTarget, lighten: false);
            }
            else
            {
                double blackRatio = (Lfixed + 0.05) / 0.05;
                double whiteRatio = 1.05 / (Lfixed + 0.05);
                newColor = blackRatio >= whiteRatio ? Color.FromArgb(otherColor.A, 0, 0, 0) : Color.FromArgb(otherColor.A, 255, 255, 255);
            }

            SetBrush(otherName, new SolidColorBrush(newColor));
        }
        finally
        {
            HighContrastAssistInProgress = false;
        }
    }

    private void InitFonts()
    {
        AvailableFonts.Clear();
        AvailableFonts.AddRange(Fonts.SystemFontFamilies);
        AvailableFonts.Sort(new Comparison<FontFamily>((f1, f2) => string.CompareOrdinal(f1.Source, f2.Source)));

        for (int i = 0; i < AvailableFonts.Count && DefaultFont is null; i++)
        {
            if (DefaultFonts.Contains(AvailableFonts[i].Source))
                DefaultFont ??= AvailableFonts[i];
        }
    }

    private void InitThemes()
    {
        ThemeCollection.Clear();
        ThemeCollection.AddRange(Themes.ThemeCollection);
        ThemeCollection.Sort(new Comparison<Theme>((t1, t2) => string.CompareOrdinal(t1.Name, t2.Name)));
    }

    internal async Task Load()
    {
        InitFonts();
        InitThemes();

        if (!File.Exists(SettingsFile))
            return;

        foreach (string setting in File.ReadAllLines(SettingsFile))
        {
            string[] keyValue;

            try
            {
                keyValue = setting.Trim().Split(':', 2);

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
                switch (keyValue[0])
                {
                    case "AccentBackground":
                        _accentBackground = BrushFromBytes(keyValue[1]);
                        break;
                    case "AccentForeground":
                        _accentForeground = BrushFromBytes(keyValue[1]);
                        break;
                    case "CycleOpenNotesHotKey":
                        _cycleOpenNotesHotKey = HotKey.FromString(keyValue[1]);
                        _cycleOpenNotesHotKey.KeyID = HotKeyUtils.CycleOpenNotesHotKeyID;
                        break;
                    case "FirstRun":
                        if (!bool.TryParse(keyValue[1], out var firstRun))
                            firstRun = true;

                        FirstRun = firstRun;
                        break;
                    case "FontFamily":
                        MainFontFamily = new(keyValue[1]);
                        break;
                    case "FontSize":
                        if (!double.TryParse(keyValue[1], CultureInfo.InvariantCulture, out var mainFontSize))
                            mainFontSize = 11.0;

                        MainFontSize = mainFontSize;
                        break;
                    case "HighContrast":
                        if (!bool.TryParse(keyValue[1], out var highContrast))
                            highContrast = false;

                        HighContrast = highContrast;
                        break;
                    case "HighContrastAssist":
                        if (!bool.TryParse(keyValue[1], out var highContrastAssist))
                            highContrastAssist = true;

                        HighContrastAssist = highContrastAssist;
                        break;
                    case "LastActiveDatabase":
                        LastActiveDatabase = keyValue[1];
                        break;
                    case "LastActiveNotes":
                        foreach (var note in keyValue[1].Split(';').Distinct())
                        {
                            if (!string.IsNullOrWhiteSpace(note))
                                LastActiveNotes.Add(note);
                        }

                        break;
                    case "LastActiveNotesHeight":
                        foreach (var sHeight in keyValue[1].Split(';').Distinct())
                        {
                            var hSplit = sHeight.Split(':');
                            if (hSplit.Length < 3)
                                continue;

                            if (int.TryParse(hSplit[2], CultureInfo.InvariantCulture, out var dHeight))
                                LastActiveNotesHeight.TryAdd(hSplit[0] + ":" + hSplit[1], dHeight);
                        }
                        break;
                    case "LastActiveNotesLeft":
                        foreach (var sLeft in keyValue[1].Split(';').Distinct())
                        {
                            var lSplit = sLeft.Split(':');
                            if (lSplit.Length < 3)
                                continue;

                            if (int.TryParse(lSplit[2], CultureInfo.InvariantCulture, out var dLeft))
                                LastActiveNotesLeft.TryAdd(lSplit[0] + ":" + lSplit[1], dLeft);
                        }
                        break;
                    case "LastActiveNotesTop":
                        foreach (var sTop in keyValue[1].Split(';').Distinct())
                        {
                            var tSplit = sTop.Split(':');
                            if (tSplit.Length < 3)
                                continue;

                            if (int.TryParse(tSplit[2], CultureInfo.InvariantCulture, out var dTop))
                                LastActiveNotesTop.TryAdd(tSplit[0] + ":" + tSplit[1], dTop);
                        }
                        break;
                    case "LastActiveNotesWidth":
                        foreach (var sWidth in keyValue[1].Split(';').Distinct())
                        {
                            var wSplit = sWidth.Split(':');
                            if (wSplit.Length < 3)
                                continue;

                            if (int.TryParse(wSplit[2], CultureInfo.InvariantCulture, out var dWidth))
                                LastActiveNotesWidth.TryAdd(wSplit[0] + ":" + wSplit[1], dWidth);
                        }
                        break;
                    case "LastDatabases":
                        FirstRun = false;
                        LastDatabases.AddRange(keyValue[1].Replace("?\\", AppDataFolder).Split(';').Distinct().Where(File.Exists));
                        break;
                    case "LastUpdate":
                        if (!long.TryParse(keyValue[1], CultureInfo.InvariantCulture, out var lastUpdate))
                            lastUpdate = 0;

                        LastUpdate = lastUpdate;
                        break;
                    case "ListBackground":
                        _listBackground = BrushFromBytes(keyValue[1]);
                        break;
                    case "ListForeground":
                        _listForeground = BrushFromBytes(keyValue[1]);
                        break;
                    case "MenuBackground":
                        _menuBackground = BrushFromBytes(keyValue[1]);
                        break;
                    case "MenuForeground":
                        _menuForeground = BrushFromBytes(keyValue[1]);
                        break;
                    case "NewNoteHotKey":
                        _newNoteHotKey = HotKey.FromString(keyValue[1]);
                        _newNoteHotKey.KeyID = HotKeyUtils.NewNoteHotKeyID;
                        break;
                    case "NoteClickthrough":
                        if (!double.TryParse(keyValue[1], CultureInfo.InvariantCulture, out var clickthrough))
                            clickthrough = 0.0;

                        NoteClickthrough = clickthrough;
                        break;
                    case "NoteTransparency":
                        if (!double.TryParse(keyValue[1], CultureInfo.InvariantCulture, out var transparency))
                            transparency = 0.0;

                        NoteTransparency = transparency;
                        break;
                    case "PreviousNoteHotKey":
                        _previousNoteHotKey = HotKey.FromString(keyValue[1]);
                        _previousNoteHotKey.KeyID = HotKeyUtils.PreviousNoteHotKeyID;
                        break;
                    case "PromptForUpdate":
                        if (!bool.TryParse(keyValue[1], out var promptForUpdate))
                            promptForUpdate = true;

                        PromptForUpdate = promptForUpdate;
                        break;
                    case "PromptOnUnsaved":
                        if (!bool.TryParse(keyValue[1], out var promptOnUnsaved))
                            promptOnUnsaved = true;

                        PromptOnUnsaved = promptOnUnsaved;
                        break;
                    case "QueryAllDatabases":
                        if (!bool.TryParse(keyValue[1], out var queryAllDatabases))
                            queryAllDatabases = false;

                        QueryAllDatabases = queryAllDatabases;
                        break;
                    case "RecentDatabases":
                        FirstRun = false;

                        foreach (var path in keyValue[1].Replace("?\\", AppDataFolder).Split(';').Distinct())
                            RecentDatabases.Add(new() { FullPath = path });

                        break;
                    case "RecentNotesSortMode":
                        if (!int.TryParse(keyValue[1], CultureInfo.InvariantCulture, out var sortMode))
                            sortMode = (int)SortType.ByChange;

                        RecentEntriesSortMode = (SortType)sortMode;
                        break;
                    case "RibbonDisplayMode":
                        if (!int.TryParse(keyValue[1], CultureInfo.InvariantCulture, out var displayMode))
                            displayMode = (int)DisplayType.Content;

                        RibbonTabContent = (DisplayType)displayMode;
                        break;
                    case "SelectedTheme":
                        _selectedTheme = Themes.GetTheme(keyValue[1]);
                        break;
                    case "SelectionBackground":
                        _selectionBackground = BrushFromBytes(keyValue[1]);
                        break;
                    case "SelectionForeground":
                        _selectionForeground = BrushFromBytes(keyValue[1]);
                        break;
                    case "SnapStickyNotes":
                        if (!bool.TryParse(keyValue[1], out var snapStickyNotes))
                            snapStickyNotes = true;

                        SnapStickyNotes = snapStickyNotes;
                        break;
                    case "StickyNotesOnTop":
                        if (!bool.TryParse(keyValue[1], out var notesOnTop))
                            StickyNotesOnTop = true;

                        StickyNotesOnTop = notesOnTop;
                        break;
                    default:
                        break;
                }
            }
            catch (Exception ex)
            {
                App.LogException(ex);
                continue;
            }
        }

        OnPropertyChanged(null);
    }

    internal void RestoreActiveNotes()
    {
        foreach (var openNote in LastActiveNotes)
        {
            var oSplit = openNote.Split(':');
            if (oSplit.Length < 2)
                continue;

            if (!Guid.TryParse(oSplit[1], out var gNote))
                continue;

            Database? target = null;
            foreach (Database db in Databases)
            {
                if (oSplit[0].Equals(db.Name, StringComparison.OrdinalIgnoreCase))
                    target = db;
            }

            if (target is null)
                continue;

            if (!target.HasRecord(gNote))
                continue;

            if (target.GetRecord(gNote) is not NoteRecord note)
                continue;

            if (OpenQuery(note) is not StickyNote result)
                continue;

            if (LastActiveNotesHeight.TryGetValue($"{target.Name}:{gNote}", out var openHeight))
                result.Height = openHeight;

            if (LastActiveNotesLeft.TryGetValue($"{target.Name}:{gNote}", out var openLeft))
                result.Left = openLeft;

            if (LastActiveNotesTop.TryGetValue($"{target.Name}:{gNote}", out var openTop))
                result.Top = openTop;

            if (LastActiveNotesWidth.TryGetValue($"{target.Name}:{gNote}", out var openWidth))
                result.Width = openWidth;
        }

        LastActiveNotes.Clear();
        LastActiveNotesHeight.Clear();
        LastActiveNotesLeft.Clear();
        LastActiveNotesTop.Clear();
        LastActiveNotesWidth.Clear();
    }

    internal void Save() => File.WriteAllLines(SettingsFile, [
        $"AccentBackground:{BytesFromBrush(_accentBackground)}",
        $"AccentForeground:{BytesFromBrush(_accentForeground)}",
        $"CycleOpenNotesHotKey:{CycleOpenNotesHotKey.ToString(false)}",
        $"FirstRun:{FirstRun}",
        $"FontFamily:{MainFontFamily?.Source}",
        $"FontSize:{MainFontSize.ToString(CultureInfo.InvariantCulture)}",
        $"HighContrast:{HighContrast}",
        $"HighContrastAssist:{HighContrastAssist}",
        $"LastActiveDatabase:{CurrentDatabase.Name}",
        $"LastActiveNotes:{string.Join(';', OpenQueries.Select(query => $"{query.ViewModel.Record.DB?.Name}:{query.ViewModel.Record.UUID}"))}",
        $"LastActiveNotesHeight:{string.Join(';', OpenQueries.Select(query => $"{query.ViewModel.Record.DB?.Name}:{query.ViewModel.Record.UUID}:{query.Height.ToString(CultureInfo.InvariantCulture)}"))}",
        $"LastActiveNotesLeft:{string.Join(';', OpenQueries.Select(query => $"{query.ViewModel.Record.DB?.Name}:{query.ViewModel.Record.UUID}:{query.Left.ToString(CultureInfo.InvariantCulture)}"))}",
        $"LastActiveNotesTop:{string.Join(';', OpenQueries.Select(query => $"{query.ViewModel.Record.DB?.Name}:{query.ViewModel.Record.UUID}:{query.Top.ToString(CultureInfo.InvariantCulture)}"))}",
        $"LastActiveNotesWidth:{string.Join(';', OpenQueries.Select(query => $"{query.ViewModel.Record.DB?.Name}:{query.ViewModel.Record.UUID}:{query.Width.ToString(CultureInfo.InvariantCulture)}"))}",
        $"LastDatabases:{string.Join(';', DatabaseFiles.Distinct().Where(File.Exists)).Replace(AppDataFolder, "?\\")}",
        $"LastUpdate:{LastUpdate.ToString(CultureInfo.InvariantCulture)}",
        $"ListBackground:{BytesFromBrush(_listBackground)}",
        $"ListForeground:{BytesFromBrush(_listForeground)}",
        $"MenuBackground:{BytesFromBrush(_menuBackground)}",
        $"MenuForeground:{BytesFromBrush(_menuForeground)}",
        $"NewNoteHotKey:{NewNoteHotKey.ToString(false)}",
        $"NoteClickthrough:{NoteClickthrough.ToString(CultureInfo.InvariantCulture)}",
        $"NoteTransparency:{NoteTransparency.ToString(CultureInfo.InvariantCulture)}",
        $"PreviousNoteHotKey:{PreviousNoteHotKey.ToString(false)}",
        $"PromptForUpdate:{PromptForUpdate}",
        $"PromptOnUnsaved:{PromptOnUnsaved}",
        $"QueryAllDatabases:{QueryAllDatabases}",
        $"RecentDatabases:{string.Join(';', RecentDatabases.Select(item => item.FullPath).Distinct()).Replace(AppDataFolder, "?\\")}",
        $"RecentNotesSortMode:{((int)RecentEntriesSortMode).ToString(CultureInfo.InvariantCulture)}",
        $"RibbonDisplayMode:{((int)RibbonTabContent).ToString(CultureInfo.InvariantCulture)}",
        $"SelectedTheme:{SelectedTheme}",
        $"SelectionBackground:{BytesFromBrush(_selectionBackground)}",
        $"SelectionForeground:{BytesFromBrush(_selectionForeground)}",
        $"SnapStickyNotes:{SnapStickyNotes}",
        $"StickyNotesOnTop:{StickyNotesOnTop}",
    ]);
}
