using SylverInk.XAML.Controls;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace SylverInk.XAMLUtils;

/// <summary>
/// Custom dependency property handlers for specific needs in regards to RichTextBox bindings.
/// </summary>
internal static class RichTextBoxUtils
{
    internal static readonly HashSet<string> ImageFileExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".bmp", ".gif", ".jpeg", ".jpg", ".png", ".tif", ".tiff",
    };
    private static bool _isRestoringImages;
    private static bool _refreshQueued;
    private static readonly ConditionalWeakTable<FlowDocument, Dictionary<string, string>> _undoImageCache = [];

    internal static readonly DependencyProperty AcceptFileDropProperty =
        DependencyProperty.RegisterAttached(
            "AcceptFileDrop",
            typeof(bool),
            typeof(RichTextBoxUtils),
            new PropertyMetadata(false, OnAcceptFileDropChanged));

    internal static readonly DependencyProperty AtomicBlocksProperty =
        DependencyProperty.RegisterAttached(
            "AtomicBlocks",
            typeof(IEnumerable<Block>),
            typeof(RichTextBoxUtils),
            new PropertyMetadata(null, OnAtomicBlocksChanged));

    internal static readonly DependencyProperty BoundCaretProperty =
        DependencyProperty.RegisterAttached(
            "BoundCaret",
            typeof(TextPointer),
            typeof(RichTextBoxUtils),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnBoundCaretChanged));

    internal static readonly DependencyProperty DocumentProperty =
        DependencyProperty.RegisterAttached(
            "Document",
            typeof(FlowDocument),
            typeof(RichTextBoxUtils),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnDocumentChanged));

    internal static readonly DependencyProperty DocumentCaretProperty =
        DependencyProperty.RegisterAttached(
            "DocumentCaret",
            typeof(int),
            typeof(RichTextBoxUtils),
            new PropertyMetadata(0, OnDocumentCaretChanged));

    internal static readonly DependencyProperty InsertionColorProperty =
        DependencyProperty.RegisterAttached(
            "InsertionColor",
            typeof(Brush),
            typeof(RichTextBoxUtils),
            new PropertyMetadata(null, OnInsertionColorChanged));

    internal static readonly DependencyProperty ObserveCaretProperty =
        DependencyProperty.RegisterAttached(
            "ObserveCaret",
            typeof(bool),
            typeof(RichTextBoxUtils),
            new PropertyMetadata(false, OnObserveCaretChanged));

    internal static bool ClearDocumentImageCache(FlowDocument? source)
    {
        if (source is null || !_undoImageCache.TryGetValue(source, out var cache))
            return false;

        cache.Clear();
        return true;
    }

    public static void ExecuteWithoutUndo(RichTextBox rtb, Action action)
    {
        if (GetUndoManager(rtb) is not object undoManager)
        {
            action();
            return;
        }

        PropertyInfo? isEnabledProp = undoManager.GetType().GetProperty(
            "IsEnabled",
            BindingFlags.Instance | BindingFlags.NonPublic);

        if (isEnabledProp is null)
        {
            action();
            return;
        }

        bool wasEnabled = isEnabledProp.GetValue(undoManager, null) is true;
        MethodInfo? setEnabled = isEnabledProp.GetSetMethod(true);

        if (!wasEnabled || setEnabled == null)
        {
            action();
            return;
        }

        FieldInfo? undoStackField = undoManager.GetType().GetField(
            "_undoStack",
            BindingFlags.Instance | BindingFlags.NonPublic);

        FieldInfo? redoStackField = undoManager.GetType().GetField(
            "_redoStack",
            BindingFlags.Instance | BindingFlags.NonPublic);

        // Pause undo recording without clearing the stack.
        setEnabled.Invoke(undoManager, [false]);

        // If IME support mode is active, IsEnabled may still report true.
        if ((bool?)isEnabledProp.GetValue(undoManager, null) is true)
        {
            setEnabled.Invoke(undoManager, [true]);
            return;
        }

        object? originalUndo = undoStackField?.GetValue(undoManager);
        object? originalRedo = redoStackField?.GetValue(undoManager);

        // Swap the field to an empty stack of the same runtime type.
        object emptyUndo = Activator.CreateInstance(originalUndo!.GetType(), nonPublic: true)!;
        object emptyRedo = Activator.CreateInstance(originalRedo!.GetType(), nonPublic: true)!;
        undoStackField?.SetValue(undoManager, emptyUndo);
        redoStackField?.SetValue(undoManager, emptyRedo);

        try
        {
            action();
        }
        finally
        {
            undoStackField?.SetValue(undoManager, originalUndo);
            redoStackField?.SetValue(undoManager, originalRedo);
            setEnabled.Invoke(undoManager, [true]);
        }
    }

    private static IEnumerable<InlineUIContainer> FindAllInlineUIContainers(FlowDocument document)
    {
        foreach (var block in document.Blocks)
        {
            foreach (var container in FindInBlock(block))
                yield return container;
        }
    }

    private static IEnumerable<InlineUIContainer> FindInBlock(Block block)
    {
        switch (block)
        {
            case Paragraph p:
                foreach (var inline in p.Inlines)
                {
                    foreach (var c in FindInInline(inline))
                        yield return c;
                }

                break;
            case List list:
                foreach (var item in list.ListItems)
                {
                    foreach (var b in item.Blocks)
                    {
                        foreach (var c in FindInBlock(b))
                            yield return c;
                    }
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
                            {
                                foreach (var c in FindInBlock(b))
                                    yield return c;
                            }
                        }
                    }
                }

                break;
            case Section section:
                foreach (var b in section.Blocks)
                {
                    foreach (var c in FindInBlock(b))
                        yield return c;
                }

                break;
        }
    }

    private static IEnumerable<InlineUIContainer> FindInInline(Inline inline)
    {
        switch (inline)
        {
            case InlineUIContainer uic:
                yield return uic;
                break;
            case Span span:
                foreach (var child in span.Inlines)
                {
                    foreach (var c in FindInInline(child))
                        yield return c;
                }

                break;
        }
    }

    internal static bool GetAcceptFileDrop(DependencyObject source) => (bool)source.GetValue(AcceptFileDropProperty);

    internal static IEnumerable<Block> GetAtomicBlocks(DependencyObject element) => (IEnumerable<Block>)element.GetValue(AtomicBlocksProperty);

    internal static TextPointer GetBoundCaret(DependencyObject source) => (TextPointer)source.GetValue(BoundCaretProperty);

    internal static FlowDocument GetDocument(DependencyObject source) => (FlowDocument)source.GetValue(DocumentProperty);

    internal static int GetDocumentCaret(DependencyObject source) => (int)source.GetValue(DocumentCaretProperty);

    private static Dictionary<string, string> GetDocumentImageCache(FlowDocument source) => _undoImageCache.GetOrCreateValue(source);

    internal static Brush GetInsertionColor(DependencyObject source) => (Brush)source.GetValue(InsertionColorProperty);

    internal static bool GetObserveCaret(DependencyObject source) => (bool)source.GetValue(ObserveCaretProperty);

    private static object? GetUndoManager(TextBoxBase textBox)
    {
        PropertyInfo? editorProp = typeof(TextBoxBase).GetProperty(
            "TextEditor",
            BindingFlags.Instance | BindingFlags.NonPublic);

        if (editorProp?.GetValue(textBox, null) is not object editor)
            return null;

        MethodInfo? getUndoManager = editor.GetType().GetMethod(
            "_GetUndoManager",
            BindingFlags.Instance | BindingFlags.NonPublic);

        return getUndoManager?.Invoke(editor, null);
    }

    private static bool HasImageFile(IDataObject data)
    {
        if (data.GetData(DataFormats.FileDrop) is not string[] files)
            return false;

        return files.Any(f => ImageFileExtensions.Contains(Path.GetExtension(f)));
    }

    internal static void InsertImage(RichTextBox rtb, ImageContainer img)
    {
        using (rtb.DeclareChangeBlock())
        {
            TextPointer insertionPos = rtb.Selection.Start;

            if (!rtb.Selection.IsEmpty)
                rtb.Selection.Text = string.Empty;

            InlineUIContainer container = new(img, insertionPos);
            RegisterInlineImage(rtb.Document, container, img);
            rtb.CaretPosition = container.ElementEnd;
        }
    }

    private static void OnAcceptFileDropChanged(DependencyObject source, DependencyPropertyChangedEventArgs e)
    {
        if (source is not RichTextBox rtb)
            return;

        if ((bool)e.NewValue)
        {
            rtb.PreviewDragOver += RichTextBox_PreviewDragOver;
            rtb.PreviewDrop += RichTextBox_PreviewDrop;
        }
        else
        {
            rtb.PreviewDragOver -= RichTextBox_PreviewDragOver;
            rtb.PreviewDrop -= RichTextBox_PreviewDrop;
        }
    }

    private static void OnAtomicBlocksChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not RichTextBox rtb || e.NewValue is not IEnumerable<Block> blocks)
            return;

        using (rtb.DeclareChangeBlock())
        {
            rtb.Document.Blocks.Clear();
            rtb.Document.Blocks.AddRange(blocks);
        }
    }

    private static void OnBoundCaretChanged(DependencyObject source, DependencyPropertyChangedEventArgs e)
    {
        if (source is not RichTextBox rtb || e.NewValue is not TextPointer newCaret)
            return;

        // If there is a live selection, do not clear it by reassigning the caret.
        if (!rtb.Selection.IsEmpty)
            return;

        if (!newCaret.IsInSameDocument(rtb.Document.ContentStart) || rtb.CaretPosition == newCaret)
            return;

        rtb.Dispatcher.BeginInvoke(new Action(() =>
        {
            try
            {
                rtb.CaretPosition = newCaret;
                if (newCaret.Parent is Run run && !RunUtils.BrushesEqual(run.Foreground, GetInsertionColor(rtb)))
                    SetInsertionColor(rtb, run.Foreground);
            }
            catch //(Exception e)
            {
                // Rarely, confusion can occur if the user clicks in the box the very moment it opens.
                //App.LogException(e);
            }
        }), DispatcherPriority.Background);
    }

    private static void OnDocumentChanged(DependencyObject source, DependencyPropertyChangedEventArgs e)
    {
        if (source is not RichTextBox rtb || e.NewValue is not FlowDocument document)
            return;

        if (document.Parent is not null || ReferenceEquals(rtb.Document, document))
            return;

        rtb.Document = document;

        foreach (var ic in FindAllInlineUIContainers(rtb.Document))
        {
            if (ic.Child is not ImageContainer img)
                continue;

            RegisterInlineImage(rtb.Document, ic, img);
        }
    }

    private static void OnDocumentCaretChanged(DependencyObject source, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not int position)
            return;

        var rtb = source as RichTextBox;

        if (source is FlowDocument document)
            rtb = document.Parent as RichTextBox;

        if (rtb is null)
            return;

        source.Dispatcher.BeginInvoke(new Action(() =>
        {
            var brush = (Brush?)rtb.Selection.End.Parent.GetValue(TextElement.ForegroundProperty);
            if (brush == rtb.Foreground)
                brush = null; // rtb.Foreground will always equal the global ListForeground property. This assignment prevents individual runs from keeping a set color when the global property changes.

            FlowDocumentUtils.ScrollToPosition(rtb.Document, position);
            SetDocumentCaret(rtb.Document, 0);
            SetInsertionColor(rtb, brush);
        }), DispatcherPriority.Background);
    }

    private static void OnInsertionColorChanged(DependencyObject source, DependencyPropertyChangedEventArgs e)
    {
        if (source is not RichTextBox || e.NewValue is not Brush)
            return;
    }

    private static void OnObserveCaretChanged(DependencyObject source, DependencyPropertyChangedEventArgs e)
    {
        if (source is not RichTextBox rtb)
            return;

        if ((bool)e.NewValue)
        {
            rtb.SelectionChanged += RichTextBox_SelectionChanged;
            rtb.PreviewTextInput += RichTextBox_PreviewTextInput;
            rtb.TextChanged += RichTextBox_TextChanged;
            CommandManager.RequerySuggested += OnRequerySuggested;
        }
        else
        {
            rtb.SelectionChanged -= RichTextBox_SelectionChanged;
            rtb.PreviewTextInput -= RichTextBox_PreviewTextInput;
            rtb.TextChanged -= RichTextBox_TextChanged;
            CommandManager.RequerySuggested -= OnRequerySuggested;
        }
    }

    private static void OnRequerySuggested(object? sender, EventArgs e)
    {
        if (_refreshQueued)
            return;

        if (sender is not RichTextBox rtb)
            return;

        _refreshQueued = true;

        Application.Current.Dispatcher.BeginInvoke(new Action(() =>
        {
            RefreshToolbarStates(rtb);
            _refreshQueued = false;
        }), DispatcherPriority.Background); // This could be concurrent, but the background priority reduces resource frontloading.
    }

    /// <summary>
    /// Update each of the editing toolbar buttons to be checked or unchecked depending on the state of the selected text.
    /// </summary>
    private static void RefreshToolbarStates(RichTextBox rtb)
    {
        var window = Window.GetWindow(rtb);
        if (window is null)
            return;

        var selection = rtb.Selection;
        object weight = selection.GetPropertyValue(TextElement.FontWeightProperty);
        object style = selection.GetPropertyValue(TextElement.FontStyleProperty);
        object decoration = selection.GetPropertyValue(Inline.TextDecorationsProperty);
        object alignment = selection.GetPropertyValue(Block.TextAlignmentProperty);
        TextMarkerStyle markerStyle = TextMarkerStyle.None;

        DependencyObject? pointer = selection.Start.Parent;
        while (pointer != null && pointer != rtb)
        {
            if (pointer is List listElement)
            {
                markerStyle = listElement.MarkerStyle;
                break;
            }

            pointer = LogicalTreeHelper.GetParent(pointer) ?? (pointer as FrameworkElement)?.Parent;
        }

        foreach (var button in FindVisualChildren<ToggleButton>(window))
        {
            if (button.CommandTarget != rtb)
                continue;

            ICommand cmd = button.Command;

            button.IsChecked = cmd switch
            {
                _ when cmd == EditingCommands.AlignCenter => alignment != DependencyProperty.UnsetValue && (TextAlignment)alignment == TextAlignment.Center,
                _ when cmd == EditingCommands.AlignJustify => alignment != DependencyProperty.UnsetValue && (TextAlignment)alignment == TextAlignment.Justify,
                _ when cmd == EditingCommands.AlignLeft => alignment != DependencyProperty.UnsetValue && (TextAlignment)alignment == TextAlignment.Left,
                _ when cmd == EditingCommands.AlignRight => alignment != DependencyProperty.UnsetValue && (TextAlignment)alignment == TextAlignment.Right,
                _ when cmd == EditingCommands.ToggleBold => weight != DependencyProperty.UnsetValue && (FontWeight)weight == FontWeights.Bold,
                _ when cmd == EditingCommands.ToggleBullets => alignment != DependencyProperty.UnsetValue && markerStyle is TextMarkerStyle.Box or TextMarkerStyle.Circle or TextMarkerStyle.Disc or TextMarkerStyle.Square,
                _ when cmd == EditingCommands.ToggleItalic => style != DependencyProperty.UnsetValue && (FontStyle)style == FontStyles.Italic,
                _ when cmd == EditingCommands.ToggleNumbering => alignment != DependencyProperty.UnsetValue && markerStyle is TextMarkerStyle.Decimal or TextMarkerStyle.LowerLatin or TextMarkerStyle.LowerRoman or TextMarkerStyle.UpperLatin or TextMarkerStyle.UpperRoman,
                _ when cmd == EditingCommands.ToggleUnderline => decoration != DependencyProperty.UnsetValue && decoration == TextDecorations.Underline,
                _ => false
            };
        }
    }

    private static void RegisterInlineImage(FlowDocument doc, InlineUIContainer container, ImageContainer img)
    {
        if (container.Tag is not string id || string.IsNullOrEmpty(id))
        {
            id = Guid.NewGuid().ToString("N");
            container.Tag = id;
        }

        GetDocumentImageCache(doc)[id] = img.Payload;
    }

    private static void RichTextBox_PreviewDragOver(object sender, DragEventArgs e)
    {
        if (sender is not RichTextBox rtb)
            return;

        if (!HasImageFile(e.Data))
            return;

        var pt = e.GetPosition(rtb);
        if (rtb.GetPositionFromPoint(pt, true) is TextPointer dropPos)
            rtb.CaretPosition = dropPos;

        e.Effects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private static void RichTextBox_PreviewDrop(object sender, DragEventArgs e)
    {
        if (sender is not RichTextBox rtb)
            return;

        if (!HasImageFile(e.Data))
            return;

        string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);

        foreach (var file in files)
        {
            if (!ImageFileExtensions.Contains(Path.GetExtension(file)))
                continue;

            try
            {
                InsertImage(rtb, ImageContainer.Load(file));
            }
            catch (Exception ex)
            {
                App.LogException(ex);
            }
        }

        e.Handled = true;
        rtb.Focus();
    }

    internal static void RichTextBox_PreviewKeyDown(object? sender, KeyEventArgs e, NoteEditorViewModel vm, ColorPicker? picker = null)
    {
        if (sender is not RichTextBox rtb)
            return;

        if (picker?.ViewModel.IsColorGridOpen is true
            || picker?.ViewModel.IsCustomSelectionOpen is true
            || vm.SearchOpen)
        {
            return;
        }

        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0)
            return;

        switch (e.Key)
        {
            case Key.C when (Keyboard.Modifiers & ModifierKeys.Shift) != 0:
                picker?.OpenFor(rtb, "PT", rtb);
                e.Handled = true;
                break;
            case Key.E when Keyboard.Modifiers == ModifierKeys.Control:
                EditingCommands.AlignCenter.Execute(null, rtb);
                e.Handled = true;
                break;
            case Key.F when Keyboard.Modifiers == ModifierKeys.Control:
                vm.SearchOpen = true;
                e.Handled = true;
                break;
            case Key.I when (Keyboard.Modifiers & ModifierKeys.Shift) != 0:
                vm.InsertImageCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.J when Keyboard.Modifiers == ModifierKeys.Control:
                EditingCommands.AlignJustify.Execute(null, rtb);
                e.Handled = true;
                break;
            case Key.L when Keyboard.Modifiers == ModifierKeys.Control:
                EditingCommands.AlignLeft.Execute(null, rtb);
                e.Handled = true;
                break;
            case Key.O when (Keyboard.Modifiers & ModifierKeys.Shift) != 0:
                EditingCommands.ToggleNumbering.Execute(null, rtb);
                e.Handled = true;
                break;
            case Key.R when (Keyboard.Modifiers & ModifierKeys.Shift) != 0:
                if (!vm.CheckForImageOperation(ImageOperation.Rename))
                    break;

                e.Handled = true;
                break;
            case Key.R when Keyboard.Modifiers == ModifierKeys.Control:
                EditingCommands.AlignRight.Execute(null, rtb);
                e.Handled = true;
                break;
            case Key.S when Keyboard.Modifiers == ModifierKeys.Control:
                if (vm is NoteTabViewModel tabVm)
                    tabVm.SaveCommand.Execute(null);
                else
                    vm.SaveRecord();
                e.Handled = true;
                break;
            case Key.U when (Keyboard.Modifiers & ModifierKeys.Shift) != 0:
                EditingCommands.ToggleBullets.Execute(null, rtb);
                e.Handled = true;
                break;
            case Key.Enter when Keyboard.Modifiers == ModifierKeys.Control:
                if (!vm.CheckForImageOperation(ImageOperation.Expand))
                    break;

                e.Handled = true;
                break;
            case Key.OemPeriod when Keyboard.Modifiers == ModifierKeys.Control:
                EditingCommands.IncreaseFontSize.Execute(null, rtb);
                e.Handled = true;
                break;
            case Key.OemComma when Keyboard.Modifiers == ModifierKeys.Control:
                EditingCommands.DecreaseFontSize.Execute(null, rtb);
                e.Handled = true;
                break;
        }
    }

    private static void RichTextBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (sender is not RichTextBox rtb || !rtb.Selection.IsEmpty || rtb.IsReadOnly)
            return;

        if (string.IsNullOrEmpty(e.Text) || e.Text.IndexOfAny(['\r', '\n']) >= 0)
            return;

        var brush = GetInsertionColor(rtb) ?? Settings.ListForeground;

        if (rtb.CaretPosition.Parent is not Run run)
            return;

        if (RunUtils.BrushesEqual(run.Foreground, brush))
        {
            if (brush is not null)
                rtb.Selection.ApplyPropertyValue(TextElement.ForegroundProperty, brush);
            return;
        }

        var previousCaret = rtb.CaretPosition.GetInsertionPosition(LogicalDirection.Backward);
        if (previousCaret?.Parent is Run previousRun && RunUtils.BrushesEqual(previousRun.Foreground, brush))
        {
            rtb.CaretPosition = previousCaret;
            if (brush is not null)
                rtb.Selection.ApplyPropertyValue(TextElement.ForegroundProperty, brush);
            return;
        }

        var nextCaret = rtb.CaretPosition.GetInsertionPosition(LogicalDirection.Forward);
        if (nextCaret is null || nextCaret.Paragraph is null || (nextCaret.Parent is Run nextRun && RunUtils.BrushesEqual(nextRun.Foreground, brush)))
            return;

        using (rtb.DeclareChangeBlock())
        {
            var newRun = new Run(e.Text, nextCaret);
            if (brush is not null)
                newRun.Foreground = brush;

            rtb.CaretPosition = newRun.ContentEnd;
        }

        e.Handled = true;
    }

    private static void RichTextBox_SelectionChanged(object sender, RoutedEventArgs e)
    {
        if (sender is not RichTextBox rtb)
            return;

        if (GetBoundCaret(rtb) == rtb.CaretPosition)
            return;

        SetBoundCaret(rtb, rtb.CaretPosition);
        RefreshToolbarStates(rtb);
    }

    private static void RichTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isRestoringImages || sender is not RichTextBox rtb || rtb.Document is null)
            return;

        if (e.UndoAction is not (UndoAction.Undo or UndoAction.Redo))
            return;

        if (!_undoImageCache.TryGetValue(rtb.Document, out var cache) || cache.Count == 0)
            return;

        bool restoredAny = false;
        List<InlineUIContainer> snapshot = [];

        foreach (var container in FindAllInlineUIContainers(rtb.Document))
        {
            if (container.Child is not null && container.Child is not Grid)
                continue;

            snapshot.Add(container);
        }

        _isRestoringImages = true;
        try
        {
            foreach (var container in snapshot)
            {
                if (container.Tag is not string id || !cache.TryGetValue(id, out var payload))
                    continue;

                ExecuteWithoutUndo(rtb, () => container.Child = ImageContainer.FromBase64(payload));

                restoredAny = true;
            }
        }
        finally
        {
            _isRestoringImages = false;
        }

        // Rehydrating container.Child mutates the document outside the undo stack, which could clear the redo stack if not suppressed.
        if (restoredAny)
            rtb.InvalidateVisual();
    }

    internal static void SetAcceptFileDrop(DependencyObject source, bool value) => source.SetValue(AcceptFileDropProperty, value);

    internal static void SetAtomicBlocks(DependencyObject element, IEnumerable<Block> value) => element.SetValue(AtomicBlocksProperty, value);

    internal static void SetBoundCaret(DependencyObject source, TextPointer value) => source.SetValue(BoundCaretProperty, value);

    internal static void SetDocument(DependencyObject source, FlowDocument value) => source.SetValue(DocumentProperty, value);

    internal static void SetDocumentCaret(DependencyObject source, int value) => source.SetValue(DocumentCaretProperty, value);

    internal static void SetInsertionColor(DependencyObject source, Brush? value) => source.SetValue(InsertionColorProperty, value);

    internal static void SetObserveCaret(DependencyObject source, bool value) => source.SetValue(ObserveCaretProperty, value);
}
