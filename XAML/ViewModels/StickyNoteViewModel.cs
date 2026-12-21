using SylverInk.XAML.Controls;

namespace SylverInk.XAML.ViewModels;

internal sealed class StickyNoteViewModel : NoteEditorViewModel
{
    public ICommand ExportCommand { get; }
    public ICommand ViewCommand { get; }

    internal event EventHandler? ForceClose;

    internal StickyNoteViewModel() : base()
    {
        ExportCommand = new RelayCommand(Export);
        ViewCommand = new RelayCommand(View);
    }

    internal override void Construct()
    {
        base.Construct();

        RemoveRecordTab(Record);
    }

    internal override void Deconstruct()
    {
        base.Deconstruct();

        Record.DB?.PushPreviousNote(Record);

        if (Edited)
            SaveRecord();

        Record?.DB?.Transmit(MessageType.RecordUnlock, Record?.UUID.ToString() ?? string.Empty);
        OpenQueries.RemoveAll(query => query.ViewModel is NoteEditorViewModel vm && vm.Record.Equals(Record));
    }

    internal async void Export(object? param)
    {
        if (Document is null)
            return;

        var outFile = DialogNoteFileSelect(outgoing: true);
        if (string.IsNullOrWhiteSpace(outFile))
            return;

        await Export(outFile, Document);
    }

    private void View(object? param)
    {
        ForceClose?.Invoke(this, EventArgs.Empty);

        if (Record is null)
            return;

        if (Record.DB is null)
            return;

        SwitchDatabase(Record.DB);

        var tab = AddRecordTab(Record);

        tab.ViewModel.Document = Document;
        tab.ViewModel.CaretPosition = CaretPosition;
        tab.ViewModel.Edited = Edited;
    }
}
