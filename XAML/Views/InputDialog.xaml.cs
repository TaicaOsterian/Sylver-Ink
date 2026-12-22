using System.Windows.Controls;
using System.Windows.Threading;

namespace SylverInk.XAML;

/// <summary>
/// Interaction logic for InputDialog.xaml
/// </summary>
public sealed partial class InputDialog : UserControl
{
    private DispatcherFrame? _dispatcherFrame;
    private Window? _owner;
    private bool? _result;

    public Window? Owner
    {
        get => _owner;
        set => _owner = value;
    }

    internal InputDialogViewModel ViewModel => (InputDialogViewModel)DataContext;

    internal InputDialog()
    {
        InitializeComponent();
        DataContext ??= new InputDialogViewModel();
    }

    internal void Close(bool? param)
    {
        _result = param;
        PART_Popup.IsOpen = false;
    }

    private void DialogTextBox_Loaded(object sender, EventArgs e)
    {
        if (sender is not TextBox box)
            return;

        ViewModel.RequestClose += Close;

        Dispatcher.Invoke(() =>
        {
            box.Focus();
            box.SelectAll();
        }, DispatcherPriority.Input);
    }

    private void Popup_Closed(object sender, EventArgs e)
    {
        _dispatcherFrame?.Continue = false;
    }

    internal bool? ShowDialog()
    {
        _dispatcherFrame = new DispatcherFrame();
        PART_Popup.DataContext = DataContext;

        void PreviewMouseDown(object? sender, EventArgs e)
        {
            foreach (Window window in Application.Current.Windows)
            {
                window.PreviewMouseDown -= PreviewMouseDown;
                window.IsEnabled = true;
            }

            PART_Popup.IsOpen = false;
        }

        if (Owner != null)
            PART_Popup.PlacementTarget = Owner;

        try
        {
            foreach (Window window in Application.Current.Windows)
            {
                window.IsEnabled = false;
                window.PreviewMouseDown += PreviewMouseDown;
            }

            PART_Popup.IsOpen = true;
            Dispatcher.PushFrame(_dispatcherFrame);
        }
        finally
        {
            PreviewMouseDown(this, EventArgs.Empty);
            Owner?.Activate();
        }

        return _result;
    }
}
