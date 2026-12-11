using System.ComponentModel;

namespace SylverInk.XAML;

/// <summary>
/// Interaction logic for Settings.xaml
/// </summary>
public sealed partial class Settings : Window
{
    internal SettingsViewModel ViewModel => (SettingsViewModel)DataContext;

    internal Settings()
    {
        DataContext = new SettingsViewModel();
        ViewModel.RequestClose += (_, _) => Close();
        InitializeComponent();
    }

    private void ColorPopup(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string tag)
            return;

        SettingsColorPicker.OpenFor(button, tag, null);
    }

    private void Drag(object? sender, MouseButtonEventArgs e) => DragMove();

    private void Settings_Loaded(object? sender, RoutedEventArgs e)
    {
        SettingsColorPicker.Init();

        if (RibbonBox.SelectedItem is null)
        {
            foreach (ComboBoxItem item in RibbonBox.Items)
            {
                if (item.Tag.Equals(RibbonTabContent.ToString()))
                    RibbonBox.SelectedItem = item;
            }
        }

        if (SortBox.SelectedItem is null)
        {
            foreach (ComboBoxItem item in SortBox.Items)
            {
                if (item.Tag.Equals(RecentEntriesSortMode.ToString()))
                    SortBox.SelectedItem = item;
            }
        }

        RibbonBox.Focus();
    }

    private void SortRibbonChanged(object? sender, SelectionChangedEventArgs e)
    {
        var box = (ComboBox?)sender;
        var item = (ComboBoxItem?)box?.SelectedItem;

        var tag = new EnumConverter(typeof(SortType)).ConvertFromString((string?)item?.Tag ?? "ByChange") as SortType?;

        RecentEntriesSortMode = tag ?? SortType.ByChange;
        EventBus.Publish(new NotesChangedEvent(CurrentDatabase));
    }

    private void TabRibbonChanged(object? sender, SelectionChangedEventArgs e)
    {
        var box = (ComboBox?)sender;
        var item = (ComboBoxItem?)box?.SelectedItem;

        var tag = new EnumConverter(typeof(DisplayType)).ConvertFromString((string?)item?.Tag ?? "Content") as DisplayType?;
        RibbonTabContent = tag ?? DisplayType.Content;

        UpdateRibbonTabs();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                Close();
                e.Handled = true;
                break;
        }
    }
}
