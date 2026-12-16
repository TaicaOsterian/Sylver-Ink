using System.Globalization;

namespace SylverInk.XAML.Controls;

internal sealed class NoteTabViewModel : NoteEditorViewModel
{
    private bool _canSave;
    private FlowDocument? _historicalDocument;
    private Brush? _insertionColor;
    private bool _isLive = true;
    private int _revisionIndex;
    private string _saveLabel = Strings.Word_Save!;
    private string _searchCount = string.Empty;
    private string _searchText = string.Empty;

    private int BackstepIndex => Record.GetNumRevisions() - RevisionIndex;
    private bool Saving;
    public Label TabHeader => Record.GetRibbonHeader();

    public bool CanSave
    {
        get => _canSave;
        set
        {
            _canSave = value;
            OnPropertyChanged();
        }
    }

    public FlowDocument? HistoricalDocument
    {
        get => _historicalDocument;
        set
        {
            _historicalDocument = value;
            OnPropertyChanged();
        }
    }

    public Brush? InsertionColor
    {
        get => _insertionColor;
        set
        {
            _insertionColor = value;
            OnPropertyChanged();
            RequestUpdateInsertionColor?.Invoke(null, EventArgs.Empty);
        }
    }

    public bool IsLive
    {
        get => _isLive;
        set
        {
            _isLive = value;
            OnPropertyChanged();
        }
    }

    public int RevisionIndex
    {
        get => _revisionIndex;
        set
        {
            _revisionIndex = value;
            OnPropertyChanged();
        }
    }

    public string SaveLabel
    {
        get => _saveLabel;
        set
        {
            _saveLabel = value;
            OnPropertyChanged();
        }
    }

    public string SearchCount
    {
        get => _searchCount;
        set
        {
            _searchCount = value;
            OnPropertyChanged();
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            _searchText = value;
            OnPropertyChanged();
        }
    }

    public ICommand CloseSearchPopupCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand FindNextCommand { get; }
    public ICommand FindPreviousCommand { get; }
    public ICommand NavigateNextCommand { get; }
    public ICommand NavigatePreviousCommand { get; }
    public ICommand ReturnCommand { get; }
    public ICommand SaveCommand { get; }

    internal event EventHandler? RequestCloseSearchPopup;
    internal event EventHandler<DocumentRefreshEventArgs>? RequestRefresh;
    internal event EventHandler? RequestUpdateInsertionColor;

    internal NoteTabViewModel() : base()
    {
        CloseSearchPopupCommand = new RelayCommand(_ => RequestCloseSearchPopup?.Invoke(this, EventArgs.Empty));
        DeleteCommand = new RelayCommand(Delete);
        FindNextCommand = new RelayCommand(FindNext);
        FindPreviousCommand = new RelayCommand(FindPrevious);
        NavigateNextCommand = new RelayCommand(NavigateNext, CanNavigateNext);
        NavigatePreviousCommand = new RelayCommand(NavigatePrevious, CanNavigatePrevious);
        ReturnCommand = new RelayCommand(Return);
        SaveCommand = new RelayCommand(BeginSave);

        _historicalDocument = new();

        EventBus.Subscribe<RecordClosedOrDeletedEvent>(OnRecordDeleted);
    }

    private void BeginSave(object? param)
    {
        Saving = true;
        EraseAutosave();

        if (RevisionIndex == 0)
        {
            EndSave();
            return;
        }

        if (HistoricalDocument is null)
            return;

        var blocks = new Block[HistoricalDocument.Blocks.Count];

        HistoricalDocument.Blocks.CopyTo(blocks, 0);
        ReleaseDocument();

        RequestRefresh?.Invoke(this, new(blocks));
    }

    private bool CanNavigateNext(object? param) => RevisionIndex > 0;

    private bool CanNavigatePrevious(object? param) => RevisionIndex < Record.GetNumRevisions();

    internal override void Construct()
    {
        if (FinishedLoading)
            return;

        base.Construct();

        IsEnabled = !Record.Locked;

        CanSave = false;
        Edited = false;
        LastChange = Record.Locked
            ? Strings.NoteLocked
            : Record.GetNumRevisions() == 0
                ? string.Format(CultureInfo.CurrentCulture, CacheNoteEntryCreated, Record.GetCreated())
                : string.Format(CultureInfo.CurrentCulture, CacheNoteEntryModified, Record.GetLastChange());

        EventBus.Publish(new NotesChangedEvent(Record.DB));
    }

    internal override void Deconstruct()
    {
        if (IsDeconstructed)
            return;

        base.Deconstruct();

        if (!Record.Locked)
            Record.DB?.Unlock(Record.UUID, true);

        IsDeconstructed = true;

        ReleaseDocument(true);
        RemoveRecordTab(Record);
        CurrentDatabase.PushPreviousNote(Record);
        EventBus.Publish(new NotesChangedEvent(Record.DB));
        EventBus.Unsubscribe<RecordClosedOrDeletedEvent>(OnRecordDeleted);
    }

