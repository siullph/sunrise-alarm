namespace SunriseAlarm.Core;

/// <summary>
/// Windows has no API for Night Light. Its on/off state is an undocumented registry blob:
/// byte 18 is 0x15 with two extra bytes (10 00) at 23 when on, and 0x13 without them when
/// off. Anything that doesn't look exactly like that is left alone.
/// </summary>
public static class NightLightBlob
{
    private const int Flag = 18, Extra = 23;

    public static bool? IsOn(byte[]? data) => data switch
    {
        { Length: 43 } when data[Flag] == 0x15 && data[Extra] == 0x10 && data[Extra + 1] == 0 => true,
        { Length: 41 } when data[Flag] == 0x13 => false,
        _ => null,
    };

    /// <summary>The blob for the wanted state, or null if the format isn't recognized.</summary>
    public static byte[]? With(byte[]? data, bool on)
    {
        if (IsOn(data) is not { } current) return null;
        if (current == on) return data;
        byte[] result = on
            ? [.. data![..Extra], 0x10, 0x00, .. data[Extra..]]
            : [.. data![..Extra], .. data[(Extra + 2)..]];
        result[Flag] = on ? (byte)0x15 : (byte)0x13;
        // Bump the timestamp, or Windows ignores the write.
        for (var i = 10; i < 15; i++)
        {
            if (result[i] == 0xFF) continue;
            result[i]++;
            break;
        }
        return result;
    }
}
