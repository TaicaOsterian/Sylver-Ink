using System.Windows.Threading;

namespace SylverInk.XAML;

/// <summary>
/// Interaction logic for InputDialog.xaml
/// </summary>
public sealed partial class InputDialog : UserControl
{
    private DispatcherFrame? _dispatcherFrame;
    private Window? _owner;

    public Window? Owner
    {
        get => _owner;
        set => _owner = value;
    }

    internal InputDialogViewModel ViewModel => (InputDialogViewModel)DataContext;

    internal InputDialog()
    {
        InitializeComponent();
    }

    internal void Close()
    {
        PART_Popup.IsOpen = false;
    }

    private void DialogTextBox_Loaded(object sender, EventArgs e)
    {
        if (sender is not TextBox box)
            return;

        box.Focus();
        box.SelectAll();
    }

    private void Popup_Closed(object sender, EventArgs e)
    {
        _dispatcherFrame?.Continue = false;
        ViewModel.CancelCommand.Execute(false);
    }

    internal bool? ShowDialog()
    {
        bool? result = null;
        _dispatcherFrame = new DispatcherFrame();
        PART_Popup.DataContext = DataContext;

        void PreviewMouseDown(object? sender, EventArgs e)
        {
            _dispatcherFrame?.Continue = false;
            foreach (Window window in Application.Current.Windows)
            {
                window.PreviewMouseDown -= PreviewMouseDown;
                window.IsEnabled = true;
            }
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

            if (Owner != null)
                Owner.Activate();
        }

        return result;
    }
}
