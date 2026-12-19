using System.Text;
using static SylverInk.Text.FlowDocumentUtils;

namespace SylverInk.Text;

internal sealed class PlaintextConverter : ITextConverter
{
    public string Convert(string text, TextFormat sourceFormat) => sourceFormat switch
    {
        TextFormat.Markdown => ToPlaintextFromOther(text, TextFormat.Markdown),
        TextFormat.Plaintext => text,
        TextFormat.Xaml => ToPlaintextFromOther(text, TextFormat.Xaml),
        _ => throw new NotSupportedException()
    };

    public FlowDocument Parse(string text)
    {
        FlowDocument document = new();
        TextPointer pointer = document.ContentStart;

        var lineSplit = text.ReplaceLineEndings().Split(Environment.NewLine) ?? [];
        for (int i = 0; i < lineSplit.Length; i++)
        {
            var line = lineSplit[i];
            if (string.IsNullOrEmpty(line))
                continue;

            pointer.InsertTextInRun(line);
            while (pointer.GetPointerContext(LogicalDirection.Forward) != TextPointerContext.ElementEnd)
                pointer = pointer.GetNextContextPosition(LogicalDirection.Forward);

            if (i >= lineSplit.Length - 1)
                continue;

            if (string.IsNullOrEmpty(lineSplit[i + 1]))
                pointer = pointer.InsertParagraphBreak();
            else
                pointer = pointer.InsertLineBreak();
        }

        RunUtils.MergeAdjacentRuns(document);

        return document;
    }

    public string Save(FlowDocument document)
    {
        if (document is null)
            return string.Empty;

        RunUtils.MergeAdjacentRuns(document);

        StringBuilder content = new();
        var pointer = document.ContentStart;

        while (pointer is not null)
            pointer = TranslatePointer(pointer, ref content);

        return content.ToString().Trim();
    }

    private string ToPlaintextFromOther(string text, TextFormat format) => Save(TextConverter.Parse(text, format));
}
