namespace SylverInk.Visuals;

internal static class Themes
{
    internal static Theme Berry { get; } = new(
        name: Strings.Label_Berry!,
        accentBg: BrushFromBytes("B01366"),
        accentFg: BrushFromBytes("18DE61"),
        listBg: BrushFromBytes("150318"),
        listFg: BrushFromBytes("FEF7FB"),
        menuBg: BrushFromBytes("300C19"),
        menuFg: BrushFromBytes("E4DAFC"),
        selectBg: BrushFromBytes("B01366"),
        selectFg: BrushFromBytes("FEF7FB"));

    internal static Theme Catppuccin_Latte { get; } = new(
        name: Strings.Label_CatppuccinLatte!,
        accentBg: BrushFromBytes("EFF1F5"),
        accentFg: BrushFromBytes("1E66F5"),
        listBg: BrushFromBytes("DCE0E8"),
        listFg: BrushFromBytes("4C4F69"),
        menuBg: BrushFromBytes("CCD0DA"),
        menuFg: BrushFromBytes("6C6F85"),
        selectBg: BrushFromBytes("7C7F93"),
        selectFg: BrushFromBytes("EFF1F5"));

    internal static Theme Catppuccin_Mocha { get; } = new(
        name: Strings.Label_CatppuccinMocha!,
        accentBg: BrushFromBytes("1E1E2E"),
        accentFg: BrushFromBytes("89B4FA"),
        listBg: BrushFromBytes("11111B"),
        listFg: BrushFromBytes("CDD6F4"),
        menuBg: BrushFromBytes("313244"),
        menuFg: BrushFromBytes("A6ADC8"),
        selectBg: BrushFromBytes("9399B2"),
        selectFg: BrushFromBytes("1E1E2E"));

    internal static Theme HighContrast { get; } = new(
        name: Strings.Label_HighContrast!,
        accentBg: BrushFromBytes("000000"),
        accentFg: BrushFromBytes("00FFFF"),
        listBg: BrushFromBytes("1E1E1E"),
        listFg: BrushFromBytes("FFFFFF"),
        menuBg: BrushFromBytes("121212"),
        menuFg: BrushFromBytes("FFFFFF"),
        selectBg: BrushFromBytes("FFFFFF"),
        selectFg: BrushFromBytes("1E1E1E"));

    internal static Theme Ice { get; } = new(
        name: Strings.Label_Ice!,
        accentBg: BrushFromBytes("E0FFFF"),
        accentFg: BrushFromBytes("0000DD"),
        listBg: BrushFromBytes("F4FFFA"),
        listFg: BrushFromBytes("000044"),
        menuBg: BrushFromBytes("FDFFFF"),
        menuFg: BrushFromBytes("000011"),
        selectBg: BrushFromBytes("0000DD"),
        selectFg: BrushFromBytes("E0FFFF"));

    internal static Theme Manila { get; } = new(
        name: Strings.Label_Manila!,
        accentBg: BrushFromBytes("EEE8AA"),
        accentFg: BrushFromBytes("0000FF"),
        listBg: BrushFromBytes("FFFFFF"),
        listFg: BrushFromBytes("000000"),
        menuBg: BrushFromBytes("F5F5DC"),
        menuFg: BrushFromBytes("262626"),
        selectBg: BrushFromBytes("EEE8AA"),
        selectFg: BrushFromBytes("000000"));

    internal static Theme Default => Manila;
    internal static ICollection<Theme> ThemeCollection { get; } = [Berry, Catppuccin_Latte, Catppuccin_Mocha, HighContrast, Ice, Manila];

    internal static Theme GetTheme(string name)
    {
        foreach (Theme theme in ThemeCollection)
        {
            if (theme.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                return theme;
        }

        return Default;
    }
}
