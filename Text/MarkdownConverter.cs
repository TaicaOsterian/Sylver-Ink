namespace SylverInk.Text;

internal sealed class MarkdownConverter : ITextConverter
{
    public string Convert(string text, TextFormat sourceFormat) => sourceFormat switch
    {
        TextFormat.Markdown => text,
        TextFormat.Plaintext => ToMarkdownFromOther(text, TextFormat.Plaintext),
        TextFormat.Xaml => ToMarkdownFromOther(text, TextFormat.Xaml),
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

            // TODO
        }

        return document;
    }

    public string Save(FlowDocument document)
    {
        string content = string.Empty;

        if (document is null)
            return content;

        // TODO

        return content;
    }

    private string ToMarkdownFromOther(string text, TextFormat format) => Save(TextConverter.Parse(text, format));
}
