using System.Globalization;
using System.Text;
using System.Windows.Automation;

namespace SylverInk.Text;

internal sealed partial class MarkdownConverter : ITextConverter
{
    private readonly List<string> ImageEmbeds = [];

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

    private static (List<string> Lines, Dictionary<string, string> ImageDefs) ExtractImageDefinitions(string text)
    {
        var defs = new Dictionary<string, string>();
        var contentLines = new List<string>();

        foreach (var line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var m = ImageDefinitionRegex().Match(line);
            if (m.Success)
                defs[m.Groups[1].Value] = m.Groups[2].Value;
            else
                contentLines.Add(line);
        }

        return (contentLines, defs);
    }

    private string GetRunConversion(Run run)
    {
        if (run.Tag is "base64")
        {
            ImageEmbeds.Add(run.Text);
            return $"![Image {ImageEmbeds.Count}][img{ImageEmbeds.Count - 1}]";
        }

        if (run.Parent is not Paragraph paragraph)
            return string.Empty;

        string text = run.Text;

        var fontStyle = run.FontStyle == paragraph.FontStyle ? FontStyles.Normal : run.FontStyle;
        var fontWeight = run.FontWeight == paragraph.FontWeight ? FontWeights.Normal : run.FontWeight;

        bool italic = fontStyle == FontStyles.Italic;
        bool bold = fontWeight.ToOpenTypeWeight() > FontWeights.Normal.ToOpenTypeWeight();
        bool strike = HasDecoration(run, paragraph, TextDecorationLocation.Strikethrough);
        bool underline = HasDecoration(run, paragraph, TextDecorationLocation.Underline);
        bool hasBackground = !RunUtils.BrushesEqual(run.Background, paragraph.Background);
        bool hasForeground = !RunUtils.BrushesEqual(run.Foreground, paragraph.Foreground);
        bool hasFontFamily = run.FontFamily != paragraph.FontFamily;
        bool hasFontSize = run.FontSize != paragraph.FontSize;

        if (string.IsNullOrWhiteSpace(text) && !strike && !underline && !hasBackground)
            return text;

        var headerLevel = (int)Math.Ceiling(4.0 - (paragraph.FontSize - Settings.MainFontSize) / 2.0);
        switch (headerLevel)
        {
            case 1:
                text = $"# {text}";
                break;
            case 2:
                text = $"## {text}";
                break;
            case 3:
                text = $"### {text}";
                break;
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

        if (strike)
            text = $"~~{text}~~";

        if (bold && italic)
            text = $"***{text}***";
        else if (bold)
            text = $"**{text}**";
        else if (italic)
            text = $"*{text}*";

        return text;
    }

    private static bool HasDecoration(Run run, Paragraph paragraph, TextDecorationLocation location)
    {
        bool runHas = run.TextDecorations?.Any(td => td.Location == location) ?? false;
        bool paraHas = paragraph.TextDecorations?.Any(td => td.Location == location) ?? false;
        return runHas && !paraHas;
    }

    public FlowDocument Parse(string text)
    {
        var document = new FlowDocument();
        if (string.IsNullOrEmpty(text))
            return document;

        var (lines, imageDefs) = ExtractImageDefinitions(text);

        int i = 0;
        while (i < lines.Count)
        {
            var line = lines[i];

            if (string.IsNullOrWhiteSpace(line))
            {
                i++;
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
                    i++;
                    while (i < lines.Count)
                    {
                        var l = lines[i];
                        int closeIdx = l.IndexOf("</p>", StringComparison.OrdinalIgnoreCase);
                        if (closeIdx != -1)
                        {
                            sb.Append('\n').Append(l[..closeIdx]);
                            break;
                        }
                        sb.Append('\n').Append(l);
                        i++;
                    }
                }

                var para = new Paragraph { TextAlignment = alignment };
                ParseInlines(para, sb.ToString(), imageDefs);
                document.Blocks.Add(para);
                i++;
                continue;
            }

            // Ordwred and unordered lists
            if (TryParseListMarker(line, out bool ordered, out string _))
            {
                var list = new List
                {
                    MarkerStyle = ordered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc,
                };

                while (i < lines.Count && !string.IsNullOrWhiteSpace(lines[i]))
                {
                    var marker = TryParseListMarker(lines[i], out _, out string itemText);
                    itemText = marker ? itemText : lines[i];
                    var para = new Paragraph();
                    ParseInlines(para, itemText, imageDefs);
                    if (para.Inlines.LastInline is LineBreak)
                        para.Inlines.Remove(para.Inlines.LastInline); // Markdown does not implicitly break text across paragraphs. XAML does, so leaving in a final LineBreak would cause odd spacing in the FlowDocument.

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
                    i++;
                }

                document.Blocks.Add(list);
                continue;
            }

            var paraSb = new StringBuilder();
            while (i < lines.Count
                && !string.IsNullOrWhiteSpace(lines[i])
                && !AlignmentParagraphRegex().IsMatch(lines[i])
                && !TryParseListMarker(lines[i], out _, out _))
            {
                if (paraSb.Length > 0) paraSb.Append('\n');
                paraSb.Append(lines[i]);
                i++;
            }

            var plain = new Paragraph();
            ParseInlines(plain, paraSb.ToString(), imageDefs);
            document.Blocks.Add(plain);
        }

        return document;
    }

