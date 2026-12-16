using Microsoft.Win32;
using System.Windows.Threading;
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
        ViewModel.RequestCloseSearchPopup += (_, _) => InternalSearchPopup.IsOpen = false;
        ViewModel.RequestRefresh += RefreshRequested;
        ViewModel.RequestUpdateInsertionColor += (_, _) => UpdateTextColorButton();
        InitializeComponent();
        CommandManager.AddExecutedHandler(NoteToolbar, OnToolbarCommandExecuted);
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

    private static string DialogNoteFileSelect(bool outgoing = false, int filterIndex = 1, string? defaultName = null)
    {
        FileDialog dialog = outgoing ? new SaveFileDialog()
        {
            FileName = defaultName ?? string.Empty,
            Filter = Strings.FileFilter_Note,
        } : new OpenFileDialog()
        {
            CheckFileExists = true,
            Filter = Strings.FileFilter_Note,
            InitialDirectory = DocumentsFolder,
        };

        dialog.FilterIndex = filterIndex;
        dialog.ValidateNames = true;

        return dialog.ShowDialog() is true ? dialog.FileName : string.Empty;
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
                InternalSearchPopup.IsOpen = false;
                e.Handled = true;
                break;
        }
    }

    private void NoteBox_SelectionChanged(object sender, RoutedEventArgs e) => UpdateTextColorButton();

    private void NoteBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ViewModel.TextChanged();

        var caret = GetDocumentCaret(NoteBox.Document);
        if (caret != 0)
            SetDocumentCaret(NoteBox, caret); // Raise the event and let it fully go through once the document's parent reference is set.

        UpdateTextColorButton();
    }

    private void NoteTab_Loaded(object sender, RoutedEventArgs e)
    {
        ViewModel.Construct();
        TextColorButton.Background = CommonUtils.Settings.ListForeground;
        TextColorPicker.Init();
        NoteBox.Focus();
    }

    private void NoteTab_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (NoteBox is null || e.Handled)
            return;

        if (TextColorPicker.ViewModel.IsColorGridOpen
            || TextColorPicker.ViewModel.IsCustomSelectionOpen
            || InternalSearchPopup.IsKeyboardFocusWithin)
            return;

        if (e.Key == Key.Escape)
        {
            if (NoteToolbar.IsKeyboardFocusWithin)
            {
                NoteBox.Focus();
                e.Handled = true;
                return;
            }

            ViewModel.ReturnCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0)
            return;

        switch (e.Key)
        {
            case Key.C when (Keyboard.Modifiers & ModifierKeys.Shift) != 0:
                SelectColor(TextColorButton, e);
                e.Handled = true;
                break;
            case Key.E when (Keyboard.Modifiers & ModifierKeys.Alt) != 0:
                var outFile = DialogNoteFileSelect(true);
                if (string.IsNullOrWhiteSpace(outFile))
                    break;

                ViewModel.Export(outFile);
                e.Handled = true;
                break;
            case Key.E when (Keyboard.Modifiers & ModifierKeys.Shift) != 0:
                EditingCommands.AlignCenter.Execute(null, NoteBox);
                e.Handled = true;
                break;
            case Key.F:
                InternalSearchPopup.IsOpen = true;
                ISPText.Focus();
                e.Handled = true;
                break;
            case Key.I when (Keyboard.Modifiers & ModifierKeys.Shift) != 0:
                ViewModel.InsertImageCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.J when (Keyboard.Modifiers & ModifierKeys.Shift) != 0:
                EditingCommands.AlignJustify.Execute(null, NoteBox);
                e.Handled = true;
                break;
            case Key.L when (Keyboard.Modifiers & ModifierKeys.Shift) != 0:
                EditingCommands.AlignLeft.Execute(null, NoteBox);
                e.Handled = true;
                break;
            case Key.O when (Keyboard.Modifiers & ModifierKeys.Shift) != 0:
                EditingCommands.ToggleNumbering.Execute(null, NoteBox);
                e.Handled = true;
                break;
            case Key.R when (Keyboard.Modifiers & ModifierKeys.Shift) != 0:
                EditingCommands.AlignRight.Execute(null, NoteBox);
                e.Handled = true;
                break;
            case Key.S:
                ViewModel.SaveRecord();
                ViewModel.CanSave = ViewModel.Edited;
                e.Handled = true;
                break;
            case Key.U when (Keyboard.Modifiers & ModifierKeys.Shift) != 0:
                EditingCommands.ToggleBullets.Execute(null, NoteBox);
                e.Handled = true;
                break;
            case Key.OemPeriod:
                EditingCommands.IncreaseFontSize.Execute(null, NoteBox);
                e.Handled = true;
                break;
            case Key.OemComma:
                EditingCommands.DecreaseFontSize.Execute(null, NoteBox);
                e.Handled = true;
                break;
        }
    }

    private void NoteToolbar_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) => NoteBox.Focus();

    private void NoteToolbar_PreviewKeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space)
        {
            NoteBox.Focus();
            e.Handled = true;
        }
    }

    private void OnToolbarCommandExecuted(object? sender, ExecutedRoutedEventArgs e)
    {
        if (InternalSearchPopup.IsOpen
            || TextColorPicker.ViewModel.IsColorGridOpen
            || TextColorPicker.ViewModel.IsCustomSelectionOpen)
            return;

        Dispatcher.BeginInvoke(() =>
        {
            if (!InternalSearchPopup.IsKeyboardFocusWithin)
                NoteBox.Focus();
        }, DispatcherPriority.Input);
    }

    private void Redo(object sender, ExecutedRoutedEventArgs e)
    {
        NoteBox.Redo();
        e.Handled = true;
    }

    private void RefreshRequested(object? sender, DocumentRefreshEventArgs e) => SetAtomicBlocks(NoteBox, e.NewBlocks);

    internal void RequestUnlock(NoteRecord record) => ViewModel.RequestUnlock(record);

    private void RichTextBox_Pasting(object? sender, DataObjectPastingEventArgs e) => HandlePaste(sender, e);

    private void SearchPopup_Closed(object sender, EventArgs e)
    {
        NoteBox.Focus();
    }

    private void SearchPopup_Opened(object? sender, EventArgs e)
    {
        ISPText.Focus();
        ISPText.SelectAll();
    }

    private void SelectColor(object? sender, RoutedEventArgs e)
    {
        if (sender is not UIElement element)
            return;

        TextColorPicker.OpenFor(element, "PT", NoteBox);
        //TextColorPicker.Focus();
    }

    private void Undo(object sender, ExecutedRoutedEventArgs e)
    {
        NoteBox.Undo();
        e.Handled = true;
    }

    private void UpdateTextColorButton()
    {
        var brush = NoteBox.Selection.IsEmpty ? ViewModel.InsertionColor : NoteBox.Selection.End.Parent.GetValue(TextElement.ForegroundProperty) as Brush;
        TextColorButton.Background = brush ?? CommonUtils.Settings.ListForeground;
    }
}
