namespace SunriseAlarm.Core;

/// <param name="Intensity">Color strength, 0 (black) to 1 (full color), gamma encoded.</param>
/// <param name="Backlight">Windows brightness level, 0 to 100.</param>
public readonly record struct LightFrame(double Intensity, double Backlight);

/// <summary>
/// The shape of a sunrise. First the color rises out of black at the lowest backlight, then
/// the backlight rises. Without a controllable backlight the color takes the whole fade.
/// </summary>
public static class LightRamp
{
    private const double ColorEnd = 0.45;

    public static LightFrame Frame(double progress, bool hasBacklight)
    {
        var p = Math.Clamp(progress, 0, 1);
        if (!hasBacklight) return new LightFrame(Smooth(p), 100);
        // Slower at the bottom, where one brightness step is a bigger change to the eye.
        var level = Math.Pow(Smooth((p - ColorEnd) / (1 - ColorEnd)), 1.6);
        return new LightFrame(Smooth(p / ColorEnd), 100 * level);
    }

    /// <summary>Mostly linear, with a short ease at each end so the speed never jumps.</summary>
    private static double Smooth(double x)
    {
        var c = Math.Clamp(x, 0, 1);
        return 0.75 * c + 0.25 * c * c * (3 - 2 * c);
    }
}

/// <summary>
/// Fills a tile with a color that falls between two 8-bit steps by mixing pixels of both.
/// Each pixel changes at its own moment, so a slow fade has no visible steps.
/// </summary>
public static class Dither
{
    public const int Size = 256;
    private static readonly float[] Threshold = BuildThreshold();

    /// <param name="bgra">Size * Size pixels, 0xAARRGGBB.</param>
    public static void Fill(int[] bgra, Rgb color, double intensity)
    {
        var i = (float)Math.Clamp(intensity, 0, 1);
        float r = color.R * i, g = color.G * i, b = color.B * i;
        for (var n = 0; n < bgra.Length; n++)
        {
            var t = Threshold[n];
            bgra[n] = unchecked((int)0xFF000000) | (int)(r + t) << 16 | (int)(g + t) << 8 | (int)(b + t);
        }
    }

    private static float[] BuildThreshold()
    {
        var result = new float[Size * Size];
        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
        {
            // Interleaved gradient noise: evenly spread, with no visible pattern. In [0, 1).
            var v = 52.9829189 * Frac(0.06711056 * x + 0.00583715 * y);
            result[y * Size + x] = Math.Min((float)Frac(v), 0.999f);
        }
        return result;
    }

    private static double Frac(double v) => v - Math.Floor(v);
}
