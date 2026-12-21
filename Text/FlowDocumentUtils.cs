using System.Globalization;
using System.Text;
using System.Windows.Automation;

namespace SylverInk.Text;

/// <summary>
/// Static functions serving operations on FlowDocument objects.
/// </summary>
internal static class FlowDocumentUtils
{
    private const int PreviewLength = 250;

    /// <summary>
    /// Moves a <seealso cref="TextPointer"/> a certain number of plaintext characters (as opposed to symbols) in a given direction.
    /// </summary>
    private static TextPointer? AdvancePointer(TextPointer start, int charCount, LogicalDirection direction)
    {
        TextPointer? current = start;
        int remaining = charCount;
        int sign = direction == LogicalDirection.Forward ? 1 : -1;

        while (current is not null && remaining > 0)
        {
            TextPointerContext context = current.GetPointerContext(direction);

            switch (context)
            {
                case TextPointerContext.Text:
                    string runText = current.GetTextInRun(direction);
                    if (runText.Length >= remaining)
                        return current.GetPositionAtOffset(remaining * sign);

                    remaining -= runText.Length;
                    current = current.GetNextContextPosition(direction);
                    break;
                case TextPointerContext.ElementEnd when direction == LogicalDirection.Forward:
                    if (current.GetAdjacentElement(LogicalDirection.Forward) is TableCell)
                        remaining -= 1;

                    current = current.GetNextContextPosition(direction);
                    break;
                case TextPointerContext.ElementStart when direction == LogicalDirection.Backward:
                    if (current.GetAdjacentElement(LogicalDirection.Backward) is TableCell)
                        remaining -= 1;

                    current = current.GetNextContextPosition(direction);
                    break;
                default:
                    current = current.GetNextContextPosition(direction);
                    break;
            }
        }

        return current;
    }

    /// <summary>
    /// Produces a plaintext translation of a <seealso cref="FlowDocument"/> truncated to a certain number of characters.
    /// </summary>
    internal static string FlowDocumentPreview(FlowDocument? document)
    {
        if (document is null)
            return string.Empty;

        StringBuilder content = new();
        var pointer = document.ContentStart;

        while (pointer is not null && document.ContentStart.GetOffsetToPosition(pointer) < PreviewLength)
            pointer = TranslatePointer(pointer, ref content);

        return content.ToString().Trim();
    }

    /// <summary>
    /// Advance a <seealso cref="RichTextBox"/>'s caret to a certain symbol position within its <seealso cref="FlowDocument"/>.
    /// </summary>
    internal static void ScrollToPosition(FlowDocument? document, int offset = 0, LogicalDirection direction = LogicalDirection.Forward)
    {
        if (document is null)
            return;

        if (document.Parent is not RichTextBox box)
            return;

        TextPointer pointer = direction == LogicalDirection.Forward
            ? document.ContentStart
            : document.ContentEnd;

        if (offset == 0)
        {
            box.CaretPosition = pointer;
            return;
        }

        pointer = pointer.GetPositionAtOffset(offset);
        if (pointer is null)
            return;

        box.Focus();
        box.CaretPosition = pointer;
    }

