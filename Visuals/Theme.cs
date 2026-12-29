namespace SylverInk.Visuals;

/// <summary>
/// A predefined set of Brush objects that may be selected by the user in the Settings menu.
/// </summary>
public sealed class Theme(string name,
    Brush accentBg, Brush accentFg,
    Brush listBg, Brush listFg,
    Brush menuBg, Brush menuFg,
    Brush selectBg, Brush selectFg)
{

    internal Brush AccentBackground { get; } = accentBg;
    internal Brush AccentForeground { get; } = accentFg;
    internal Brush ListBackground { get; } = listBg;
    internal Brush ListForeground { get; } = listFg;
    internal Brush MenuBackground { get; } = menuBg;
    internal Brush MenuForeground { get; } = menuFg;
    internal Brush SelectionBackground { get; } = selectBg;
    internal Brush SelectionForeground { get; } = selectFg;
    internal string Name { get; } = name;

    public override string ToString() => Name;
}
