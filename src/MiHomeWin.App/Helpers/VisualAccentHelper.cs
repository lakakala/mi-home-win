using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace MiHomeWin.App.Helpers;

public static class VisualAccentHelper
{
    public static Color ParseHexColor(string hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        hex = hex.TrimStart('#');
        try
        {
            if (hex.Length == 6)
            {
                return Color.FromArgb(
                    255,
                    Convert.ToByte(hex[..2], 16),
                    Convert.ToByte(hex[2..4], 16),
                    Convert.ToByte(hex[4..6], 16));
            }
            if (hex.Length == 8)
            {
                return Color.FromArgb(
                    Convert.ToByte(hex[..2], 16),
                    Convert.ToByte(hex[2..4], 16),
                    Convert.ToByte(hex[4..6], 16),
                    Convert.ToByte(hex[6..8], 16));
            }
        }
        catch
        {
            // Ignore malformed hex and use fallback
        }
        return fallback;
    }

    public static SolidColorBrush GetAccentBrush(string accentGroup, bool isDark)
    {
        var hex = (accentGroup, isDark) switch
        {
            ("Lighting", false) => "#F59E0B",
            ("Lighting", true) => "#FBBF24",
            ("Climate", false) => "#3B82F6",
            ("Climate", true) => "#60A5FA",
            ("Curtain", false) => "#6366F1",
            ("Curtain", true) => "#818CF8",
            ("Security", false) => "#EF4444",
            ("Security", true) => "#F87171",
            (_, false) => "#28C4A0",
            (_, true) => "#34D4AE"
        };
        return new SolidColorBrush(ParseHexColor(hex, Colors.MediumAquamarine));
    }

    public static SolidColorBrush GetSoftAccentBrush(string accentGroup, bool isDark)
    {
        var hex = (accentGroup, isDark) switch
        {
            ("Lighting", false) => "#FFF5E0",
            ("Lighting", true) => "#332814",
            ("Climate", false) => "#EAF3FF",
            ("Climate", true) => "#16263C",
            ("Curtain", false) => "#EEF0FF",
            ("Curtain", true) => "#20223E",
            ("Security", false) => "#FEECEB",
            ("Security", true) => "#351B1E",
            (_, false) => "#E6F7F3",
            (_, true) => "#16332D"
        };
        return new SolidColorBrush(ParseHexColor(hex, Colors.Transparent));
    }

    /// <summary>
    /// Converts a Kelvin color temperature (2700K warm amber -> 6500K crisp daylight) to a pleasing RGB color for light previews.
    /// </summary>
    public static Color KelvinToPreviewColor(int kelvin)
    {
        var t = Math.Clamp((kelvin - 2700.0) / (6500.0 - 2700.0), 0.0, 1.0);
        byte r = (byte)Math.Round(255 - t * 38);   // 255 -> 217
        byte g = (byte)Math.Round(190 + t * 50);   // 190 -> 240
        byte b = (byte)Math.Round(105 + t * 150);  // 105 -> 255
        return Color.FromArgb(255, r, g, b);
    }

    public static bool IsDarkTheme(FrameworkElement element)
    {
        return element.ActualTheme == ElementTheme.Dark;
    }

    public static Brush GetThemeBrush(FrameworkElement scope, string resourceKey)
    {
        var themeKey = scope.ActualTheme == ElementTheme.Dark ? "Dark" : "Light";

        foreach (var dict in Application.Current.Resources.MergedDictionaries)
        {
            if (dict.ThemeDictionaries.TryGetValue(themeKey, out var themeObj) &&
                themeObj is ResourceDictionary themeDict &&
                themeDict.TryGetValue(resourceKey, out var val) &&
                val is Brush brush)
            {
                return brush;
            }
        }

        if (Application.Current.Resources.TryGetValue(resourceKey, out var fallback) && fallback is Brush fbBrush)
        {
            return fbBrush;
        }

        return new SolidColorBrush(Colors.Transparent);
    }

    public static Geometry? ResolveIconGeometry(string iconKey)
    {
        if (Application.Current.Resources.TryGetValue(iconKey, out var raw) && raw is string pathData)
        {
            return (Geometry)Microsoft.UI.Xaml.Markup.XamlBindingHelper.ConvertValue(typeof(Geometry), pathData);
        }
        return null;
    }
}
