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
    private const string FlowDocumentOpening = @"<FlowDocument xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" xmlns:si=""http://motebeta.com/sylverink/schemas/xaml"">";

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
            pointer = ParseLegacy(pointer, stripped);

        // ImageContainers now own the decoded bytes; let the base64 strings go.
        stripped.Images.Clear();
        stripped.Names.Clear();
        return document;
    }

    private static TextPointer? ParseLegacy(TextPointer? pointer, XamlString stripped)
    {
        InlineUIContainer GetContainer(int index)
        {
            var (bytes, format) = stripped.Images[index];
            var name = stripped.Names[index];
            var imgContainer = new ImageContainer(bytes, format);
            if (!string.IsNullOrWhiteSpace(name))
                AutomationProperties.SetName(imgContainer, name);
            return new InlineUIContainer(imgContainer);
        }

        if (pointer is null)
            return null;

        if (pointer?.GetPointerContext(LogicalDirection.Forward) != TextPointerContext.ElementStart)
            return pointer?.GetNextContextPosition(LogicalDirection.Forward);

        var element = pointer?.GetAdjacentElement(LogicalDirection.Forward);

        if (element is Run run
            && run.Tag is "base64"
            && int.TryParse(run.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index)
            && index >= 0
            && index < stripped.Images.Count)
        {
            var container = GetContainer(index);
            pointer?.Paragraph.Inlines.InsertAfter(run, container);
            pointer?.Paragraph.Inlines.Remove(run);
            return pointer?.GetNextContextPosition(LogicalDirection.Backward);
        }
        else if (element is Paragraph paragraph
            && paragraph.Tag is "base64"
            && paragraph.Inlines.FirstInline is Run r
            && int.TryParse(r.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out index)
            && index >= 0
            && index < stripped.Images.Count)
        {
            var container = GetContainer(index);
            paragraph.Inlines.Clear();
            paragraph.Inlines.Add(container);
            paragraph.Tag = string.Empty;
            return pointer?.GetNextContextPosition(LogicalDirection.Backward);
        }

        return pointer?.GetNextContextPosition(LogicalDirection.Forward);
    }

    public string Save(FlowDocument document)
    {
        if (document is null)
            return string.Empty;

        RunUtils.MergeAdjacentRuns(document);

        var sb = new StringBuilder();

        for (var block = document.Blocks.FirstBlock; block is not null; block = block.NextBlock)
            sb.Append(XamlWriter.Save(block).Replace("{}{", "{"));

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

    [GeneratedRegex(@"<Paragraph Tag=""base64""(.*?)>(.*?)</Paragraph>", RegexOptions.Singleline)]
    private static partial Regex Base64BlockRegex();

    [GeneratedRegex(@"<Run Tag=""base64""(.*?)>(.*?)</Run>", RegexOptions.Singleline)]
    private static partial Regex Base64RunRegex();

    [GeneratedRegex(@"<Image.*?>.*?</Image>")]
    private static partial Regex ImageTagRegex();

    [GeneratedRegex(@"\s*?[\w=\P{Pc}\.]*?""(.*?)""")]
    private static partial Regex TagValueRegex();
}