    /// <summary>
    /// Advance a <seealso cref="RichTextBox"/>'s caret to a certain position demarcated by a search string within its <seealso cref="FlowDocument"/>.
    /// </summary>
    internal static int ScrollToText(FlowDocument? document, string? text, LogicalDirection direction = LogicalDirection.Forward)
    {
        if (document is null || string.IsNullOrEmpty(text) || document.Parent is not RichTextBox box)
            return 0;

        var escaped = Regex.Escape(text);
        var fullRange = new TextRange(document.ContentStart, document.ContentEnd);
        var rangeText = fullRange.Text.ReplaceLineEndings(string.Empty);
        int findCount = Regex.Count(rangeText, escaped, RegexOptions.IgnoreCase);

        if (findCount == 0)
            return 0;

        box.CaretPosition ??= document.ContentStart;

        TextPointer sliceStart = direction == LogicalDirection.Forward ? box.CaretPosition : document.ContentStart;
        TextPointer sliceEnd = direction == LogicalDirection.Forward ? document.ContentEnd : box.CaretPosition;
        string plaintext = new TextRange(sliceStart, sliceEnd).Text.ReplaceLineEndings(string.Empty);

        if (direction == LogicalDirection.Backward && plaintext.EndsWith(text, StringComparison.InvariantCultureIgnoreCase))
            plaintext = plaintext[..^text.Length];

        int offset = direction == LogicalDirection.Forward
            ? plaintext.IndexOf(text, StringComparison.InvariantCultureIgnoreCase)
            : plaintext.LastIndexOf(text, StringComparison.InvariantCultureIgnoreCase);

        if (offset == -1)
        {
            sliceStart = document.ContentStart;
            plaintext = rangeText;

            offset = direction == LogicalDirection.Forward
                ? plaintext.IndexOf(text, StringComparison.InvariantCultureIgnoreCase)
                : plaintext.LastIndexOf(text, StringComparison.InvariantCultureIgnoreCase);

            if (offset == -1)
                return findCount;
        }

        TextPointer? matchStart = AdvancePointer(sliceStart, offset, LogicalDirection.Forward);
        if (matchStart is null)
            return findCount;

        TextPointer? matchEnd = AdvancePointer(matchStart, text.Length, LogicalDirection.Forward);
        if (matchEnd is null)
            return findCount;

        while (matchStart.CompareTo(matchEnd) < 0)
        {
            string match = new TextRange(matchStart, matchEnd).Text;
            if (match.Length == 0 || (match[0] != '\r' && match[0] != '\n'))
                break;

            TextPointer? next = matchStart.GetNextInsertionPosition(LogicalDirection.Forward);
            if (next is null || next.CompareTo(matchEnd) >= 0)
                break;

            matchStart = next;
        }

        box.CaretPosition = matchEnd;
        box.Selection.Select(matchStart, matchEnd);
        box.Focus();

        return findCount;
    }

    /// <summary>
    /// Moves a <seealso cref="TextPointer"/> to the next context position, while appending plaintext elements (if any exist) to an existing <seealso cref="StringBuilder"/>.
    /// </summary>
    internal static TextPointer? TranslatePointer(TextPointer textPointer, ref StringBuilder content)
    {
        DependencyObject? element;
        switch (textPointer.GetPointerContext(LogicalDirection.Forward))
        {
            case TextPointerContext.None:
                return null;
            case TextPointerContext.ElementStart:
                element = textPointer.GetAdjacentElement(LogicalDirection.Forward);

                switch (element)
                {
                    case LineBreak:
                        content.AppendLine();
                        break;
                    case Paragraph:
                        if (content.Length > 0)
                        {
                            content.AppendLine();
                            content.AppendLine();
                        }
                        break;
                }

                return textPointer.GetNextContextPosition(LogicalDirection.Forward);
            case TextPointerContext.EmbeddedElement:
                element = textPointer.GetAdjacentElement(LogicalDirection.Forward);

                switch (element)
                {
                    case InlineUIContainer ic when ic.Child is ImageContainer container:
                        if (AutomationProperties.GetName(container) is string imgName && !string.IsNullOrWhiteSpace(imgName))
                            imgName = $": {imgName}";
                        else
                            imgName = string.Empty;
                        content.Append(CultureInfo.CurrentCulture, $"(image{imgName})");
                        break;
                }
                return textPointer.GetNextContextPosition(LogicalDirection.Forward);
            case TextPointerContext.Text:
                var runText = textPointer.GetTextInRun(LogicalDirection.Forward);

                // Xaml escape sequences aren't handled by XamlReader.Parse, which is very frustrating.
                content.Append(runText.Replace("{}{", "{"));

                return textPointer.GetPositionAtOffset(textPointer.GetTextRunLength(LogicalDirection.Forward));
            default:
                return textPointer.GetNextContextPosition(LogicalDirection.Forward);
        }
    }
}
