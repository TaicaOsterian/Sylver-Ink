using Microsoft.Win32;
using System.Threading;

namespace SylverInk.XAML.Controls;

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

    public ICommand InsertImageCommand { get; }

    internal NoteEditorViewModel()
    {
        _cts = new();
        _record = new();
        _document = _record.GetDocument();
        _caretPosition = _document.ContentStart;

        InsertImageCommand = new RelayCommand(InsertImage);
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
            LastChange = Record.GetLastChange();
            Record.DB?.Transmit(MessageType.RecordUnlock, Record.UUID.ToString());
        }

        Document = Record.GetDocument() ?? new();
        Document.Focus();

        if (CaretPosition is null || !CaretPosition.IsInSameDocument(Document.ContentStart))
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
        Document = null;

        _disposed = true;
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected static void DisposeImages(DependencyObject? root)
    {
        if (root is null)
            return;

        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is ImageContainer img)
            {
                img.Dispose();
                continue;
            }

            DisposeImages(child);
        }
    }

    protected void EraseAutosave()
    {
        Record?.EraseAutosave();
        EventBus.Publish(new NotesChangedEvent(CurrentDatabase));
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

        if (!dialog.ShowDialog() is true)
            return;

        foreach (var file in dialog.FileNames)
            RichTextBoxUtils.InsertImage(box, ImageContainer.Load(file));

        box.Focus();
    }

    internal void RequestUnlock(NoteRecord source)
    {
        if (!Record.Equals(source))
            return;

        LastChange = source.GetLastChange();
        IsEnabled = true;
    }

    internal string SaveRecord()
    {
        if (Record is null || Document is null)
            return string.Empty;

        EraseAutosave();
        var newText = TextConverter.Save(Document, TextFormat.Xaml);
        Record?.DB?.CreateRevision(Record, newText);
        Edited = false;
        LastChange = Record?.GetLastChange();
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
