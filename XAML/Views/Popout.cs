using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace SylverInk.XAML;

public partial class Popout : Window, IDisposable
{
    [DllImport("user32.dll")]
    static extern bool GetCursorPos(out SimplePoint pPoint);

    [DllImport("user32.dll")]
    static extern int GetWindowLong(nint hwnd, int index);

    [DllImport("user32.dll")]
    static extern int SetWindowLong(nint hwnd, int index, int newStyle);

    [StructLayout(LayoutKind.Sequential)]
    private struct SimplePoint(int x, int y)
    {
        internal int X = x;
        internal int Y = y;
    }

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_TRANSPARENT = 0x00000020;

    private bool Dragging { get; set; }
    private Point DragMouseCoords { get; set; } = new(0, 0);
    private DispatcherTimer? EnterMonitor { get; set; }
    private long EnterTime { get; set; }
    private nint HWnd { get; set; }
    private DispatcherTimer? LeaveMonitor { get; set; }
    private long LeaveTime { get; set; }
    private bool MouseInside { get; set; }
    private DispatcherTimer? MouseMonitor { get; set; }
    private double SnapTolerance { get; } = 20.0;
    private double StartOpacity { get; set; }
    protected PopoutViewModel ViewModelProperty { get; set; }
    internal virtual PopoutViewModel ViewModel => ViewModelProperty;

    internal Popout()
    {
        ViewModelProperty = new();
    }

    protected virtual void Construct(PopoutViewModel viewModel) => ViewModelProperty = viewModel;

    public void Dispose()
    {
        StopMonitors();
        GC.SuppressFinalize(this);
    }

    private void FadeTick(DispatcherTimer timer, long startTicks, double targetOpacity, Action? onComplete)
    {
        double seconds = (DateTime.UtcNow.Ticks - startTicks) * 1E-7;

        if (seconds >= CommonUtils.Settings.NoteClickthrough || CommonUtils.Settings.NoteTransparency == 0.0)
        {
            timer.Stop();
            Opacity = targetOpacity;
            onComplete?.Invoke();
            return;
        }

        double t = Math.Clamp(seconds * CommonUtils.Settings.NoteClickthroughInverse, 0.0, 1.0);
        Opacity = Lerp(StartOpacity, targetOpacity, t * t);
    }

    private void InitEnterMonitor()
    {
        EnterMonitor = new() { Interval = TimeSpan.FromMilliseconds(20) };
        EnterMonitor.Tick += (_, _) => FadeTick(EnterMonitor!, EnterTime, 1.0, () => Concurrent(UnsetWindowExTransparent));
    }

    private void InitLeaveMonitor()
    {
        LeaveMonitor = new() { Interval = TimeSpan.FromMilliseconds(20) };
        LeaveMonitor.Tick += (_, _) => FadeTick(LeaveMonitor!, LeaveTime, 1.0 - CommonUtils.Settings.NoteTransparency * 0.01, null);
    }

    private void InitMonitors()
    {
        InitEnterMonitor();
        InitLeaveMonitor();
        InitMouseMonitor();
    }

    private void InitMouseMonitor()
    {
        MouseMonitor = new() { Interval = TimeSpan.FromMilliseconds(100) };
        MouseMonitor.Tick += WindowMouseMonitor;
    }

    private bool Near(double a, double b) => Math.Abs(a - b) < SnapTolerance;

    protected void Popout_IsKeyboardFocusWithinChanged(object? sender, DependencyPropertyChangedEventArgs e)
    {
        if ((bool)e.NewValue)
            FocusedQuery = this;
    }

    protected void Result_Closed(object? sender, EventArgs e)
    {
        StopMonitors();
        EventBus.Publish(new NotesChangedEvent(CurrentDatabase));
    }

    private bool SetClickThrough(bool enabled)
    {
        int style = GetWindowLong(HWnd, GWL_EXSTYLE);
        style = enabled
            ? style | WS_EX_LAYERED | WS_EX_TRANSPARENT
            : style & ~WS_EX_LAYERED & ~WS_EX_TRANSPARENT;
        return SetWindowLong(HWnd, GWL_EXSTYLE, style) != 0;
    }

    private bool SetWindowExTransparent() => SetClickThrough(true);

