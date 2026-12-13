namespace SylverInk.Text;

internal sealed class MarkdownConverter : ITextConverter
{
    private readonly List<string> ImageEmbeds = [];

    public string Convert(string text, TextFormat sourceFormat) => sourceFormat switch
    {
        TextFormat.Markdown => text,
        TextFormat.Plaintext => ToMarkdownFromOther(text, TextFormat.Plaintext),
        TextFormat.Xaml => ToMarkdownFromOther(text, TextFormat.Xaml),
        _ => throw new NotSupportedException()
    };

    public string GetRunConversion(Run run)
    {
        if (run.Tag is "base64")
        {
            ImageEmbeds.Add(run.Text);
            return $"![Image {ImageEmbeds.Count}][img{ImageEmbeds.Count - 1}]";
        }

        if (run.Parent is not Paragraph paragraph)
            return string.Empty;

        string result = string.Empty;
        int insertion = 0;

        var background = run.Background == paragraph.Background ? null : run.Background;
        var fontFamily = run.FontFamily == paragraph.FontFamily ? null : run.FontFamily;
        double fontSize = run.FontSize == paragraph.FontSize ? -1.0 : run.FontSize;
        FontStyle fontStyle = run.FontStyle == paragraph.FontStyle ? FontStyles.Normal : run.FontStyle;
        FontWeight fontWeight = run.FontWeight == paragraph.FontWeight ? FontWeights.Normal : run.FontWeight;
        var foreground = run.Foreground == paragraph.Foreground ? null : run.Foreground;

        var strikethrough = run.TextDecorations != null
            && run.TextDecorations.Any(td => td.Location == TextDecorationLocation.Strikethrough)
            && (paragraph.TextDecorations == null
                || !paragraph.TextDecorations.Any(td => td.Location == TextDecorationLocation.Strikethrough));

        var underline = run.TextDecorations != null
            && run.TextDecorations.Any(td => td.Location == TextDecorationLocation.Underline)
            && (paragraph.TextDecorations == null
                || !paragraph.TextDecorations.Any(td => td.Location == TextDecorationLocation.Underline));

        var spanNeeded = background is not null || foreground is not null || fontFamily is not null || fontSize is not -1.0;

        if (spanNeeded)
        {
            result = "<span style=\"";

            if (background is not null)
                result += $"background-color: {background};";

            if (foreground is not null)
                result += $"color: {foreground};";

            if (fontFamily is not null)
                result += $"font-family: {fontFamily.Source};";

            if (fontSize is not -1.0)
                result += $"font-size: {fontSize:N1};";

            if (fontStyle == FontStyles.Italic)
                result += "font-style: italic;";

            if (FontWeight.Compare(fontWeight, FontWeights.Normal) > 0)
                result += "font-weight: bold;";

            if (strikethrough)
                result += "text-decoration: line-through;";

            if (underline)
                result += "text-decoration: underline;";

            result += $"\">{run.Text}</span>";
            return result;
        }

        if (fontStyle == FontStyles.Italic)
        {
            result += "**";
            insertion++;
        }

        if (FontWeight.Compare(fontWeight, FontWeights.Normal) > 0)
        {
            result += "****";
            insertion += 2;
        }

        if (strikethrough)
        {
            result += "~~~~";
            insertion += 2;
        }

        if (underline)
        {
            result += "____";
            insertion += 2;
        }

        result = result.Insert(insertion, run.Text);

        return result;
    }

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

        var pointer = document.ContentStart;
        DependencyObject? element = null;

        while (pointer is not null)
        {
            switch (pointer.GetPointerContext(LogicalDirection.Forward))
            {
                case TextPointerContext.ElementStart:
                    element = pointer.GetAdjacentElement(LogicalDirection.Forward);

                    switch (element)
                    {
                        case Bold:
                            content += "**";
                            break;
                        case Italic:
                            content += "*";
                            break;
                        case Underline:
                            content += "__";
                            break;
                        case Run run:
                            content += GetRunConversion(run);
                            pointer = pointer.GetPositionAtOffset(pointer.GetTextRunLength(LogicalDirection.Forward));
                            break;
                    }

                    pointer = pointer.GetNextContextPosition(LogicalDirection.Forward);
                    break;
                case TextPointerContext.ElementEnd:
                    if (element is null)
                        continue;

                    while (content.EndsWith(' '))
                        content = content[..^1];

                    switch (element)
                    {
                        case Bold:
                            content += "**";
                            break;
                        case Italic:
                            content += "*";
                            break;
                        case Underline:
                            content += "__";
                            break;
                        case Paragraph:
                            content += "\r\n\r\n";
                            break;
                    }

                    pointer = pointer.GetNextContextPosition(LogicalDirection.Forward);
                    break;
                case TextPointerContext.EmbeddedElement:
                    element = pointer.GetAdjacentElement(LogicalDirection.Forward);

                    switch (element)
                    {
                        case LineBreak:
                            content += "<br>";
                            break;
                    }

                    pointer = pointer.GetNextContextPosition(LogicalDirection.Forward);
                    break;
                case TextPointerContext.Text:
                    content += pointer.GetTextInRun(LogicalDirection.Forward);
                    pointer = pointer.GetPositionAtOffset(pointer.GetTextRunLength(LogicalDirection.Forward));
                    break;
            }
        }

        for (int i = 0; i < ImageEmbeds.Count; i++)
            content += $"\r\n\r\n[img{i}]: {ImageEmbeds[i]}";

        ImageEmbeds.Clear();

        return content;
    }

    private string ToMarkdownFromOther(string text, TextFormat format) => Save(TextConverter.Parse(text, format));
}
