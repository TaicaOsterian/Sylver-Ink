using System.Globalization;
using System.Text;
using System.Windows.Automation;
using System.Windows.Markup;

namespace SylverInk.Text;

internal sealed partial class XamlConverter : ITextConverter
{
    struct XamlString()
    {
        internal string Text = string.Empty;
        internal List<string> Names = [];
        internal List<(byte[] Bytes, string Format)> Images = [];
    }

    private const string FlowDocumentClosing = "</FlowDocument>";
    private const string FlowDocumentOpening = @"<FlowDocument xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"">";

    public string Convert(string text, TextFormat sourceFormat) => sourceFormat switch
    {
        TextFormat.Markdown => ToXamlFromOther(text, TextFormat.Markdown),
        TextFormat.Plaintext => ToXamlFromOther(text, TextFormat.Plaintext),
        TextFormat.Xaml => text,
        _ => throw new NotSupportedException()
    };

    public FlowDocument Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return new();

        XamlString stripped = StripImages(text);

        var escaped = ImageTagRegex().Replace(stripped.Text, string.Empty);

        if (!escaped.StartsWith("<FlowDocument", StringComparison.OrdinalIgnoreCase))
            escaped = $"{FlowDocumentOpening}{escaped}";

        if (!escaped.EndsWith(FlowDocumentClosing, StringComparison.OrdinalIgnoreCase))
            escaped = $"{escaped}{FlowDocumentClosing}";

        var document = (FlowDocument)XamlReader.Parse(escaped);
        var pointer = document.ContentStart;

        while (pointer is not null)
        {
            if (pointer?.GetPointerContext(LogicalDirection.Forward) != TextPointerContext.ElementStart)
            {
                pointer = pointer?.GetNextContextPosition(LogicalDirection.Forward);
                continue;
            }

            var element = pointer?.GetAdjacentElement(LogicalDirection.Forward);

            if (element is Run run && run.Tag is "base64")
            {
                if (int.TryParse(run.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index)
                    && index >= 0 && index < stripped.Images.Count)
                {
                    var (bytes, format) = stripped.Images[index];
                    var name = stripped.Names[index];
                    var imgContainer = ImageContainer.FromBytes(bytes, format);
                    if (!string.IsNullOrWhiteSpace(name))
                        AutomationProperties.SetName(imgContainer, name);
                    var container = new InlineUIContainer(imgContainer);
                    pointer?.Paragraph.Inlines.InsertAfter(run, container);
                    pointer?.Paragraph.Inlines.Remove(run);
                    pointer = pointer?.GetNextContextPosition(LogicalDirection.Backward);
                }
            }
            else if (element is Paragraph paragraph && paragraph.Tag is "base64")
            {
                // Block-level legacy form.
                if (paragraph.Inlines.FirstInline is Run r
                    && int.TryParse(r.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index)
                    && index >= 0 && index < stripped.Images.Count)
                {
                    var (bytes, format) = stripped.Images[index];
                    var name = stripped.Names[index];
                    var imgContainer = ImageContainer.FromBytes(bytes, format);
                    if (!string.IsNullOrWhiteSpace(name))
                        AutomationProperties.SetName(imgContainer, name);
                    var container = new InlineUIContainer(imgContainer);
                    paragraph.Inlines.Clear();
                    paragraph.Inlines.Add(container);
                    paragraph.Tag = string.Empty;
                    pointer = pointer?.GetNextContextPosition(LogicalDirection.Backward);
                }
            }

            pointer = pointer?.GetNextContextPosition(LogicalDirection.Forward);
        }

        // ImageContainers now own the decoded bytes; let the base64 strings go.
        stripped.Images.Clear();
        stripped.Names.Clear();
        return document;
    }

    public string Save(FlowDocument document)
    {
        if (document is null)
            return string.Empty;

        RunUtils.MergeAdjacentRuns(document);

        var sb = new StringBuilder();

        for (var block = document.Blocks.FirstBlock; block is not null; block = block.NextBlock)
        {
            if (block is Paragraph paragraph)
            {
                sb.Append("<Paragraph>");
                for (var inline = paragraph.Inlines.FirstInline; inline is not null; inline = inline.NextInline)
                {
                    if (inline is not InlineUIContainer ic || ic.Child is not ImageContainer inlineImg)
                    {
                        sb.Append(XamlWriter.Save(inline).Replace("{}{", "{"));
                        continue;
                    }

                    sb.Append("<Run Tag=\"base64\"");
                    if (AutomationProperties.GetName(inlineImg) is string imgName && !string.IsNullOrWhiteSpace(imgName))
                    {
                        sb.Append(" AutomationProperties.Name=\"")
                            .Append(imgName)
                            .Append('"');
                    }

                    var base64 = inlineImg.ToBase64();

                    sb.Append('>')
                        .Append(base64)
                        .Append("</Run>");
                }
                sb.Append("</Paragraph>");
            }
            else
            {
                sb.Append(XamlWriter.Save(block).Replace("{}{", "{"));
            }
        }

        return sb.ToString();
    }

    private static XamlString StripImages(string text)
    {
        XamlString stripped = new();

        stripped.Text = Base64RunRegex().Replace(text, match =>
        {
            var nameMatch = TagValueRegex().Match(match.Groups[1].Value);
            var name = nameMatch.Success ? nameMatch.Groups[1].Value : string.Empty;
            stripped.Names.Add(name);
            var (bytes, format) = DecodeBase64(match.Groups[2].ValueSpan);
            stripped.Images.Add((bytes, format));
            return $"<Run Tag=\"base64\"{(string.IsNullOrWhiteSpace(name) ? "" : $" AutomationProperties.Name=\"{name}\"")}>{stripped.Images.Count - 1}</Run>";
        });

        stripped.Text = Base64BlockRegex().Replace(stripped.Text, match =>
        {
            var nameMatch = TagValueRegex().Match(match.Groups[1].Value);
            var name = nameMatch.Success ? nameMatch.Groups[1].Value : string.Empty;
            stripped.Names.Add(name);
            var (bytes, format) = DecodeBase64(match.Groups[2].ValueSpan);
            stripped.Images.Add((bytes, format));
            return $"<Paragraph Tag=\"base64\"{(string.IsNullOrWhiteSpace(name) ? "" : $" AutomationProperties.Name=\"{name}\"")}>{stripped.Images.Count - 1}</Paragraph>";
        });

        if (stripped.Text.Contains("{}{"))
            stripped.Text = stripped.Text.Replace("{}{", "{");

        return stripped;
    }

    private string ToXamlFromOther(string text, TextFormat format) => Save(TextConverter.Parse(text, format));

    [GeneratedRegex(@"<Run Tag=""base64""(.*?)>(.*?)</Run>", RegexOptions.Singleline)]
    private static partial Regex Base64RunRegex();

    [GeneratedRegex(@"<Paragraph Tag=""base64""(.*?)>(.*?)</Paragraph>", RegexOptions.Singleline)]
    private static partial Regex Base64BlockRegex();

    [GeneratedRegex(@"<Image.*?>.*?</Image>")]
    private static partial Regex ImageTagRegex();

    [GeneratedRegex(@"\s*?[\w=\P{Pc}\.]*?""(.*?)""")]
    private static partial Regex TagValueRegex();
}
