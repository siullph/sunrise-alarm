using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SunriseAlarm.Core;

[JsonConverter(typeof(RgbJsonConverter))]
public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static readonly Rgb White = new(255, 255, 255);

    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";

    public static Rgb Parse(string hex)
    {
        var v = int.Parse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new Rgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    /// <summary>Approximate color of a black body (Tanner Helland's fit), as in the Android app.</summary>
    public static Rgb FromKelvin(int kelvin)
    {
        var t = Math.Clamp(kelvin, 1000, 40000) / 100.0;
        var r = t <= 66 ? 255 : 329.698727446 * Math.Pow(t - 60, -0.1332047592);
        var g = t <= 66 ? 99.4708025861 * Math.Log(t) - 161.1195681661
            : 288.1221695283 * Math.Pow(t - 60, -0.0755148492);
        var b = t >= 66 ? 255 : t <= 19 ? 0 : 138.5177312231 * Math.Log(t - 10) - 305.0447927307;
        return new Rgb(Channel(r), Channel(g), Channel(b));
    }

    /// <param name="h">Hue in degrees.</param>
    public static Rgb FromHsv(double h, double s, double v)
    {
        double F(double n)
        {
            var k = (n + h / 60) % 6;
            return 255 * (v - v * s * Math.Max(0, Math.Min(Math.Min(k, 4 - k), 1)));
        }
        return new Rgb(Channel(F(5)), Channel(F(3)), Channel(F(1)));
    }

    public (double H, double S, double V) ToHsv()
    {
        double r = R / 255.0, g = G / 255.0, b = B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var d = max - Math.Min(r, Math.Min(g, b));
        var h = d == 0 ? 0 : max == r ? (g - b) / d : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        return ((h * 60 + 360) % 360, max == 0 ? 0 : d / max, max);
    }

    /// <summary>CIE L*, 0 to 100.</summary>
    public double Lightness()
    {
        static double Lin(byte c) => c <= 10 ? c / 255.0 / 12.92 : Math.Pow((c / 255.0 + 0.055) / 1.055, 2.4);
        var y = 0.2126 * Lin(R) + 0.7152 * Lin(G) + 0.0722 * Lin(B);
        return y <= 0.008856 ? 903.3 * y : 116 * Math.Cbrt(y) - 16;
    }

    /// <summary>
    /// A color with the given hue and a chosen lightness (Material "tone", 0 to 100), so text
    /// on it has the same contrast whatever the hue is.
    /// </summary>
    public static Rgb Tone(double hue, double saturation, double tone)
    {
        double lo = 0, hi = 1;
        var c = default(Rgb);
        for (var i = 0; i < 16; i++)
        {
            var l = (lo + hi) / 2;
            var v = l + saturation * Math.Min(l, 1 - l);
            c = FromHsv(hue, v == 0 ? 0 : 2 * (1 - l / v), v);
            if (c.Lightness() < tone) lo = l; else hi = l;
        }
        return c;
    }

    private static byte Channel(double v) => (byte)Math.Clamp(Math.Round(v), 0, 255);
}

public sealed class RgbJsonConverter : JsonConverter<Rgb>
{
    public override Rgb Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
        Rgb.Parse(reader.GetString()!);

    public override void Write(Utf8JsonWriter writer, Rgb value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}
