using System.Globalization;

namespace SylverInk.Visuals;

/// <summary>
/// Helper functions serving visual tree and Drawing type-conversion needs.
/// </summary>
internal static class VisualUtils
{
    internal const float RsRGB = 0.2126f;
    internal const float GsRGB = 0.7152f;
    internal const float BsRGB = 0.0722f;
    internal const float AsRGB = 1.0f;

    /// <summary>
    /// Parses an RGB or ARGB hex code into a SolidColorBrush object. This function is well-behaved for user interaction purposes, i.e. it will return a default value if the hex code is formatted incorrectly as opposed to throwing an exception.
    /// </summary>
    /// <returns>A SolidColorBrush encoding the provided hex code (or Brushes.Transparent if the data was invalid).</returns>
    internal static SolidColorBrush BrushFromBytes(string data)
    {
        if (data.StartsWith('#'))
            data = data[1..];

        if (data.Length == 6)
            data = "FF" + data;

        if (data.Length != 8)
            return Brushes.Transparent;

        try
        {
            return new(new()
            {
                A = byte.Parse(data[..2], NumberStyles.HexNumber, NumberFormatInfo.InvariantInfo),
                R = byte.Parse(data[2..4], NumberStyles.HexNumber, NumberFormatInfo.InvariantInfo),
                G = byte.Parse(data[4..6], NumberStyles.HexNumber, NumberFormatInfo.InvariantInfo),
                B = byte.Parse(data[6..8], NumberStyles.HexNumber, NumberFormatInfo.InvariantInfo)
            });
        }
        catch (Exception e)
        {
            App.LogException(e);
            return Brushes.Transparent;
        }
    }

    /// <summary>
    /// Formats a Brush object as a string of characters representing an RGB or ARGB hex code.
    /// </summary>
    /// <returns>A string-encoded RGB hex code, or (iff the brush had an alpha value not equal to 1.0) a string-encoded ARGB hex code.</returns>
    internal static string BytesFromBrush(Brush? brush, bool alpha = true)
    {
        if (brush is not SolidColorBrush scb)
            return string.Empty;

        if (!alpha || $"{scb.Color.A}" is "FF")
            return $"{scb?.Color.R:X2}{scb?.Color.G:X2}{scb?.Color.B:X2}";

        return $"{scb?.Color.A:X2}{scb?.Color.R:X2}{scb?.Color.G:X2}{scb?.Color.B:X2}";
    }

    internal static Brush? Deluminate(Brush? brush)
    {
        if (brush is not SolidColorBrush scb)
            return null;

        var hsv = HSVFromRGB(scb);
        var H = (hsv >> 16) & 0xFF;
        var S = hsv >> 8 & 0xFF;
        var V = hsv & 0xFF;

        if (V > 127)
            V = (uint)(V * 0.7);
        else
            V = (uint)(V / 0.7);

        hsv = (H << 16) + (S << 8) + V;
        return HSVToRGB(hsv);
    }

    internal static Brush? Desaturate(Brush? brush)
    {
        if (brush is not SolidColorBrush scb)
            return null;

        var hsv = HSVFromRGB(scb);
        var H = (hsv >> 16) & 0xFF;
        var S = hsv >> 8 & 0xFF;
        var V = hsv & 0xFF;

        if (V > 127)
            V = (uint)(V * 0.6);
        else
            V = (uint)(V / 0.6);

        S = (uint)(S * 0.2);
        hsv = (H << 16) + (S << 8) + V;
        return HSVToRGB(hsv);
    }

