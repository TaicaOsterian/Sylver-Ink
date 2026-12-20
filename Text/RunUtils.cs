namespace SylverInk.Text;

internal static class RunUtils
{
    internal static bool BrushesEqual(Brush? a, Brush? b)
    {
        if (ReferenceEquals(a, b))
            return true;

        if (a == null || b == null)
            return false;

        if (a is SolidColorBrush sa && b is SolidColorBrush sb)
            return sa.Color == sb.Color && sa.Opacity == sb.Opacity;

        return a.Equals(b);
    }

    internal static void MergeAdjacentRuns(FlowDocument document)
    {
        var snapshot = new List<Block>();

        try
        {
            foreach (Block block in document.Blocks)
                snapshot.Add(block);

            foreach (Block block in snapshot)
                ProcessBlock(block);
        }
        catch (InvalidOperationException)
        {
            return;
        }
        catch (Exception ex)
        {
            App.LogException(ex);
            return;
        }
        finally
        {
            snapshot.Clear();
        }
    }

    private static void MergeInlines(InlineCollection inlines)
    {
        var snapshot = new List<Inline>();

        try
        {
            foreach (Inline inline in inlines)
                snapshot.Add(inline);

            Run? previousRun = null;

            foreach (Inline inline in snapshot)
            {
                if (inline is Run currentRun)
                {
                    if (previousRun != null && SameRunFormatting(previousRun, currentRun))
                    {
                        previousRun.Text += currentRun.Text;
                        inlines.Remove(currentRun);
                    }
                    else
                    {
                        previousRun = currentRun;
                    }
                }
                else
                {
                    previousRun = null;

                    if (inline is Span span)
                        MergeInlines(span.Inlines);
                }
            }
        }
        catch (InvalidOperationException)
        {
            return;
        }
        catch (Exception ex)
        {
            App.LogException(ex);
            return;
        }
        finally
        {
            snapshot.Clear();
        }
    }

    private static void ProcessBlock(Block block)
    {
        switch (block)
        {
            case Paragraph paragraph:
                MergeInlines(paragraph.Inlines);
                break;

            case List list:
                foreach (ListItem item in list.ListItems)
                    foreach (Block child in item.Blocks)
                        ProcessBlock(child);
                break;
        }
    }

    private static bool SameRunFormatting(Run a, Run b)
    {
        return Equals(a.FontFamily, b.FontFamily)
            && a.FontSize == b.FontSize
            && a.FontStyle == b.FontStyle
            && a.FontWeight == b.FontWeight
            && a.FontStretch == b.FontStretch
            && BrushesEqual(a.Background, b.Background)
            && BrushesEqual(a.Foreground, b.Foreground)
            && TextDecorationsEqual(a.TextDecorations, b.TextDecorations)
            && a.BaselineAlignment == b.BaselineAlignment;
    }

    internal static bool TextDecorationsEqual(TextDecorationCollection a, TextDecorationCollection b)
    {
        if (ReferenceEquals(a, b))
            return true;

        if (a == null || b == null || a.Count != b.Count)
            return false;

        for (int i = 0; i < a.Count; i++)
        {
            if (a[i].Location != b[i].Location)
                return false;

            if (a[i].PenOffset != b[i].PenOffset)
                return false;
        }

        return true;
    }
}
