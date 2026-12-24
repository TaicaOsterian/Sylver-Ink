using System.Globalization;
using System.Text;
using System.Windows.Automation;

namespace SylverInk.Text;

internal sealed partial class MarkdownConverter : ITextConverter
{
    private struct ParseContext()
    {
        internal int CollapseLevel;
        internal FlowDocument Document = new();
        internal Dictionary<string, string> ImageDefs = [];
        internal int LineCounter;
        internal List<string> Lines = [];
    }

    private struct SaveContext()
    {
        internal FlowDocument Document = new();
        internal List<string> ImageEmbeds = [];
    }

    private ParseContext pContext;
    private SaveContext sContext;

    private static void ApplyStyle(Run run, string property, string value)
    {
        switch (property.ToLowerInvariant())
        {
            case "color":
                try { run.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value)!); }
                catch { /* ignore invalid colours */ }
                break;
            case "background-color":
                try { run.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value)!); }
                catch { }
                break;
            case "font-family":
                var fontName = value.Trim('\'', '"');
                run.FontFamily = Fonts.SystemFontFamilies.FirstOrDefault(f => f.Source == fontName)
                    ?? Fonts.SystemFontFamilies.FirstOrDefault(f => f.Source.StartsWith(fontName, StringComparison.OrdinalIgnoreCase))
                    ?? Settings.MainFontFamily;
                break;
            case "font-size":
                if (TryParseLength(value, out double size))
                    run.FontSize = size;
                break;
            case "font-weight":
                if (value.Equals("bold", StringComparison.OrdinalIgnoreCase)
                    || int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int w) && w >= 600)
                    run.FontWeight = FontWeights.Bold;
                break;
            case "font-style":
                if (value.Equals("italic", StringComparison.OrdinalIgnoreCase))
                    run.FontStyle = FontStyles.Italic;
                break;
            case "text-decoration":
                run.TextDecorations ??= [];
                if (value.Contains("underline", StringComparison.OrdinalIgnoreCase))
                    run.TextDecorations.Add(TextDecorations.Underline);
                if (value.Contains("line-through", StringComparison.OrdinalIgnoreCase))
                    run.TextDecorations.Add(TextDecorations.Strikethrough);
                break;
        }
    }

    public string Convert(string text, TextFormat sourceFormat) => sourceFormat switch
    {
        TextFormat.Markdown => text,
        TextFormat.Plaintext => ToMarkdownFromOther(text, TextFormat.Plaintext),
        TextFormat.Xaml => ToMarkdownFromOther(text, TextFormat.Xaml),
        _ => throw new NotSupportedException()
    };

    private void ExtractImageDefinitions(string text)
    {
        pContext.ImageDefs = [];
        pContext.Lines = [];

        foreach (var line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var m = ImageDefinitionRegex().Match(line);
            if (m.Success)
                pContext.ImageDefs[m.Groups[1].Value] = m.Groups[2].Value;
            else
                pContext.Lines.Add(line);
        }
    }

    private static string GetPlainText(Span span)
    {
        var sb = new StringBuilder();
        foreach (Inline inline in span.Inlines)
        {
            switch (inline)
            {
                case Run run: sb.Append(run.Text); break;
                case LineBreak: sb.Append('\n'); break;
                case Span nested: sb.Append(GetPlainText(nested)); break;
            }
        }
        return sb.ToString();
    }

    private string GetRunConversion(Run run)
    {
        if (run.Tag is "base64")
        {
            sContext.ImageEmbeds.Add(run.Text);
            return $"![Image {sContext.ImageEmbeds.Count}][img{sContext.ImageEmbeds.Count - 1}]";
        }

        var paragraph = run.ContentStart?.Paragraph;
        if (paragraph is null)
            return run.Text;

        string text = run.Text;

        bool italic = run.ReadLocalValue(Run.FontStyleProperty) is FontStyle fs && fs == FontStyles.Italic;
        bool bold = run.ReadLocalValue(Run.FontWeightProperty) is FontWeight fw
            && fw.ToOpenTypeWeight() > FontWeights.Normal.ToOpenTypeWeight();
        bool strike = HasLocalDecoration(run, TextDecorationLocation.Strikethrough);
        bool underline = HasLocalDecoration(run, TextDecorationLocation.Underline);
        bool hasBackground = !RunUtils.BrushesEqual(run.Background, paragraph.Background);
        bool hasForeground = !RunUtils.BrushesEqual(run.Foreground, paragraph.Foreground);
        bool hasFontFamily = run.FontFamily != paragraph.FontFamily;
        bool hasFontSize = run.FontSize != paragraph.FontSize;

        if (string.IsNullOrWhiteSpace(text) && !strike && !underline && !hasBackground)
            return text;

        var headerLevel = (int)Math.Ceiling(4.0 - (paragraph.FontSize - Settings.MainFontSize) / 2.0);
        switch (headerLevel)
        {
            case 1: text = $"# {text}"; break;
            case 2: text = $"## {text}"; break;
            case 3: text = $"### {text}"; break;
        }

        if (hasBackground || hasForeground || hasFontFamily || hasFontSize || underline)
        {
            var styles = new List<string>();
            if (hasBackground) styles.Add($"background-color: #{BytesFromBrush(run.Background, alpha: false)}");
            if (hasForeground) styles.Add($"color: #{BytesFromBrush(run.Foreground, alpha: false)}");
            if (hasFontFamily) styles.Add($"font-family: '{run.FontFamily.Source}'");
            if (hasFontSize) styles.Add($"font-size: {run.FontSize.ToString("N1", CultureInfo.InvariantCulture)}px");
            if (underline) styles.Add("text-decoration: underline");

            text = $"<span style=\"{string.Join("; ", styles)};\">{text}</span>";
        }

        if (strike) text = $"~~{text}~~";

        if (bold && italic) text = $"***{text}***";
        else if (bold) text = $"**{text}**";
        else if (italic) text = $"*{text}*";

        return text;
    }

    private static bool HasLocalDecoration(Run run, TextDecorationLocation location)
    {
        if (run.ReadLocalValue(Run.TextDecorationsProperty) is not TextDecorationCollection decos)
            return false;
        return decos.Any(d => d.Location == location);
    }

    public FlowDocument Parse(string text)
    {
        pContext.Document = new FlowDocument();
        if (string.IsNullOrEmpty(text))
            return pContext.Document;

        ExtractImageDefinitions(text);

        pContext.LineCounter = 0;
        ParseObjects();

        return pContext.Document;
    }

    private int ParseInlines(Paragraph para, string text)
    {
        int i = 0, counter = 0;
        var buffer = new StringBuilder();
        bool bold = false, italic = false, strike = false, superscript = false, subscript = false, underline = false;
        var spanStack = new Stack<Dictionary<string, string>>();

        void Flush()
        {
            if (buffer.Length == 0) return;

            var run = new Run(buffer.ToString());

            if (italic)
                run.FontStyle = FontStyles.Italic;
            if (bold)
                run.FontWeight = FontWeights.Bold;

            if (strike || underline)
            {
                var decos = new TextDecorationCollection();
                if (strike)
                    decos.Add(TextDecorations.Strikethrough);
                if (underline)
                    decos.Add(TextDecorations.Underline);
                run.TextDecorations = decos;
            }

            foreach (var style in spanStack.Reverse())
                foreach (var kv in style)
                    ApplyStyle(run, kv.Key, kv.Value);

            if (superscript || subscript)
            {
                run.FontSize = Math.Round(run.FontSize * 1.35, MidpointRounding.AwayFromZero) * 0.5;

                if (superscript)
                    run.BaselineAlignment = BaselineAlignment.Superscript;
                if (subscript)
                    run.BaselineAlignment = BaselineAlignment.Subscript;
            }

            para.Inlines.Add(run);
            buffer.Clear();
        }

        while (i < text.Length)
        {
            // Anchor
            if (text[i] == '[')
            {
                int altIdx = text.IndexOf("](", i, StringComparison.OrdinalIgnoreCase);
                int closeIdx = altIdx == -1 ? -1 : text.IndexOf(')', altIdx);
                if (closeIdx != -1)
                {
                    var alt = text[(i + 1)..altIdx];
                    var link = text[(altIdx + 2)..closeIdx];

                    Flush();
                    var hyperlink = new Hyperlink(new Run(alt))
                    {
                        Command = new RelayCommand(param => EventBus.Publish<HelpHyperlinkNavigateEvent>(new((string?)param))),
                        CommandParameter = link,
                        Style = (Style)Application.Current.TryFindResource("HyperlinkStyle")
                    };

                    para.Inlines.Add(hyperlink);
                    i = closeIdx + 1;
                    continue;
                }
            }

            // Image embed
            if (text[i] == '!' && i + 1 < text.Length && text[i + 1] == '[')
            {
                int closeAlt = text.IndexOf(']', i + 2);
                if (closeAlt != -1 && closeAlt + 1 < text.Length && text[closeAlt + 1] == '[')
                {
                    var altText = text[(i + 2)..closeAlt];
                    int closeRef = text.IndexOf(']', closeAlt + 2);
                    if (closeRef != -1)
                    {
                        var key = text.Substring(closeAlt + 2, closeRef - closeAlt - 2);
                        if (pContext.ImageDefs.TryGetValue(key, out var data))
                        {
                            Flush();
                            var imgContainer = ImageContainer.FromBase64(data);
                            var uiContainer = new InlineUIContainer(imgContainer);
                            para.Inlines.Add(uiContainer);
                            i = closeRef + 1;
                            continue;
                        }
                    }
                }
            }

            // HTML tag
            if (text[i] == '<')
            {
                int closeIdx = text.IndexOf('>', i);
                if (closeIdx != -1)
                {
                    var tag = text.Substring(i, closeIdx - i + 1);

                    if (tag.StartsWith("<span", StringComparison.OrdinalIgnoreCase))
                    {
                        Flush();
                        spanStack.Push(ParseStyles(tag));
                        i = closeIdx + 1;
                        continue;
                    }

                    if (tag.Equals("</span>", StringComparison.OrdinalIgnoreCase))
                    {
                        Flush();
                        if (spanStack.Count > 0) spanStack.Pop();
                        i = closeIdx + 1;
                        continue;
                    }

                    if (tag.Equals("<details>", StringComparison.OrdinalIgnoreCase))
                    {
                        Flush();
                        i = closeIdx + 1;
                        int summaryIdx = text.IndexOf("<summary>", i, StringComparison.OrdinalIgnoreCase);
                        if (summaryIdx != -1)
                        {
                            i = summaryIdx + 9;
                            closeIdx = text.IndexOf("</summary>", i, StringComparison.OrdinalIgnoreCase);
                            if (closeIdx != -1)
                            {
                                string summary = text[i..closeIdx];
                                i = closeIdx + 10;
                                closeIdx = text.IndexOf("</details>", i, StringComparison.OrdinalIgnoreCase);
                                if (closeIdx != -1)
                                {
                                    Section section = new();
                                    int newCount = ParseObjects(text[i..closeIdx], section);

                                    DetailsSection dSection = new(summary, section.Blocks);
                                    para.SiblingBlocks.InsertAfter(para, dSection);

                                    i = closeIdx + 10;
                                    counter += newCount;
                                }
                            }
                        }
                        continue;
                    }

                    if (tag.Equals("<u>", StringComparison.OrdinalIgnoreCase))
                    {
                        Flush();
                        underline = true;
                        i = closeIdx + 1;
                        continue;
                    }

                    if (tag.Equals("</u>", StringComparison.OrdinalIgnoreCase))
                    {
                        Flush();
                        underline = false;
                        i = closeIdx + 1;
                        continue;
                    }

                    if (tag.Equals("<sup>", StringComparison.OrdinalIgnoreCase))
                    {
                        Flush();
                        superscript = true;
                        i = closeIdx + 1;
                        continue;
                    }

                    if (tag.Equals("</sup>", StringComparison.OrdinalIgnoreCase))
                    {
                        Flush();
                        superscript = false;
                        i = closeIdx + 1;
                        continue;
                    }

                    if (tag.Equals("<sub>", StringComparison.OrdinalIgnoreCase))
                    {
                        Flush();
                        subscript = true;
                        i = closeIdx + 1;
                        continue;
                    }

                    if (tag.Equals("</sub>", StringComparison.OrdinalIgnoreCase))
                    {
                        Flush();
                        subscript = false;
                        i = closeIdx + 1;
                        continue;
                    }

                    if (tag.Equals("<br>", StringComparison.OrdinalIgnoreCase)
                        || tag.Equals("<br/>", StringComparison.OrdinalIgnoreCase)
                        || tag.Equals("<br />", StringComparison.OrdinalIgnoreCase))
                    {
                        Flush();
                        para.Inlines.Add(new LineBreak());
                        i = closeIdx + 1;
                        continue;
                    }
                }
            }

            if (text[i] == '*')
            {
                // Bold + Italic
                if (i + 2 < text.Length && text[i + 1] == '*' && text[i + 2] == '*')
                {
                    Flush();
                    if (bold && italic) { bold = false; italic = false; }
                    else { bold = true; italic = true; }
                    i += 3;
                    continue;
                }

                // Just Bold
                if (i + 1 < text.Length && text[i + 1] == '*')
                {
                    Flush();
                    bold = !bold;
                    i += 2;
                    continue;
                }

                // Just Italic
                bool prevNonSpace = i > 0 && !char.IsWhiteSpace(text[i - 1]);
                bool nextNonSpace = i + 1 < text.Length && !char.IsWhiteSpace(text[i + 1]);
                if ((!italic && nextNonSpace) || (italic && prevNonSpace))
                {
                    Flush();
                    italic = !italic;
                    i++;
                    continue;
                }
            }

            // Underscore-bold
            if (text[i] == '_' && i + 1 < text.Length && text[i + 1] == '_')
            {
                Flush();
                bold = !bold;
                i += 2;
                continue;
            }

            // Strikethrough
            if (text[i] == '~' && i + 1 < text.Length && text[i + 1] == '~')
            {
                Flush();
                strike = !strike;
                i += 2;
                continue;
            }

            // Header
            if (text[i] == '#')
            {
                Flush();
                int level = 0;
                while (level < 3 && i + level < text.Length && text[i + level] == '#')
                    level++;

                para.FontSize = Settings.MainFontSize + level switch
                {
                    1 => 6.0,
                    2 => 4.0,
                    _ => 2.0,
                };

                i += level + 1; // To avoid the separating space.
                para.Tag = text[i..].Replace(' ', '_');
                continue;
            }

            buffer.Append(text[i]);
            i++;
        }

        Flush();
        return counter;
    }

    private int ParseObjects(string? text = null, Section? section = null)
    {
        var collection = section is not null ? section.Blocks : pContext.Document.Blocks;
        var lines = text is not null ? text.ReplaceLineEndings("\n").Split('\n') : [.. pContext.Lines];
        int counter = text is not null ? 0 : pContext.LineCounter;

        while (counter < lines.Length)
        {
            var line = lines[counter];

            if (string.IsNullOrWhiteSpace(line))
            {
                counter++;
                continue;
            }

            // Paragraphs containing text alignment
            var alignMatch = AlignmentParagraphRegex().Match(line);
            if (alignMatch.Success)
            {
                var alignment = alignMatch.Groups[1].Value.ToLowerInvariant() switch
                {
                    "right" => TextAlignment.Right,
                    "center" => TextAlignment.Center,
                    "justify" => TextAlignment.Justify,
                    _ => TextAlignment.Left,
                };

                var sb = new StringBuilder();
                var inner = alignMatch.Groups[2].Value;

                if (inner.EndsWith("</p>", StringComparison.OrdinalIgnoreCase))
                {
                    sb.Append(inner[..^4]);
                }
                else
                {
                    sb.Append(inner);
                    counter++;
                    while (counter < lines.Length)
                    {
                        var l = lines[counter];
                        int closeIdx = l.IndexOf("</p>", StringComparison.OrdinalIgnoreCase);
                        if (closeIdx != -1)
                        {
                            sb.Append('\n').Append(l[..closeIdx]);
                            break;
                        }
                        sb.Append('\n').Append(l);
                        counter++;
                    }
                }

                var para = new Paragraph { TextAlignment = alignment };
                collection.Add(para);
                counter += ParseInlines(para, sb.ToString());
                counter++;
                continue;
            }

            // Ordwred and unordered lists
            if (TryParseListMarker(line, out bool ordered, out string _))
            {
                var list = new List
                {
                    MarkerStyle = ordered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc,
                };

                collection.Add(list);

                while (counter < lines.Length && !string.IsNullOrWhiteSpace(lines[counter]))
                {
                    var marker = TryParseListMarker(lines[counter], out _, out string itemText);
                    itemText = marker ? itemText : lines[counter];
                    var para = new Paragraph();

                    if (marker)
                    {
                        var li = new ListItem();
                        li.Blocks.Add(para);
                        list.ListItems.Add(li);
                    }
                    else
                    {
                        list.ListItems.LastListItem.Blocks.Add(para);
                    }

                    counter += ParseInlines(para, itemText);
                    if (para.Inlines.LastInline is LineBreak)
                        para.Inlines.Remove(para.Inlines.LastInline); // Markdown does not implicitly break text across paragraphs. XAML does, so leaving in a final LineBreak would cause odd spacing in the FlowDocument.

                    counter++;
                }

                continue;
            }

            var paraSb = new StringBuilder();
            while (counter < lines.Length
                && (pContext.CollapseLevel != 0
                    || (!string.IsNullOrWhiteSpace(lines[counter]))
                        && !AlignmentParagraphRegex().IsMatch(lines[counter])
                        && !TryParseListMarker(lines[counter], out _, out _)))
            {
                if (paraSb.Length > 0)
                    paraSb.Append('\n');
                paraSb.Append(lines[counter]);
                var span = paraSb.ToString().AsSpan();
                pContext.CollapseLevel = span.Count("<details>") - span.Count("</details>");
                counter++;
            }

            var plain = new Paragraph();
            collection.Add(plain);
            counter += ParseInlines(plain, paraSb.ToString());
            counter++;
            continue;
        }

        return counter;
    }

    private static Dictionary<string, string> ParseStyles(string spanTag)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        int styleIdx = spanTag.IndexOf("style=", StringComparison.OrdinalIgnoreCase);
        if (styleIdx < 0) return result;

        int startQuote = spanTag.IndexOfAny(['"', '\''], styleIdx);
        if (startQuote < 0) return result;
        char quote = spanTag[startQuote];
        int endQuote = spanTag.IndexOf(quote, startQuote + 1);
        if (endQuote < 0) return result;

        var styleText = spanTag[(startQuote + 1)..endQuote];
        foreach (var decl in styleText.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            int colon = decl.IndexOf(':');
            if (colon < 0)
                continue;
            var prop = decl[..colon].Trim();
            var val = decl[(colon + 1)..].Trim();
            if (prop.Length > 0)
                result[prop] = val;
        }

        return result;
    }

    public string Save(FlowDocument document)
    {
        if (document is null)
            return string.Empty;

        RunUtils.MergeAdjacentRuns(document);

        sContext = new()
        {
            Document = document,
        };

        var content = new StringBuilder();
        SaveBlocks([.. document.Blocks], content, $"{Environment.NewLine}{Environment.NewLine}");

        for (int i = 0; i < sContext.ImageEmbeds.Count; i++)
            content.Append(CultureInfo.InvariantCulture, $"{Environment.NewLine}[img{i}]: {sContext.ImageEmbeds[i]}{Environment.NewLine}");

        sContext.ImageEmbeds.Clear();
        return content.ToString();
    }

    private void SaveBlock(Block block, StringBuilder content)
    {
        switch (block)
        {
            case DetailsSection dSection:
                content.Append("<details><summary>");
                content.Append(dSection.SummaryText);
                content.Append("</summary>");

                SaveBlocks(dSection.ContentBlocks, content, $"{Environment.NewLine}{Environment.NewLine}");

                content.Append("</details>");
                break;
            case Paragraph paragraph:
                SaveParagraph(paragraph, content);
                break;

            case List list:
                SaveList(list, content);
                break;

            case Section section:
                SaveBlocks([.. section.Blocks], content, $"{Environment.NewLine}{Environment.NewLine}");
                break;
        }
    }

    private void SaveBlocks(List<Block> blocks, StringBuilder content, string separator)
    {
        Block? previous = null;
        foreach (Block block in blocks)
        {
            if (previous is not null)
                content.Append(separator);

            SaveBlock(block, content);
            previous = block;
        }
    }

    private void SaveInlines(InlineCollection inlines, StringBuilder content)
    {
        foreach (Inline inline in inlines)
        {
            switch (inline)
            {
                case Run run:
                    content.Append(GetRunConversion(run));
                    break;

                case Hyperlink link:
                    var linkText = GetPlainText(link);
                    var url = (link.CommandParameter ?? link.NavigateUri)?.ToString() ?? string.Empty;
                    content.Append(CultureInfo.InvariantCulture, $"[{linkText}]({url})");
                    break;

                case LineBreak:
                    content.Append("<br>");
                    break;

                case Bold bold:
                    content.Append("**");
                    SaveInlines(bold.Inlines, content);
                    content.Append("**");
                    break;

                case InlineUIContainer container:
                    SaveInlineUIContainer(container, content);
                    break;

                case Italic italic:
                    content.Append('*');
                    SaveInlines(italic.Inlines, content);
                    content.Append('*');
                    break;

                case Underline underline:
                    content.Append("<u>");
                    SaveInlines(underline.Inlines, content);
                    content.Append("</u>");
                    break;

                case Span span:
                    SaveInlines(span.Inlines, content);
                    break;
            }
        }
    }

    private void SaveInlineUIContainer(InlineUIContainer container, StringBuilder content)
    {
        switch (container.Child)
        {
            case ImageContainer img:
                sContext.ImageEmbeds.Add(img.ToBase64());
                var name = AutomationProperties.GetName(img);
                if (string.IsNullOrWhiteSpace(name))
                    name = string.Create(CultureInfo.InvariantCulture, $"Image {sContext.ImageEmbeds.Count}");
                content.Append(CultureInfo.InvariantCulture, $"![{name}][img{sContext.ImageEmbeds.Count - 1}]");
                break;
        }
    }

    private void SaveList(List list, StringBuilder content)
    {
        bool ordered = list.MarkerStyle == TextMarkerStyle.Decimal;
        int counter = 0;

        for (int i = 0; i < list.ListItems.Count; i++)
        {
            if (i > 0)
                content.AppendLine();

            var item = list.ListItems.ElementAt(i);
            counter++;

            content.Append(ordered ? $"{counter}. " : "- ");
            SaveBlocks([.. item.Blocks], content, Environment.NewLine);
        }
    }

    private void SaveParagraph(Paragraph paragraph, StringBuilder content)
    {
        bool hasAlignment = paragraph.TextAlignment is not TextAlignment.Left;
        if (hasAlignment)
        {
            var align = paragraph.TextAlignment switch
            {
                TextAlignment.Right => "right",
                TextAlignment.Center => "center",
                TextAlignment.Justify => "justify",
                _ => "left",
            };
            content.Append(CultureInfo.InvariantCulture, $"<p style=\"text-align: {align};\">");
        }

        SaveInlines(paragraph.Inlines, content);

        if (hasAlignment)
            content.Append("</p>");
    }

    private string ToMarkdownFromOther(string text, TextFormat format) => Save(TextConverter.Parse(text, format));

    private static bool TryParseLength(string value, out double result)
    {
        result = 0;
        var s = value.Trim();
        foreach (var suffix in new[] { "px", "pt", "em" })
        {
            if (s.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                s = s[..^suffix.Length].Trim();
                break;
            }
        }
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out result);
    }

    private static bool TryParseListMarker(string line, out bool ordered, out string content)
    {
        var m = BulletListRegex().Match(line);
        if (m.Success)
        {
            ordered = false;
            content = m.Groups[1].Value;
            return true;
        }

        m = NumberedListRegex().Match(line);
        if (m.Success)
        {
            ordered = true;
            content = m.Groups[1].Value;
            return true;
        }

        ordered = false;
        content = string.Empty;
        return false;
    }


    [GeneratedRegex(@"^\s*<p\s+style=""text-align:\s*(left|right|center|justify)\s*;?\s*""\s*>(.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex AlignmentParagraphRegex();

    [GeneratedRegex(@"^\s*[-*+]\s+(.*)$")]
    private static partial Regex BulletListRegex();

    [GeneratedRegex(@"^\s*\[(.+?)\]:\s*(.+?)\s*$")]
    private static partial Regex ImageDefinitionRegex();

    [GeneratedRegex(@"^\s*\d+\.\s+(.*)$")]
    private static partial Regex NumberedListRegex();
}
