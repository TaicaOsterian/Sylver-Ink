using static SylverInk.Interop.ClipboardUtils;

namespace SylverInk.XAML;

/// <summary>
/// Interaction logic for StickyNote.xaml
/// </summary>
public sealed partial class StickyNote : Popout
{
    internal override StickyNoteViewModel ViewModel => (StickyNoteViewModel)ViewModelProperty;

    internal StickyNote()
    {
        DataContext = new StickyNoteViewModel();
        Construct((StickyNoteViewModel)DataContext);
        ViewModel.RequestCloseSearchPopup += (_, _) => InternalSearchPopup.IsOpen = false;
        ViewModel.ForceClose += (_, _) => HandleClose(true);
        ViewModel.RequestClose += (_, _) => HandleClose();
        InitializeComponent();

        EventBus.Subscribe<RecordClosedOrDeletedEvent>(OnRecordDeleted);
    }

    internal void Construct()
    {
        ViewModel.Construct();
        TextColorPicker.Init();
        OpenQueries.Add(this);
        NoteBox.Focus();
    }

    private void DetectImageDoubleClick(object sender, RoutedEventArgs e) => ImageContainer.DetectImageDoubleClick(sender, e);

    private void HandleClose(bool force = false)
    {
        if (ViewModel.Edited && !force && ViewModel.ConfirmExit())
            return;

        ViewModel.Deconstruct();

        if (force)
            NoteBox.Document = new(); // This window has to decouple from the underlying document before that document can be assigned to another parent.
        else
            ViewModel.Dispose();

        OpenQueries.Remove(this);
        EventBus.Unsubscribe<RecordClosedOrDeletedEvent>(OnRecordDeleted);
        Close();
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

    private void OnRecordDeleted(RecordClosedOrDeletedEvent e) => RequestClose(e.Record);

    private void ResultBlock_TextChanged(object? sender, TextChangedEventArgs e)
    {
        ViewModel.TextChanged();

        var caret = GetDocumentCaret(NoteBox.Document);
        if (caret != 0)
            SetDocumentCaret(NoteBox, caret); // Raise the event and let it fully go through once the document's parent reference is set.
    }

    internal void RequestClose(NoteRecord? source = null)
    {
        if (source is not null && !ViewModel.Record.Equals(source))
            return;

        HandleClose(true);
    }

    internal bool RequestOpen(NoteRecord source)
    {
        if (!ViewModel.Record.Equals(source))
            return false;

        Activate();
        NoteBox.Focus();

        return true;
    }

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
    }

    private void StickyNote_PreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (NoteBox is null || e.Handled)
            return;

        if (TextColorPicker.ViewModel.IsColorGridOpen
            || TextColorPicker.ViewModel.IsCustomSelectionOpen
            || InternalSearchPopup.IsKeyboardFocusWithin)
            return;

        if (e.Key == Key.Escape)
        {
            RequestClose();
            e.Handled = true;
            return;
        }

        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0)
            return;

        switch (e.Key)
        {
            case Key.C when (Keyboard.Modifiers & ModifierKeys.Shift) != 0:
                SelectColor(NoteBox, e);
                e.Handled = true;
                break;
            case Key.E when (Keyboard.Modifiers & ModifierKeys.Alt) != 0:
                var outFile = DialogNoteFileSelect(outgoing: true);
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

    protected override void WindowLoaded(object? sender, RoutedEventArgs e)
    {
        base.WindowLoaded(sender, e);
    }
}
