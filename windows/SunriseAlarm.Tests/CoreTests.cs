using SunriseAlarm.Core;

namespace SunriseAlarm.Tests;

public class ScheduleTests
{
    private static readonly DateTime Night = new(2026, 12, 21, 23, 0, 0); // a Monday

    private static Alarm Make(int hour, int minute = 0, params DayOfWeek[] days)
    {
        var a = new Alarm { Hour = hour, Minute = minute, Days = [.. days] };
        a.Arm(Night);
        return a;
    }

    [Fact]
    public void OneTimeAlarmRunsTomorrowThenSwitchesOff()
    {
        var a = Make(6, 30);
        var next = Schedule.Next([a], Night)!;
        Assert.Equal(new DateTime(2026, 12, 22, 6, 30, 0), next.Wake);
        Assert.Equal(new DateTime(2026, 12, 22, 6, 0, 0), next.Start);
        a.Fired(next.Wake);
        Assert.False(a.Enabled);
        Assert.Null(Schedule.Next([a], next.Start));
    }

    [Fact]
    public void MissedOneTimeAlarmDoesNotRunADayLate()
    {
        var a = Make(6, 30);
        var later = Night.AddHours(12);
        Assert.Null(a.NextWake(later));
        Assert.True(Schedule.ExpireMissed([a], later));
        Assert.False(a.Enabled);
    }

    [Fact]
    public void RepeatingAlarmRunsEachMorningOnce()
    {
        var a = Make(7, 0, DayOfWeek.Tuesday, DayOfWeek.Friday);
        var first = a.NextWake(Night)!.Value;
        Assert.Equal(DayOfWeek.Tuesday, first.DayOfWeek);
        a.Fired(first);
        Assert.Equal(new DateTime(2026, 12, 25, 7, 0, 0), a.NextWake(first.AddMinutes(-20)));
    }

    [Fact]
    public void WeeklyAlarmFindsNextWeekAfterRunning()
    {
        var a = Make(7, 0, DayOfWeek.Tuesday);
        var first = a.NextWake(Night)!.Value;
        a.Fired(first);
        Assert.Equal(first.AddDays(7), a.NextWake(first.AddMinutes(-20)));
    }

    [Fact]
    public void EarliestStartWinsNotEarliestWake()
    {
        var a = Make(6, 0);
        a.FadeMinutes = 5;
        var b = Make(6, 10);
        b.FadeMinutes = 60;
        Assert.Same(b, Schedule.Next([a, b], Night)!.Alarm);
    }
}

public class LightTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RampRisesFromBlackToFullWithoutJumps(bool backlight)
    {
        var last = LightRamp.Frame(0, backlight);
        Assert.Equal(0, last.Intensity);
        for (var i = 1; i <= 1800; i++)
        {
            var f = LightRamp.Frame(i / 1800.0, backlight);
            Assert.InRange(f.Intensity - last.Intensity, 0, 0.003);
            Assert.InRange(f.Backlight - last.Backlight, 0, 0.3);
            last = f;
        }
        Assert.Equal(1, last.Intensity, 6);
        Assert.Equal(100, last.Backlight, 6);
    }

    [Fact]
    public void DitherAveragesToTheExactColor()
    {
        var tile = new int[Dither.Size * Dither.Size];
        Dither.Fill(tile, new Rgb(0, 0, 255), 10.25 / 255);
        Assert.Equal(10.25, tile.Average(p => p & 255), 1);
        Assert.All(tile, p => Assert.Equal(0, p >> 8 & 0xFFFF));
        Dither.Fill(tile, Rgb.White, 1);
        Assert.All(tile, p => Assert.Equal(-1, p));
        Dither.Fill(tile, Rgb.White, 0);
        Assert.All(tile, p => Assert.Equal(unchecked((int)0xFF000000), p));
    }

    [Fact]
    public void ColorsConvertBothWays()
    {
        foreach (var hex in new[] { "#0000FF", "#FF8A2B", "#12C4A0", "#FFFFFF", "#000000" })
        {
            var c = Rgb.Parse(hex);
            var (h, s, v) = c.ToHsv();
            Assert.Equal(c, Rgb.FromHsv(h, s, v));
            Assert.Equal(hex, c.ToString());
        }
        Assert.Equal(40, Rgb.Tone(220, 0.6, 40).Lightness(), 0);
    }
}

public class NightLightTests
{
    private static byte[] Off()
    {
        var d = Enumerable.Range(0, 41).Select(i => (byte)i).ToArray();
        d[18] = 0x13;
        return d;
    }

    [Fact]
    public void TurnsOnAndOffAgain()
    {
        var on = NightLightBlob.With(Off(), true)!;
        Assert.Equal(43, on.Length);
        Assert.True(NightLightBlob.IsOn(on));
        var off = NightLightBlob.With(on, false)!;
        Assert.False(NightLightBlob.IsOn(off));
        Assert.Equal(Off()[15..], off[15..]);
        Assert.Equal(12, off[10]);
    }

    [Fact]
    public void LeavesUnknownFormatsAlone()
    {
        Assert.Null(NightLightBlob.With(null, false));
        Assert.Null(NightLightBlob.With(new byte[60], false));
    }
}

public class SettingsTests
{
    [Fact]
    public void SurvivesReloadAndCorruption()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "settings.json");
        var s = Settings.Load(path);
        s.Colors.Add(new ColorSlot { Name = "Blue", Color = Rgb.Parse("#0000FF") });
        s.SaveAlarm(new Alarm { Hour = 6, Days = [DayOfWeek.Monday], Color = Rgb.Parse("#0000FF") });
        var back = Settings.Load(path);
        Assert.Equal("#0000FF", back.Alarms.Single().Color.ToString());
        Assert.Equal(1, back.Alarms[0].Id);
        Assert.Equal(2, back.NextId);
        File.WriteAllText(path, "{nope");
        Assert.Empty(Settings.Load(path).Alarms);
        Assert.True(File.Exists(path + ".bad"));
    }
}
