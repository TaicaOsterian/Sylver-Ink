using Microsoft.Win32;
using System.Globalization;
using System.Threading;

namespace SylverInk.XAML.Controls;

internal enum ImageOperation
{
    Expand,
    Rename,
}

internal class NoteEditorViewModel : PopoutViewModel, IDisposable
{
    private bool _autosaving;
    private TextPointer _caretPosition;
    private CancellationTokenSource _cts;
    private bool _disposed;
    private FlowDocument? _document;
    private bool _edited;
    private bool _finishedLoading;
    private bool _isDeconstructed;
    private bool _isEnabled = true;
    private string? _lastChange = string.Empty;
    private int _originalBlockCount;
    private string _originalPlaintext = string.Empty;
    private int _originalRevisionCount;
    private string _originalText = string.Empty;
    private NoteRecord _record;
    private string _searchCount = string.Empty;
    private bool _searchOpen;
    private string _searchText = string.Empty;

    public bool Autosaving
    {
        get => _autosaving;
        set
        {
            _autosaving = value;
            OnPropertyChanged();
        }
    }

    public TextPointer CaretPosition
    {
        get => _caretPosition;
        set
        {
            _caretPosition = value;
            OnPropertyChanged();
        }
    }

    public FlowDocument? Document
    {
        get => _document;
        set
        {
            if (!ReferenceEquals(_document, value))
                DisposeImages(_document);
            _document = value;
            OnPropertyChanged(null);
        }
    }

    public bool Edited
    {
        get => _edited;
        set
        {
            _edited = value;
            OnPropertyChanged();
        }
    }

    public bool FinishedLoading
    {
        get => _finishedLoading;
        set
        {
            _finishedLoading = value;
            OnPropertyChanged();
        }
    }