    private Point Snap(ref Point coords)
    {
        bool xSnapped = false, ySnapped = false;

        foreach (Popout other in OpenQueries)
        {
            if (ReferenceEquals(other.ViewModel, ViewModel))
                continue;

            var self = new Rect(coords.X, coords.Y, Width, Height);
            var o = new Rect(other.Left, other.Top, other.Width, other.Height);

            bool xOverlap = self.Left <= o.Right && o.Left <= self.Right;
            bool yOverlap = self.Top <= o.Bottom && o.Top <= self.Bottom;

            // Opposite-corner snaps: align this window's near edge with the other's far edge.
            if (!xSnapped)
            {
                if (Near(self.Left, o.Right) && yOverlap) { coords.X = o.Right; xSnapped = true; }
                else if (Near(self.Right, o.Left) && yOverlap) { coords.X = o.Left - Width; xSnapped = true; }
            }

            if (!ySnapped)
            {
                if (Near(self.Top, o.Bottom) && xOverlap) { coords.Y = o.Bottom; ySnapped = true; }
                else if (Near(self.Bottom, o.Top) && xOverlap) { coords.Y = o.Top - Height; ySnapped = true; }
            }

            if (xSnapped && ySnapped)
                return coords;

            // Matching-corner snaps: align same-side edges once the other axis is already snapped.
            if (!xSnapped && ySnapped)
            {
                if (Near(self.Left, o.Left)) { coords.X = o.Left; return coords; }
                if (Near(self.Right, o.Right)) { coords.X = o.Right - Width; return coords; }
            }

            if (xSnapped && !ySnapped)
            {
                if (Near(self.Top, o.Top)) { coords.Y = o.Top; return coords; }
                if (Near(self.Bottom, o.Bottom)) { coords.Y = o.Bottom - Height; return coords; }
            }
        }

        return coords;
    }

    private void StopMonitors()
    {
        EnterMonitor?.Stop();
        LeaveMonitor?.Stop();
        MouseMonitor?.Stop();
    }

    private bool UnsetWindowExTransparent() => SetClickThrough(false);

    protected void WindowActivated(object? sender, EventArgs e)
    {
        Opacity = 1.0;
        ViewModel.IsFocused = true;
        UnsetWindowExTransparent();
    }

    protected void WindowDeactivated(object? sender, EventArgs e)
    {
        Opacity = 1.0 - CommonUtils.Settings.NoteTransparency * 0.01;
        ViewModel.IsFocused = false;
        SetWindowExTransparent();
    }

    protected virtual void WindowLoaded(object? sender, RoutedEventArgs e)
    {
        HWnd = new WindowInteropHelper(this).Handle;
        InitMonitors();
        MouseMonitor?.Start();
    }

    protected void WindowMouseDown(object? sender, MouseButtonEventArgs e)
    {
        var n = PointToScreen(e.GetPosition(null));
        CaptureMouse();
        DragMouseCoords = new(Left - n.X, Top - n.Y);
        Dragging = true;
    }

    protected void WindowMouseEnter(object sender, MouseEventArgs e)
    {
        if (IsActive || EnterMonitor?.IsEnabled is true)
            return;

        LeaveMonitor?.Stop();
        StartOpacity = Opacity;
        EnterTime = DateTime.UtcNow.Ticks;

        if (CommonUtils.Settings.NoteClickthrough == 0.0)
        {
            Concurrent(WindowActivated, this, EventArgs.Empty);
            return;
        }

        EnterMonitor?.Start();
    }

    protected void WindowMouseLeave(object sender, MouseEventArgs e)
    {
        if (IsActive || LeaveMonitor?.IsEnabled is true)
            return;

        EnterMonitor?.Stop();
        StartOpacity = Opacity;
        Concurrent(SetWindowExTransparent);
        LeaveTime = DateTime.UtcNow.Ticks;

        if (CommonUtils.Settings.NoteClickthrough == 0.0)
        {
            Concurrent(WindowDeactivated, this, EventArgs.Empty);
            return;
        }

        LeaveMonitor?.Start();
    }

    private void WindowMouseMonitor(object? sender, EventArgs e)
    {
        if (!GetCursorPos(out SimplePoint screenPos))
            return;

        Point position;
        try
        {
            position = PointFromScreen(new(screenPos.X, screenPos.Y));
        }
        catch (Exception ex)
        {
            App.LogException(ex);
            return;
        }

        bool inside = position.X >= 0.0 && position.X <= Width
            && position.Y >= 0.0 && position.Y <= Height;

        if (inside == MouseInside)
            return;

        MouseInside = inside;
        RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = inside ? Mouse.MouseEnterEvent : Mouse.MouseLeaveEvent });
    }

    protected void WindowMouseUp(object? sender, MouseButtonEventArgs e)
    {
        if (!Dragging)
            return;

        ReleaseMouseCapture();
        DragMouseCoords = new(0, 0);
        Dragging = false;
    }

    protected void WindowMove(object? sender, MouseEventArgs e)
    {
        if (!Dragging)
            return;

        var mouse = PointToScreen(e.GetPosition(null));
        var coords = new Point(DragMouseCoords.X + mouse.X, DragMouseCoords.Y + mouse.Y);

        if (CommonUtils.Settings.SnapStickyNotes)
            Snap(ref coords);

        Left = coords.X;
        Top = coords.Y;
    }
}
