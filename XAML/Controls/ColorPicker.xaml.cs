using System.Windows.Automation;
using System.Windows.Shapes;

namespace SylverInk.XAML.Controls;

/// <summary>
/// Interaction logic for ColorPicker.xaml
/// </summary>
public sealed partial class ColorPicker : UserControl
{
    private List<SolidColorBrush> AvailableBrushes { get; set; } = [];
    private string? ColorTag { get; set; }
    private Brush? LastColorSelection { get; set; }
    private RichTextBox? TextTarget { get; set; }
    internal ColorPickerViewModel ViewModel => (ColorPickerViewModel)DataContext;

    public ColorPicker()
    {
        DataContext = new ColorPickerViewModel();
        ViewModel.RequestSave += Save;
        InitializeComponent();
    }

    private void Cancel(object? sender, EventArgs e)
    {
        ViewModel.IsColorGridOpen = false;
        ViewModel.IsCustomSelectionOpen = false;
        TextTarget?.Focus();
    }

    private void ColorGridKeyDown(object sender, KeyEventArgs e)
    {
        void SimulatePress()
        {
            foreach (Button b in ColorGrid.Children.OfType<Button>())
            {
                if (!b.IsKeyboardFocused)
                    continue;

                b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                break;
            }
        }

        switch (e.Key)
        {
            case Key.Enter:
                SimulatePress();
                Cancel(sender, e);
                e.Handled = true;
                break;
            case Key.Space:
                SimulatePress();
                e.Handled = true;
                break;
            case Key.Escape:
                Cancel(sender, e);
                e.Handled = true;
                break;
        }
    }

    private void ColorGridOpened(object? sender, EventArgs e)
    {
        SolidColorBrush? current = (SolidColorBrush?)(LastColorSelection ?? TextTarget?.Foreground);

        foreach (Button b in ColorGrid.Children.OfType<Button>())
        {
            if (b.Content is not Rectangle { Fill: SolidColorBrush brush } || brush.Color != current?.Color)
                continue;

            b.Focus();
            return;
        }

        (ColorGrid.Children[0] as Button)?.Focus();
    }

    private void CustomColorOpened(object? sender, EventArgs e)
    {
        Brush? color = ColorTag switch
        {
            "P1B" => CommonUtils.Settings.MenuBackground,
            "P1F" => CommonUtils.Settings.MenuForeground,
            "P2B" => CommonUtils.Settings.ListBackground,
            "P2F" => CommonUtils.Settings.ListForeground,
            "P3B" => CommonUtils.Settings.AccentBackground,
            "P3F" => CommonUtils.Settings.AccentForeground,
            "P4B" => CommonUtils.Settings.SelectionBackground,
            "P4F" => CommonUtils.Settings.SelectionForeground,
            "PT" => (Brush?)TextTarget?.Selection.GetPropertyValue(TextElement.ForegroundProperty) ?? TextTarget?.Foreground,
            _ => Brushes.Transparent
        };

        ViewModel.CustomColor = color ?? Brushes.Transparent;
        ViewModel.CustomColorCode = BytesFromBrush(ViewModel.CustomColor)[2..8];

        CustomColorBox.Focus();
        CustomColorBox.SelectAll();
    }