    internal static T? FindVisualChildByName<T>(DependencyObject? parent, string name) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);

            if (child is T typedChild && name.Equals(child.GetValue(FrameworkElement.NameProperty) as string, StringComparison.Ordinal))
                return typedChild;

            if (FindVisualChildByName<T>(child, name) is T result)
                return result;
        }

        return null;
    }

    internal static IEnumerable<T> FindVisualChildren<T>(DependencyObject parent) where T : DependencyObject
    {
        if (parent is null)
            yield break;

        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);

            if (child is T t)
                yield return t;

            foreach (T childOfChild in FindVisualChildren<T>(child))
                yield return childOfChild;
        }
    }

    private static double GetChannelFromLuminance(double linear)
    {
        linear = Math.Clamp(linear, 0.0, 1.0);
        return linear <= 0.0031308
            ? linear * 12.92
            : 1.055 * Math.Pow(linear, 1.0 / 2.4) - 0.055;
    }

    private static double GetChannelLuminance(double channel) => channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);

    internal static double GetRelativeLuminance(Color color)
    {
        const double i = 1.0 / 255.0;
        return RsRGB * GetChannelLuminance(color.R * i)
             + GsRGB * GetChannelLuminance(color.G * i)
             + BsRGB * GetChannelLuminance(color.B * i);
    }

    internal static uint HSVFromRGB(SolidColorBrush brush)
    {
        const double fInv = 1.0 / 255.0;
        var (r_, g_, b_) = (brush.Color.R * fInv, brush.Color.G * fInv, brush.Color.B * fInv);
        var Cmax = Math.Max(r_, Math.Max(g_, b_));
        var Cmin = Math.Min(r_, Math.Min(g_, b_));
        var delta = Cmax - Cmin;
        var _h = 0.0;
        var _s = Cmax == 0.0 ? 0.0 : (delta / Cmax);
        var _v = Cmax;
        if (delta != 0.0)
        {
            delta = 60.0 / delta;
            if (Cmax == r_)
                _h = (delta * (g_ - b_)) + 360.0;
            else if (Cmax == g_)
                _h = (delta * (b_ - r_)) + 120.0;
            else if (Cmax == b_)
                _h = (delta * (r_ - g_)) + 240.0;
        }
        var H = (uint)(_h % 360.0 * 0.7083333333);
        var S = (uint)(_s * 255.0);
        var V = (uint)(_v * 255.0);
        return (H << 16) + (S << 8) + V;
    }

    internal static SolidColorBrush HSVToRGB(uint hsv)
    {
        var H = ((hsv >> 16) & 0xFF) / 0.7083333333;
        var S = (hsv >> 8 & 0xFF) / 255.0;
        var V = (hsv & 0xFF) / 255.0;
        var C = V * S;
        var m = V - C;
        var X = C * (1.0 - Math.Abs((H / 60.0 % 2.0) - 1.0));
        var (r_, g_, b_) = H switch
        {
            < 60.0 => (C, X, 0.0),
            < 120.0 => (X, C, 0.0),
            < 180.0 => (0.0, C, X),
            < 240.0 => (0.0, X, C),
            < 300.0 => (X, 0.0, C),
            < 360.0 => (C, 0.0, X),
            _ => (0.0, 0.0, 0.0)
        };
        var (R, G, B) = (r_ + m, g_ + m, b_ + m);
        return new(new()
        {
            R = (byte)(R * 255.0),
            G = (byte)(G * 255.0),
            B = (byte)(B * 255.0),
            A = 255
        });
    }

    internal static Color SetLuminance(Color color, double target, bool lighten)
    {
        double r = GetChannelLuminance(color.R / 255.0);
        double g = GetChannelLuminance(color.G / 255.0);
        double b = GetChannelLuminance(color.B / 255.0);
        double L = RsRGB * r + GsRGB * g + BsRGB * b;

        double t;
        if (lighten)
        {
            if (L >= 1.0) return color;
            t = Math.Clamp((target - L) / (1.0 - L), 0.0, 1.0);
        }
        else
        {
            if (L <= 0.0) return color;
            t = Math.Clamp(1.0 - target / L, 0.0, 1.0);
        }

        double r2 = lighten ? r + t * (1.0 - r) : r * (1.0 - t);
        double g2 = lighten ? g + t * (1.0 - g) : g * (1.0 - t);
        double b2 = lighten ? b + t * (1.0 - b) : b * (1.0 - t);

        return Color.FromArgb(
            color.A,
            (byte)Math.Round(GetChannelFromLuminance(r2) * 255.0),
            (byte)Math.Round(GetChannelFromLuminance(g2) * 255.0),
            (byte)Math.Round(GetChannelFromLuminance(b2) * 255.0));
    }

    internal static void SwitchTheme(Theme theme)
    {
        using ContextFreeze _ = new(Settings);

        Settings.HighContrast = theme.Name.Equals(Strings.Label_HighContrast, StringComparison.OrdinalIgnoreCase);

        Settings.AccentBackground = theme.AccentBackground;
        Settings.AccentForeground = theme.AccentForeground;
        Settings.ListBackground = theme.ListBackground;
        Settings.ListForeground = theme.ListForeground;
        Settings.MenuBackground = theme.MenuBackground;
        Settings.MenuForeground = theme.MenuForeground;
        Settings.SelectionBackground = theme.SelectionBackground;
        Settings.SelectionForeground = theme.SelectionForeground;
    }
}
