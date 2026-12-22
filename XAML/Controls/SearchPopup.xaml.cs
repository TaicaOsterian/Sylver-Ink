using System.Windows.Controls.Primitives;

namespace SylverInk.XAML.Controls;

/// <summary>
/// Interaction logic for SearchPopup.xaml
/// </summary>
public sealed partial class SearchPopup : System.Windows.Controls.UserControl
{
    NoteEditorViewModel ViewModel => (NoteEditorViewModel)DataContext;

    public SearchPopup()
    {
        InitializeComponent();
    }

    private void ISPText_KeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                if ((Keyboard.Modifiers & ModifierKeys.Control) != 0
                    || (Keyboard.Modifiers & ModifierKeys.Shift) != 0) // Reverse search direction on either Ctrl+Enter or Shift+Enter
                {
                    ViewModel.FindPreviousCommand.Execute(null);
                    ISPText.Focus();
                    e.Handled = true;
                    break;
                }

                ViewModel.FindNextCommand.Execute(null);
                ISPText.Focus();
                e.Handled = true;
                break;
            case Key.Escape:
                ViewModel.SearchOpen = false;
                e.Handled = true;
                break;
        }
    }

    private void SearchPopup_Closed(object sender, EventArgs e)
    {
        if (ViewModel.Document?.Parent is RichTextBox box)
            box.Focus();
    }

    private void SearchPopup_Opened(object? sender, EventArgs e)
    {
        if (sender is not Popup popup)
            return;

        if (ViewModel.Document?.Parent is not RichTextBox box)
            return;

        popup.Placement = PlacementMode.Bottom;
        popup.PlacementTarget = box;
        ISPText.Focus();
        ISPText.SelectAll();
    }
}
