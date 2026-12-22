using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using SunriseAlarm.Core;

namespace SunriseAlarm;

/// <summary>Material You palette grown from the Windows accent color, in light or dark mode.</summary>
public static class Theme
{
    public static void Apply(Application app)
    {
        var light = Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "AppsUseLightTheme", 1) is int and not 0;
        Fill(app.Resources, light);
    }

    public static void Fill(ResourceDictionary target, bool light)
    {
        var (hue, saturation) = Accent();
        var strong = saturation * 0.75;
        void Set(string key, double sat, double lightTone, double darkTone) => target[key] =
            Brush(Rgb.Tone(hue, sat, light ? lightTone : darkTone));

        Set("Back", 0.12, 97, 7);
        Set("Card", 0.14, 92.5, 12);
        Set("CardHigh", 0.14, 87, 20);
        Set("Text", 0.10, 11, 91);
        Set("TextDim", 0.10, 38, 74);
        Set("Outline", 0.10, 52, 56);
        Set("Primary", strong, 40, 80);
        Set("OnPrimary", strong, 100, 18);
        Set("PrimaryContainer", strong, 89, 28);
        Set("OnPrimaryContainer", strong, 12, 91);
        target["Error"] = Brush(Rgb.Parse(light ? "#BA1A1A" : "#FFB4AB"));
    }

    public static SolidColorBrush Brush(Rgb c)
    {
        var b = new SolidColorBrush(ToColor(c));
        b.Freeze();
        return b;
    }

    public static Color ToColor(Rgb c) => Color.FromRgb(c.R, c.G, c.B);

    private static (double Hue, double Saturation) Accent()
    {
        // 0xAABBGGRR
        var v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "AccentColor", null);
        if (v is not int abgr) return (22, 0.6);
        var (h, s, _) = new Rgb((byte)abgr, (byte)(abgr >> 8), (byte)(abgr >> 16)).ToHsv();
        return (h, Math.Min(s, 0.8));
    }
}
