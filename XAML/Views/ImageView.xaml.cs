namespace SylverInk.XAML;

/// <summary>
/// Interaction logic for ImageView.xaml
/// </summary>
public sealed partial class ImageView : Popout
{
    private Point dragStartPoint;
    private Matrix dragMatrix;
    private UIElement? element;
    private Matrix home = Matrix.Identity;
    private Control? parentControl;
    internal override ImageViewViewModel ViewModel => (ImageViewViewModel)ViewModelProperty;

    internal ImageView()
    {
        DataContext = new ImageViewViewModel();
        Construct((ImageViewViewModel)DataContext);
        ViewModel.RequestClose += (_, _) => HandleClose();
        InitializeComponent();
    }

    private void Canvas_Loaded(object? sender, RoutedEventArgs e)
    {
        if (sender is not Canvas canvas)
            return;

        element = canvas;
        CheckSource();

        DependencyObject d = element;
        while (d != null)
        {
            d = VisualTreeHelper.GetParent(d);
            if (d is not Control control)
                continue;

            parentControl = control;
            parentControl.Background ??= Brushes.Transparent;
            parentControl.MouseWheel += Control_MouseWheel;
            parentControl.MouseLeftButtonDown += Control_MouseLeftButtonDown;
            break;
        }
    }

    private void Canvas_ZoomClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button)
            return;

        double scaleDelta = 1.0;
        switch (button.Content)
        {
            case "+":
                scaleDelta = 1.15;
                break;
            case "-":
                scaleDelta = 0.85;
                break;
        }

        Zoom(scaleDelta);

        e.Handled = true;
    }

    private void CheckSource()
    {
        if (element is not Canvas canvas)
            return;

        if (ViewModel.Source is null)
            return;

        if (canvas.Children.Contains(ViewModel.Source))
            return;

        canvas.Children.Add(ViewModel.Source);
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, UpdateHome);
    }

    internal void Construct(ImageContainer container)
    {
        ViewModel.Source = container;
        CheckSource();
        OpenImages.Add(this);
    }

    private void Control_MouseLeftButtonDown(object? sender, MouseButtonEventArgs e)
    {
        if (sender is not Control c)
            return;

        if (!c.CaptureMouse())
            return;

        dragStartPoint = e.GetPosition(c);
        dragMatrix = GetMatrixTransform().Matrix;

        c.MouseMove += Control_MouseMove;
        c.MouseLeftButtonUp += Control_MouseLeftButtonUp;

        e.Handled = true;
    }

    private void Control_MouseLeftButtonUp(object? sender, MouseButtonEventArgs e)
    {
        if (sender is not Control c)
            return;

        c.ReleaseMouseCapture();
        c.MouseMove -= Control_MouseMove;
        c.MouseLeftButtonUp -= Control_MouseLeftButtonUp;

        e.Handled = true;
    }

    private void Control_MouseMove(object? sender, MouseEventArgs e)
    {
        if (sender is not Control c)
            return;

        var p2 = e.GetPosition(c);
        var x = p2.X - dragStartPoint.X;
        var y = p2.Y - dragStartPoint.Y;
        Pan(x, y);

        e.Handled = true;
    }

    private void Control_MouseWheel(object? sender, MouseWheelEventArgs e)
    {
        if (sender is not Control c)
            return;

        if (c.IsMouseCaptured)
            return;

        MatrixTransform mt = GetMatrixTransform();

        var p = e.GetPosition(element);
        var matrix = mt.Matrix;

        double scaleCurrent = matrix.M11;
        double scaleDelta = (e.Delta > 0) ? 1.05 : 0.95;

        var p2 = matrix.Transform(new Point(0, 0));
        var centerX = (scaleCurrent * p.X) + p2.X;
        var centerY = (scaleCurrent * p.Y) + p2.Y;

        matrix.ScaleAt(scaleDelta, scaleDelta, centerX, centerY);
        mt.Matrix = matrix;
        ViewModel.ZoomLevel *= scaleDelta;

        e.Handled = true;
    }

    private MatrixTransform GetMatrixTransform()
    {
        if (element is null)
            return new MatrixTransform();

        if (element.RenderTransform is not MatrixTransform mt || mt.IsFrozen)
        {
            mt = new MatrixTransform();
            element.RenderTransform = mt;
        }

        return mt;
    }

    private void HandleClose()
    {
        OpenImages.Remove(this);
        Close();
        ViewModel?.Source?.Dispose();
        base.Dispose();
    }

    private void ImageView_KeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.OemComma:
                Zoom(0.85);
                e.Handled = true;
                break;
            case Key.OemPeriod:
                Zoom(1.15);
                e.Handled = true;
                break;
            case Key.OemQuestion:
                UpdateHome();
                e.Handled = true;
                break;
            case Key.Left:
            case Key.A:
                PanRelative(5.0, 0.0);
                e.Handled = true;
                break;
            case Key.Right:
            case Key.D:
                PanRelative(-5.0, 0.0);
                e.Handled = true;
                break;
            case Key.Up:
            case Key.W:
                PanRelative(0.0, 5.0);
                e.Handled = true;
                break;
            case Key.Down:
            case Key.S:
                PanRelative(0.0, -5.0);
                e.Handled = true;
                break;
        }
    }

    private void Pan(double x, double y)
    {
        MatrixTransform mt = GetMatrixTransform();
        var matrix = dragMatrix;
        matrix.Translate(x, y);
        mt.Matrix = matrix;
    }

    private void PanRelative(double x, double y)
    {
        MatrixTransform mt = GetMatrixTransform();
        var matrix = mt.Matrix;
        matrix.Translate(x, y);
        mt.Matrix = matrix;
    }

    private void UpdateHome()
    {
        if (parentControl is null || ViewModel.Source is null)
            return;

        double dx = (parentControl.ActualWidth - ViewModel.Source.ActualWidth) * 0.5;
        double dy = (parentControl.ActualHeight - ViewModel.Source.ActualHeight) * 0.5;

        home = Matrix.Identity;
        home.Translate(dx, dy);

        GetMatrixTransform().Matrix = home;
        ViewModel.ZoomLevel = 1.0;

        return;
    }

    private void Zoom(double factor)
    {
        if (factor == 1.0)
        {
            UpdateHome();
            return;
        }

        if (parentControl is null)
            return;

        MatrixTransform mt = GetMatrixTransform();
        Matrix matrix = mt.Matrix;

        double centerX = parentControl.ActualWidth * 0.5;
        double centerY = parentControl.ActualHeight * 0.5;

        matrix.ScaleAt(factor, factor, centerX, centerY);
        mt.Matrix = matrix;
        ViewModel.ZoomLevel *= factor;
    }
}
