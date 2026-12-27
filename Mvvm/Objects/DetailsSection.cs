using System.Windows.Controls.Primitives;

namespace SylverInk.Mvvm.Objects;

internal sealed class DetailsSection : Section
{
    private readonly List<Block> _contentBlocks = [];
    private bool _isExpanded;
    private readonly ToggleButton _toggle;

    public List<Block> ContentBlocks => _contentBlocks;
    public string SummaryText { get; }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value)
                return;

            _isExpanded = value;
            _toggle.IsChecked = value;
            UpdateVisualState();
        }
    }

    public DetailsSection(string summary, IEnumerable<Block> children, bool isExpanded = false)
    {
        SummaryText = summary;
        ContentBlocks.AddRange(children);

        _toggle = new ToggleButton
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Content = $"▶ {summary}",
            Cursor = Cursors.Hand,
            IsChecked = isExpanded,
            Padding = new Thickness(0),
            Style = Application.Current?.TryFindResource("ToggleButtonStyle") as Style,
        };

        _toggle.Checked += (_, _) => IsExpanded = true;
        _toggle.Unchecked += (_, _) => IsExpanded = false;

        var headerParagraph = new Paragraph(new InlineUIContainer(_toggle))
        {
            Margin = new Thickness(0, 4, 0, 4)
        };

        Blocks.Add(headerParagraph);

        _isExpanded = isExpanded;
        UpdateVisualState();
    }

    private void UpdateVisualState()
    {
        _toggle.Content = $"{(_isExpanded ? "▼" : "▶")} {SummaryText}";

        while (Blocks.Count > 1)
            Blocks.Remove(Blocks.LastBlock);

        if (_isExpanded)
        {
            foreach (var block in ContentBlocks)
                Blocks.Add(block);
        }
    }
}