    public bool IsDeconstructed
    {
        get => _isDeconstructed;
        set
        {
            _isDeconstructed = value;
            OnPropertyChanged();
        }
    }

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            _isEnabled = value;
            OnPropertyChanged();
        }
    }

    public string? LastChange
    {
        get => _lastChange;
        set
        {
            _lastChange = value;
            OnPropertyChanged();
        }
    }

    public int OriginalBlockCount
    {
        get => _originalBlockCount;
        set
        {
            _originalBlockCount = value;
            OnPropertyChanged();
        }
    }

    public int OriginalRevisionCount
    {
        get => _originalRevisionCount;
        set
        {
            _originalRevisionCount = value;
            OnPropertyChanged();
        }
    }

    public string OriginalPlaintext
    {
        get => _originalPlaintext;
        set
        {
            _originalPlaintext = value;
            OnPropertyChanged();
        }
    }

    public string OriginalText
    {
        get => _originalText;
        set
        {
            _originalText = value;
            OnPropertyChanged();
        }
    }

    public NoteRecord Record
    {
        get => _record;
        set
        {
            _record = value;
            _document = value.GetDocument();
            OnPropertyChanged(null);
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

    public bool SearchOpen
    {
        get => _searchOpen;
        set
        {
            _searchOpen = value;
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
    public ICommand FindNextCommand { get; }
    public ICommand FindPreviousCommand { get; }
    public ICommand InsertImageCommand { get; }

    internal NoteEditorViewModel()
    {
        CloseSearchPopupCommand = new RelayCommand(CloseSearchPopup);
        FindNextCommand = new RelayCommand(FindNext);
        FindPreviousCommand = new RelayCommand(FindPrevious);
        InsertImageCommand = new RelayCommand(InsertImage);

        _cts = new();
        _record = new();
        _document = _record.GetDocument();
        _caretPosition = _document.ContentStart;
    }

    private async void Autosave()
    {
        if (!FinishedLoading || !Edited || Autosaving)
            return;

        if (Document is null)
            return;

        try
        {
            Autosaving = true;

            await Task.Delay(5000, _cts.Token);

            if (_cts.IsCancellationRequested)
                return;

            await Record.BeginAutosave(Document, _cts);
        }
        catch (TaskCanceledException)
        {
            return;
        }
        catch (ObjectDisposedException)
        {
            return;
        }
        catch (Exception e)
        {
            App.LogException(e);
        }
        finally
        {
            Autosaving = false;
        }
    }

    internal bool CalculateIsEdited()
    {
        if (Document?.Blocks.Count != OriginalBlockCount)
            return true;

        if (!new TextRange(Document.ContentStart, Document.ContentEnd).Text.Equals(OriginalPlaintext, StringComparison.Ordinal))
            return true;

        return !OriginalText.Equals(TextConverter.Save(Document, TextFormat.Xaml), StringComparison.Ordinal);
    }

    internal void CancelAutosave()
    {
        if (!FinishedLoading || !Autosaving)
            return;

        try
        {
            _cts.Cancel();
        }
        catch (Exception ex)
        {
            App.LogException(ex);
        }
        finally
        {
            _cts.Dispose();
            _cts = new CancellationTokenSource();
        }
    }

    internal bool CheckForImageOperation(ImageOperation operation)
    {
        if (Document?.Parent is not RichTextBox NoteBox)
            return false;

        if (NoteBox.Selection.IsEmpty)
            return false;

        var pointer = NoteBox.Selection.Start;
        while (pointer?.CompareTo(NoteBox.Selection.End) == -1)
        {
            if (pointer.GetAdjacentElement(LogicalDirection.Forward) is not InlineUIContainer uiContainer
                || uiContainer.Child is not ImageContainer imgContainer)
            {
                pointer = pointer.GetNextContextPosition(LogicalDirection.Forward);
                continue;
            }

            switch (operation)
            {
                case ImageOperation.Expand:
                    imgContainer.ExpandImage();
                    return true;
                case ImageOperation.Rename:
                    imgContainer.PromptForRename(NoteBox);
                    return true;
            }
        }

        return false;
    }

    private void CloseSearchPopup(object? param)
    {
        SearchOpen = false;
    }

    internal bool ConfirmExit()
    {
        if (!CommonUtils.Settings.PromptOnUnsaved)
        {
            EraseAutosave();
            SaveRecord();
            EventBus.Publish(new NotesChangedEvent(CurrentDatabase));
            return false;
        }

        switch (MessageBox.Show(Strings.ExitMessage_SaveWork, Strings.Title_Notification, MessageBoxButton.YesNoCancel, MessageBoxImage.Information))
        {
            case MessageBoxResult.Cancel:
                return true;
            case MessageBoxResult.Yes:
                SaveRecord();
                break;
            case MessageBoxResult.No:
                Edited = false;
                EraseAutosave();
                break;
        }

        EventBus.Publish(new NotesChangedEvent(CurrentDatabase));
        return false;
    }

    internal virtual void Construct()
    {
        if (FinishedLoading)
            return;

        Record.DB?.RemovePreviousNote(Record);

        if (Record.Locked)
        {
            LastChange = Strings.NoteLocked;
            IsEnabled = false;
        }
        else
        {
            LastChange = Record.FullDateChange;
            Record.DB?.Transmit(MessageType.RecordUnlock, Record.UUID.ToString());
        }

        Document = Record.GetDocument() ?? new();
        Document.Focus();

        if (CaretPosition?.IsInSameDocument(Document.ContentStart) is not true)
            CaretPosition = Document.ContentStart;

        OriginalBlockCount = Document.Blocks.Count;
        OriginalPlaintext = new TextRange(Document.ContentStart, Document.ContentEnd).Text;
        OriginalRevisionCount = Record.GetNumRevisions();
        OriginalText = TextConverter.Save(Document, TextFormat.Xaml);

        Edited = false;
        FinishedLoading = true;

        GC.Collect(2, GCCollectionMode.Optimized, blocking: false, compacting: true);
    }

    internal virtual void Deconstruct()
    {
        CancelAutosave();

        if (Document is null)
            return;

        SetDocumentCaret(Document, CaretPosition.DocumentStart.GetOffsetToPosition(CaretPosition));
    }

    protected virtual void Dispose(bool disposing)
    {
        if (_disposed || !disposing)
            return;

        _cts.Dispose();
        DisposeImages(Document);
        Document?.Blocks.Clear();
        _document = null;
        _disposed = true;
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected static void DisposeImages(FlowDocument? document)
    {
        if (document is null)
            return;

        ClearDocumentImageCache(document);

        foreach (var block in document.Blocks)
            DisposeImagesIn(block);
    }

    private static void DisposeImagesIn(Block block)
    {
        switch (block)
        {
            case Paragraph p:
                foreach (var inline in p.Inlines)
                    DisposeInline(inline);
                break;
            case List list:
                foreach (var item in list.ListItems)
                {
                    foreach (var b in item.Blocks)
                        DisposeImagesIn(b);
                }

                break;
            case Table table:
                foreach (var group in table.RowGroups)
                {
                    foreach (var row in group.Rows)
                    {
                        foreach (var cell in row.Cells)
                        {
                            foreach (var b in cell.Blocks)
                                DisposeImagesIn(b);
                        }
                    }
                }

                break;
            case Section section:
                foreach (var b in section.Blocks)
                    DisposeImagesIn(b);
                break;
            case BlockUIContainer buic when buic.Child is ImageContainer img:
                img.Dispose();
                break;
        }
    }

    private static void DisposeInline(Inline inline)
    {
        switch (inline)
        {
            case InlineUIContainer uic when uic.Child is ImageContainer img:
                img.Dispose();
                break;
            case Span span:
                foreach (var child in span.Inlines)
                    DisposeInline(child);
                break;
        }
    }

    protected void EraseAutosave()
    {
        CancelAutosave();
        Record?.EraseAutosave();
        EventBus.Publish(new NotesChangedEvent(CurrentDatabase));
    }

    protected static async Task Export(string fileName, FlowDocument document)
    {
        try
        {
            await using var stream = new FileStream(fileName, FileMode.Create, FileAccess.Write, FileShare.None);
            await using var writer = new StreamWriter(stream);

            TextFormat format = fileName switch
            {
                _ when fileName.EndsWith(".md", StringComparison.OrdinalIgnoreCase) => TextFormat.Markdown,
                _ when fileName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) => TextFormat.Plaintext,
                _ => TextFormat.Markdown,
            };

            await writer.WriteAsync(TextConverter.Save(document, format));
        }
        catch (Exception ex)
        {
            EventBus.Publish<NotificationRequestedEvent>(new(string.Format(CultureInfo.CurrentCulture, CacheMessageFailedToExportNote.Format, fileName)));
            App.LogException(ex);
            return;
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
        var count = FlowDocumentUtils.ScrollToText(Document, SearchText, direction: LogicalDirection.Backward);
        var countFormat = count == 0 ? "No" : $"{count:N0}";
        SearchCount = $"{countFormat} matches found.";
    }

    private void InsertImage(object? param)
    {
        var box = (RichTextBox?)Document?.Parent;
        if (box is null)
            return;

        var dialog = new OpenFileDialog()
        {
            CheckFileExists = true,
            Filter = Strings.FileFilter_Image,
            FilterIndex = 5,
            Multiselect = true,
            ValidateNames = true,
        };

        if (dialog.ShowDialog() is not true)
            return;

        foreach (var file in dialog.FileNames)
            RichTextBoxUtils.InsertImage(box, ImageContainer.Load(file));

        box.Focus();
    }

    internal void RequestUnlock(NoteRecord source)
    {
        if (!Record.Equals(source))
            return;

        LastChange = source.FullDateChange;
        IsEnabled = true;
    }

    internal string SaveRecord()
    {
        if (Record is null || Document is null)
            return string.Empty;

        EraseAutosave();
        RunUtils.MergeAdjacentRuns(Document);
        var newText = TextConverter.Save(Document, TextFormat.Xaml);
        Record?.DB?.CreateRevision(Record, newText);
        Edited = false;
        LastChange = Record?.FullDateChange;
        EventBus.Publish(new NotesChangedEvent(CurrentDatabase));

        return newText;
    }

    internal void ScrollTo(string? text) => FlowDocumentUtils.ScrollToText(Document, text);

    internal virtual void TextChanged()
    {
        if (!FinishedLoading)
            return;

        // This base class contains no save function, so it's up to an inheritor (e.g. NoteTab or StickyNote) to reset the Edited variable when needed.
        Edited = Edited || CalculateIsEdited();
        Autosave();
        EventBus.Publish(new NotesChangedEvent(CurrentDatabase));
    }
}