    private static void ParseInlines(Paragraph para, string text, Dictionary<string, string> imageDefs)
    {
        int i = 0;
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
                        if (imageDefs.TryGetValue(key, out var data))
                        {
                            Flush();
                            var (bytes, format) = DecodeBase64(data);
                            var imgContainer = ImageContainer.FromBytes(bytes, format);
                            AutomationProperties.SetName(imgContainer, altText);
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

        var content = new StringBuilder();
        var pointer = document.ContentStart;
        DependencyObject? element;

        TextMarkerStyle? activeListStyle = null;
        int listItemCounter = 0;

        while (pointer is not null)
        {
            switch (pointer.GetPointerContext(LogicalDirection.Forward))
            {
                case TextPointerContext.None:
                    pointer = null;
                    break;
                case TextPointerContext.ElementStart:
                    element = pointer.GetAdjacentElement(LogicalDirection.Forward);

                    if (element is null)
                        continue;

                    switch (element)
                    {
                        case Bold:
                            content.Append("**");
                            break;
                        case Hyperlink link when link.Inlines.FirstInline is Run linkRun:
                            content.Append(CultureInfo.InvariantCulture, $"[{linkRun.Text}]({link.CommandParameter ?? link.NavigateUri})");
                            pointer = linkRun.ContentEnd;
                            break;
                        case Italic:
                            content.Append('*');
                            break;
                        case LineBreak:
                            content.Append("<br>");
                            break;
                        case List list:
                            activeListStyle = list.MarkerStyle;
                            listItemCounter = 0;
                            break;
                        case ListItem:
                            listItemCounter++;
                            if (activeListStyle == TextMarkerStyle.Decimal)
                                content.Append(CultureInfo.InvariantCulture, $"{listItemCounter}. ");
                            else
                                content.Append("- ");
                            break;
                        case Paragraph paragraph when paragraph.TextAlignment is not TextAlignment.Left:
                            var align = paragraph.TextAlignment switch
                            {
                                TextAlignment.Right => "right",
                                TextAlignment.Center => "center",
                                TextAlignment.Justify => "justify",
                                _ => "left",
                            };

                            content.Append(CultureInfo.InvariantCulture, $"<p style=\"text-align: {align};\">");
                            break;
                        case Run run:
                            content.Append(GetRunConversion(run));
                            pointer = pointer.GetPositionAtOffset(pointer.GetTextRunLength(LogicalDirection.Forward));
                            pointer = pointer.GetNextContextPosition(LogicalDirection.Forward);
                            break;
                        case Underline:
                            content.Append("<u>");
                            break;
                    }

                    pointer = pointer.GetNextContextPosition(LogicalDirection.Forward);
                    break;

                case TextPointerContext.ElementEnd:
                    element = pointer.GetAdjacentElement(LogicalDirection.Forward);

                    if (element is null)
                        continue;

                    switch (element)
                    {
                        case Bold:
                            content.Append("**");
                            break;
                        case Italic:
                            content.Append('*');
                            break;
                        case List:
                            activeListStyle = null;
                            content.Append("\r\n");
                            break;
                        case Paragraph paragraph:
                            if (paragraph.TextAlignment is not TextAlignment.Left)
                                content.Append("</p>");

                            content.Append((activeListStyle is null && !ReferenceEquals(document.Blocks.LastBlock, paragraph)) ? "\r\n\r\n" : "\r\n");
                            break;
                        case Underline:
                            content.Append("</u>");
                            break;
                    }

                    pointer = pointer.GetNextContextPosition(LogicalDirection.Forward);
                    break;

                case TextPointerContext.EmbeddedElement:
                    element = pointer.GetAdjacentElement(LogicalDirection.Forward);

                    switch (element)
                    {
                        case ImageContainer img:
                            ImageEmbeds.Add(img.ToBase64());
                            if (AutomationProperties.GetName(img) is not string imgName || string.IsNullOrWhiteSpace(imgName))
                                imgName = $"Image {ImageEmbeds.Count}";
                            content.Append(CultureInfo.InvariantCulture, $"![{imgName}][img{ImageEmbeds.Count - 1}]");
                            break;
                    }

                    pointer = pointer.GetNextContextPosition(LogicalDirection.Forward);
                    break;

                case TextPointerContext.Text:
                    content.Append(pointer.GetTextInRun(LogicalDirection.Forward));
                    pointer = pointer.GetPositionAtOffset(pointer.GetTextRunLength(LogicalDirection.Forward));
                    break;

                default:
                    pointer = pointer.GetNextContextPosition(LogicalDirection.Forward);
                    break;
            }
        }

        for (int i = 0; i < ImageEmbeds.Count; i++)
            content.Append(CultureInfo.InvariantCulture, $"\r\n[img{i}]: {ImageEmbeds[i]}\r\n");

        ImageEmbeds.Clear();
        return content.ToString();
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
