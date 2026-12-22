using System.Windows.Controls;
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

    private void NoteTab_PreviewKeyDown(object sender, KeyEventArgs e) => RichTextBox_PreviewKeyDown(NoteBox, e, ViewModel, TextColorPicker);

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
        if (ViewModel.SearchOpen
            || TextColorPicker.ViewModel.IsColorGridOpen
            || TextColorPicker.ViewModel.IsCustomSelectionOpen)
            return;

        Dispatcher.BeginInvoke(() =>
        {
            if (!ViewModel.SearchOpen)
                NoteBox.Focus();
        }, DispatcherPriority.Input);
    }

    private void PreviewMouseLeftDown(object sender, MouseButtonEventArgs e) => ImageContainer.DetectImageDoubleClick(sender, e);

    private void Redo(object sender, ExecutedRoutedEventArgs e)
    {
        NoteBox.Redo();
        e.Handled = true;
    }

    private void RefreshRequested(object? sender, DocumentRefreshEventArgs e) => SetAtomicBlocks(NoteBox, e.NewBlocks);

    internal void RequestUnlock(NoteRecord record) => ViewModel.RequestUnlock(record);

    private void RichTextBox_Pasting(object? sender, DataObjectPastingEventArgs e) => HandlePaste(sender, e);

    private void SelectColor(object? sender, RoutedEventArgs e) => TextColorPicker.OpenFor(sender, "PT", NoteBox);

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
