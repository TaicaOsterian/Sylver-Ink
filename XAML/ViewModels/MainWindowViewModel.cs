using SylverInk.XAML.Menus;

namespace SylverInk.XAML.ViewModels;

internal sealed class MainWindowViewModel : ViewModelBase
{
    private double _pixelsPerInchY = 96.0;
    private int _refreshToken;
    private double _viewportHeight;
    private double _viewportWidth;

    public FileMenuViewModel FileMenu { get; private set; }
    public DatabaseMenuViewModel DatabaseMenu { get; private set; }
    public NetworkMenuViewModel NetworkMenu { get; private set; }
    public HelpMenuViewModel HelpMenu { get; private set; }

    internal MainWindowViewModel()
    {
        FileMenu = new();
        DatabaseMenu = new();
        NetworkMenu = new();
        HelpMenu = new();

        EventBus.Subscribe<NotesChangedEvent>(OnNotesChanged);
    }

    private static List<NoteRecord> BuildRecentNotesSnapshot(double viewportHeight, double pixelsPerInchY)
    {
        var pixelRatio = CommonUtils.Settings.MainFontSize * pixelsPerInchY / 72.0;
        var typeface = CommonUtils.Settings.MainTypeFace!;
        var lineHeight = pixelRatio * typeface.FontFamily.LineSpacing;
        var lineRatio = Math.Max(1.0, (viewportHeight / lineHeight) - 0.5);
        var target = (int)Math.Min(lineRatio, CurrentDatabase.RecordCount);

        if (target <= 0)
            return [];

        var records = CurrentDatabase.Sort(RecentEntriesSortMode);
        var result = new List<NoteRecord>(target);
        for (int i = 0; i < target; i++)
        {
            try
            {
                records[i].Refresh();
                result.Add(records[i]);
            }
            catch (IndexOutOfRangeException)
            {
                // Very rarely, a race can occur between here and the target being assigned.
                break;
            }
        }

        return result;
    }

    private async void OnNotesChanged(NotesChangedEvent e)
    {
        if (e.SourceDatabase is null)
            return;

        if (DelayVisualUpdates)
            return;

        await RefreshRecentNotesAsync();
    }

    internal void OnViewportMetricsChanged(double width, double height, double pixelsPerInchY)
    {
        bool changed = width != _viewportWidth || height != _viewportHeight || pixelsPerInchY != _pixelsPerInchY;
        _viewportWidth = width;
        _viewportHeight = height;
        _pixelsPerInchY = pixelsPerInchY;
        if (changed)
            EventBus.Publish(new NotesChangedEvent(CurrentDatabase));
    }

    internal async Task RefreshRecentNotesAsync()
    {
        if (!CanResize || CommonUtils.Settings.MainTypeFace is null || _viewportHeight <= 0)
            return;

        int token = ++_refreshToken;
        double height = _viewportHeight;
        double dpiY = _pixelsPerInchY;

        List<NoteRecord> snapshot;

        try
        {
            Concurrent(UpdateRibbonTabs);
            snapshot = BuildRecentNotesSnapshot(height, dpiY);

            var previous = CommonUtils.Settings.RecentNotes;
            if (previous.Count == snapshot.Count && previous.SequenceEqual(snapshot))
                return;
        }
        catch (Exception e)
        {
            App.LogException(e);
            return;
        }

        if (token != _refreshToken)
            return; // Superseded by a newer request

        CommonUtils.Settings.RecentNotes = snapshot;
    }
}
