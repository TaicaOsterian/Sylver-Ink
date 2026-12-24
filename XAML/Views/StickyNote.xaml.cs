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
        ViewModel.ForceClose += (_, _) => HandleClose(true);
        ViewModel.RequestClose += (_, _) => HandleClose();
        InitializeComponent();

        EventBus.Subscribe<RecordClosedOrDeletedEvent>(OnRecordDeleted);
    }

    internal void Construct()
    {
        ViewModel.Construct();
        TextColorPicker.Init();
        OpenNotes.Add(this);
        NoteBox.Focus();
    }

    private void HandleClose(bool force = false)
    {
        if (ViewModel.Edited && !force && ViewModel.ConfirmExit())
            return;

        ViewModel.Deconstruct();

        if (force)
            NoteBox.Document = new(); // This window has to decouple from the underlying document before that document can be assigned to another parent.
        else
        {
            ClearDocumentImageCache(NoteBox.Document);
            ViewModel.Dispose();
        }

        OpenNotes.Remove(this);
        EventBus.Unsubscribe<RecordClosedOrDeletedEvent>(OnRecordDeleted);
        Close();
    }

    private void OnRecordDeleted(RecordClosedOrDeletedEvent e) => RequestClose(e.Record);

    private void PreviewMouseLeftDown(object sender, MouseButtonEventArgs e) => ImageContainer.DetectImageDoubleClick(sender, e);

    private void ResultBlock_TextChanged(object? sender, System.Windows.Controls.TextChangedEventArgs e)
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

    private void StickyNote_PreviewKeyDown(object? sender, KeyEventArgs e) => RichTextBox_PreviewKeyDown(NoteBox, e, ViewModel, TextColorPicker);
}