    private void Delete(object? param)
    {
        if (Record.DB is null)
            return;

        if (MessageBox.Show(Strings.ConfirmDeleteNote, Strings.Title_Notification, MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.No)
            return;

        Deconstruct();
        var db = Record.DB;
        Concurrent(db.DeleteRecord, Record, true);
        ReleaseDocument(true);
        EventBus.Publish(new NotesChangedEvent(db));
    }

    internal void EndSave()
    {
        if (!Saving || Document is null)
            return;

        var newText = SaveRecord();

        CanSave = false;
        IsLive = true;
        OriginalBlockCount = Document.Blocks.Count;
        OriginalPlaintext = new TextRange(Document.ContentStart, Document.ContentEnd).Text;
        OriginalRevisionCount = Record.GetNumRevisions();
        OriginalText = newText;
        RevisionIndex = 0;
        SaveLabel = Strings.Word_Save!;
        Saving = false;

        EventBus.Publish(new NotesChangedEvent(Record.DB));
    }

    internal async void Export(string fileName)
    {
        if (Document is null || (!IsLive && HistoricalDocument is null))
            return;

        try
        {
            IsLive = false;

            using var stream = new FileStream(fileName, FileMode.Create, FileAccess.Write, FileShare.None);
            using var writer = new StreamWriter(stream);
            await writer.WriteAsync(TextConverter.Save(Document, TextFormat.Markdown));
        }
        catch (Exception ex)
        {
            EventBus.Publish<NotificationRequestedEvent>(new(string.Format(CultureInfo.CurrentCulture, CompositeCache.CacheMessageFailedToExportNote.Format, fileName)));
            App.LogException(ex);
            return;
        }
        finally
        {
            IsLive = true;
        }
    }

    private void FindNext(object? param)
    {
        var count = FlowDocumentUtils.ScrollToText(Document, SearchText);
        var countFormat = count == 0 ? "No" : $"{count:N0}";
        SearchCount = $"{countFormat} matches found.";
    }

    private void FindPrevious(object? param)
    {
        var count = FlowDocumentUtils.ScrollToText(Document, SearchText, LogicalDirection.Backward);
        var countFormat = count == 0 ? "No" : $"{count:N0}";
        SearchCount = $"{countFormat} matches found.";
    }

    private void NavigateNext(object? param)
    {
        do
        {
            RevisionIndex--;
        } while (RevisionIndex > 0 && Record.IsAutosaveRevision(RevisionIndex));

        string revisionTime = RevisionIndex == 0 ? Record.GetLastChange() : Record.GetRevisionTime();

        ReleaseDocument();

        if (RevisionIndex != 0)
            HistoricalDocument = Record.GetDocument(RevisionIndex);

        CanSave = RevisionIndex != 0 || CalculateIsEdited();
        IsLive = RevisionIndex == 0;
        LastChange = RevisionIndex != 0
            ? string.Format(CultureInfo.CurrentCulture, CacheNoteRevisionID, BackstepIndex, revisionTime)
            : string.Format(CultureInfo.CurrentCulture, CacheNoteEntryModified, revisionTime);
        SaveLabel = RevisionIndex != 0 ? Strings.Word_Restore! : Strings.Word_Save!;
    }

    private void NavigatePrevious(object? param)
    {
        do
        {
            RevisionIndex++;
        } while (RevisionIndex < Record.GetNumRevisions() && Record.IsAutosaveRevision(RevisionIndex));

        string revisionTime = RevisionIndex == Record.GetNumRevisions() ? Record.GetCreated() : Record.GetRevisionTime();

        ReleaseDocument();

        CanSave = true;
        HistoricalDocument = Record.GetDocument(RevisionIndex);
        IsLive = false;
        LastChange = BackstepIndex == 0
            ? string.Format(CultureInfo.CurrentCulture, CacheNoteEntryCreated, revisionTime)
            : string.Format(CultureInfo.CurrentCulture, CacheNoteRevisionID, BackstepIndex, revisionTime);
        SaveLabel = Strings.Word_Restore!;
    }

    private void OnRecordDeleted(RecordClosedOrDeletedEvent e)
    {
        if (!e.Record.Equals(Record))
            return;

        Deconstruct();
    }

    private void ReleaseDocument(bool disposing = false)
    {
        // Detach from visual tree and clear the source so the data isn't rooted.
        DisposeImages(HistoricalDocument);
        HistoricalDocument?.Blocks.Clear();
        HistoricalDocument = null;
        if (disposing)
            Dispose();
        GC.Collect(2, GCCollectionMode.Optimized, blocking: false, compacting: true);
        GC.WaitForPendingFinalizers();
    }

    internal void Return(object? param)
    {
        if (Edited && ConfirmExit())
            return;

        if (Record is null)
            return;

        Deconstruct();
        ReleaseDocument(true);
    }

    internal override void TextChanged()
    {
        if (!IsLive && !Saving)
            return;

        if (Saving)
            EndSave();

        base.TextChanged();

        CanSave = Edited;
    }
}