    private void CustomPopupKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                Save(sender, e);
                e.Handled = true;
                break;
            case Key.Escape:
                Cancel(sender, e);
                e.Handled = true;
                break;
        }
    }

    internal void Init()
    {
        InitBrushes();
        InitColorGrid();
    }

    private void InitBrushes()
    {
        AvailableBrushes.Clear();

        foreach (var property in typeof(Brushes)?.GetProperties() ?? [])
        {
            if (property.GetMethod?.Invoke(null, null) is not SolidColorBrush brush)
                continue;

            if (brush.Color.A < 0xFF)
                continue;

            SolidColorBrush brushCopy = new(brush.Color);
            brushCopy.SetValue(TagProperty, Uppercase().Replace(property.Name, new MatchEvaluator(match => " " + match.Value)).Trim());
            AvailableBrushes.Add(brushCopy);
        }

        static (double H, double S, double V) GetHSV(SolidColorBrush b)
        {
            double r = b.Color.R / 255.0;
            double g = b.Color.G / 255.0;
            double bl = b.Color.B / 255.0;

            double max = Math.Max(r, Math.Max(g, bl));
            double min = Math.Min(r, Math.Min(g, bl));
            double delta = max - min;

            double h = 0.0;
            if (delta > 0)
            {
                if (max == r) h = 60.0 * (((g - bl) / delta) % 6.0);
                else if (max == g) h = 60.0 * (((bl - r) / delta) + 2.0);
                else h = 60.0 * (((r - g) / delta) + 4.0);
                if (h < 0) h += 360.0;
            }

            double s = max == 0 ? 0 : delta / max;
            return (h, s, max);
        }

        AvailableBrushes = [.. AvailableBrushes
            .Select(b => new { Brush = b, Hsv = GetHSV(b), Lum = GetRelativeLuminance(b.Color) })
            .OrderBy(x => x.Hsv.S < 0.05 ? 0 : 1)
            .ThenBy(x => x.Hsv.S < 0.05 ? 0 : (int)(((x.Hsv.H + 15.0) % 360.0) / 30.0))
            .ThenBy(x => x.Lum)
            .Select(x => x.Brush)];

        return;
    }

    private void InitColorGrid()
    {
        var column = 0;
        var row = 1;

        ColorGrid.Children.Clear();
        ColorGrid.ColumnDefinitions.Clear();
        ColorGrid.RowDefinitions.Clear();

        for (int i = 0; i < AvailableBrushes.Count; i++)
        {
            var brush = AvailableBrushes[i];

            Rectangle colorRect = new()
            {
                Fill = brush,
                Margin = new(-1),
                Stretch = Stretch.UniformToFill,
                ToolTip = brush.GetValue(TagProperty) as string
            };

            colorRect.SetValue(ToolTipService.InitialShowDelayProperty, 250);

            Button option = new()
            {
                Content = colorRect,
                Height = 28,
                Margin = new(0),
                MinHeight = 0,
                MinWidth = 0,
                Padding = new Thickness(4),
                Width = 28
            };

            option.Click += (sender, _) =>
            {
                var button = (Button)sender;
                LastColorSelection = ((Rectangle)button.Content).Fill;
                ColorChanged(ColorTag, LastColorSelection, TextTarget);
            };

            AutomationProperties.SetName(option, brush.GetValue(TagProperty) as string ?? "Color");
            ColorGrid.Children.Add(option);

            Grid.SetColumn(option, column);
            Grid.SetRow(option, row);

            column++;
            if (column >= 10)
            {
                column = 0;
                row++;
            }
        }

        for (int i = 0; i < 10; i++)
            ColorGrid.ColumnDefinitions.Add(new() { Width = new(1.0, GridUnitType.Star) });

        for (int i = 0; i < row; i++)
            ColorGrid.RowDefinitions.Add(new() { Height = new(1.0, GridUnitType.Star) });

        Rectangle rainbowRect = new()
        {
            Fill = new LinearGradientBrush([
                new(Colors.Red, 0.0),
                new(Colors.Orange, 0.2),
                new(Colors.Yellow, 0.4),
                new(Colors.Green, 0.6),
                new(Colors.Blue, 0.8),
                new(Colors.Violet, 1.0),
            ], new Point(0, 0), new Point(1, 1)),
            Margin = new(-1),
            Stretch = Stretch.UniformToFill,
            ToolTip = Strings.Label_CustomColor
        };

        Rectangle clearRect = new()
        {
            Fill = new LinearGradientBrush([
                new(Colors.White, 0.0),
                new(Colors.White, 0.425),
                new(Colors.Red, 0.5),
                new(Colors.White, 0.575),
                new(Colors.White, 1.0)
            ], new(0, 0), new(1, 1)),
            Margin = new(-1),
            Stretch = Stretch.UniformToFill,
            ToolTip = Strings.Label_DefaultColor
        };

        Button customOption = new()
        {
            Content = rainbowRect,
            Height = 28,
            Margin = new(0),
            MinHeight = 0,
            MinWidth = 0,
            Padding = new Thickness(4),
            Width = 28
        };

        Button clearOption = new()
        {
            Content = clearRect,
            Height = 28,
            Margin = new(0),
            MinHeight = 0,
            MinWidth = 0,
            Padding = new Thickness(4),
            Width = 28
        };

        customOption.Click += (_, _) =>
        {
            ViewModel.IsColorGridOpen = false;
            ViewModel.IsCustomSelectionOpen = true;
        };

        clearOption.Click += (_, _) =>
        {
            LastColorSelection = null;
            ColorChanged(ColorTag, null, TextTarget);
        };

        AutomationProperties.SetName(customOption, Strings.Label_CustomColor);
        AutomationProperties.SetName(clearOption, Strings.Label_DefaultColor);

        ColorGrid.Children.Add(customOption);
        ColorGrid.Children.Add(clearOption);

        Grid.SetColumn(customOption, 1);
    }

    private void NewCustomColor(object? sender, TextChangedEventArgs e)
    {
        if (sender is not TextBox box)
            return;

        ViewModel.CustomColorCode = box.Text.StartsWith('#') ? box.Text[1..] : box.Text;
        LastColorSelection = ViewModel.CustomColor;
    }

    internal void OpenFor(object? sender, string colorTag, RichTextBox? target)
    {
        if (sender is not UIElement placementTarget)
            return;

        ColorSelection.PlacementTarget = placementTarget;
        CustomColorSelection.PlacementTarget = placementTarget;
        ColorTag = colorTag;
        TextTarget = target;

        ColorSelection.IsOpen = true;
    }

    private void Save(object? sender, EventArgs e)
    {
        Cancel(sender, e);
        ColorChanged(ColorTag, LastColorSelection, TextTarget);
    }

    [GeneratedRegex(@"\p{Lu}")]
    private static partial Regex Uppercase();
}
