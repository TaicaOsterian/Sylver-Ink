using SylverInk.Mvvm;
using SylverInk.Mvvm.Events;
using static SylverInk.Interop.ClipboardUtils;

namespace SylverInk.XAML.Controls;

/// <summary>
/// Interaction logic for NoteTab.xaml
/// </summary>
public sealed partial class NoteTab : UserControl
{
    internal NoteTabViewModel ViewModel => (NoteTabViewModel)DataContext;

    internal NoteTab()
    {
        DataContext = new NoteTabViewModel();
        ViewModel.RequestRefresh += RefreshRequested;
        ViewModel.RequestCloseSearchPopup += (_, _) => InternalSearchPopup.IsOpen = false;
        InitializeComponent();
    }

    private void CanRedo(object sender, CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = NoteBox.CanRedo && ViewModel.IsLive;
        e.Handled = true;
    }

    private void CanUndo(object sender, CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = NoteBox.CanUndo && ViewModel.IsLive;
        e.Handled = true;
    }

    private void DetectImageDoubleClick(object sender, RoutedEventArgs e) => ImageContainer.DetectImageDoubleClick(sender, e);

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
                    break;
                }

                ViewModel.FindNextCommand.Execute(null);
                ISPText.Focus();
                break;
            case Key.Escape:
                InternalSearchPopup.IsOpen = false;
                break;
        }
    }

    private void NoteBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ViewModel.TextChanged();
        UpdateTextColorButton();

        var caret = GetDocumentCaret(NoteBox.Document);
        if (caret != 0)
            SetDocumentCaret(NoteBox, caret); // Raise the event and let it fully go through once the document's parent reference is set.
    }

    private void NoteBox_SelectionChanged(object sender, RoutedEventArgs e) => UpdateTextColorButton();

    private void NoteTab_KeyDown(object sender, KeyEventArgs e)
    {
        // Find
        if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            InternalSearchPopup.IsOpen = true;
            ISPText.Focus();

            e.Handled = true;
            return;
        }

        // Save
        if (e.Key == Key.S && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            ViewModel.SaveRecord();

            e.Handled = true;
            return;
        }
    }

    private void NoteTab_Loaded(object sender, RoutedEventArgs e)
    {
        ViewModel.Construct();

        TextColorButton.Background = CommonUtils.Settings.ListForeground;
        TextColorPicker.Init(NoteBox);
    }

    private void Redo(object sender, ExecutedRoutedEventArgs e)
    {
        NoteBox.Redo();
        e.Handled = true;
    }

    private void RefreshRequested(object? sender, DocumentRefreshEventArgs e) => SetAtomicBlocks(NoteBox, e.NewBlocks);

    internal void RequestUnlock(NoteRecord record) => ViewModel.RequestUnlock(record);

    private void RichTextBox_Pasting(object? sender, DataObjectPastingEventArgs e) => HandlePaste(sender, e);

    private void SelectColor(object? sender, RoutedEventArgs e)
    {
        TextColorPicker.ColorTag = "PT";
        TextColorPicker.ColorSelection.IsOpen = true;
    }

    private void Undo(object sender, ExecutedRoutedEventArgs e)
    {
        NoteBox.Undo();
        e.Handled = true;
    }

    private void UpdateTextColorButton()
    {
        var brush = NoteBox.Selection.End.Parent.GetValue(TextElement.ForegroundProperty) as Brush;
        TextColorButton.Background = brush ?? CommonUtils.Settings.ListForeground;
    }
}
