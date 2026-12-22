namespace SunriseAlarm.Core;

public sealed class Alarm
{
    public int Id { get; set; }
    public int Hour { get; set; } = 7;
    public int Minute { get; set; }
    public int FadeMinutes { get; set; } = 30;

    /// <summary>Repeat days. Empty means the alarm runs once, at <see cref="OnceAt"/>.</summary>
    public List<DayOfWeek> Days { get; set; } = [];

    public bool Enabled { get; set; } = true;

    /// <summary>The one morning a non-repeating alarm is for, so a missed one never runs a day late.</summary>
    public DateTime? OnceAt { get; set; }

    /// <summary>Wake-up time of the last sunrise started, so no morning runs twice.</summary>
    public DateTime LastFiredWake { get; set; }

    public Rgb Color { get; set; } = Rgb.White;

    /// <summary>Call after the time or days change, or when the alarm is switched on.</summary>
    public void Arm(DateTime now)
    {
        LastFiredWake = default;
        OnceAt = null;
        if (Days.Count > 0) return;
        var today = now.Date.AddHours(Hour).AddMinutes(Minute);
        OnceAt = today > now ? today : today.AddDays(1);
    }

    public DateTime? NextWake(DateTime now)
    {
        if (!Enabled) return null;
        if (Days.Count == 0) return OnceAt > now && OnceAt != LastFiredWake ? OnceAt : null;
        for (var i = 0; i <= 8; i++)
        {
            var wake = now.Date.AddDays(i).AddHours(Hour).AddMinutes(Minute);
            if (wake > now && wake != LastFiredWake && Days.Contains(wake.DayOfWeek)) return wake;
        }
        return null;
    }

    /// <summary>Records that the sunrise for <paramref name="wake"/> started.</summary>
    public void Fired(DateTime wake)
    {
        LastFiredWake = wake;
        if (Days.Count == 0) Enabled = false;
    }

    public Alarm Copy()
    {
        var c = (Alarm)MemberwiseClone();
        c.Days = [.. Days];
        return c;
    }
}

public sealed record Upcoming(Alarm Alarm, DateTime Start, DateTime Wake);

public static class Schedule
{
    /// <summary>The sunrise that starts first, or null when none is set.</summary>
    public static Upcoming? Next(IEnumerable<Alarm> alarms, DateTime now) => alarms
        .Select(a => (a, wake: a.NextWake(now)))
        .Where(x => x.wake != null)
        .Select(x => new Upcoming(x.a, x.wake!.Value.AddMinutes(-x.a.FadeMinutes), x.wake.Value))
        .OrderBy(u => u.Start)
        .FirstOrDefault();

    /// <summary>Switches off one-time alarms whose morning passed while the PC was asleep or off.</summary>
    public static bool ExpireMissed(IEnumerable<Alarm> alarms, DateTime now)
    {
        var changed = false;
        foreach (var a in alarms.Where(a => a.Enabled && a.Days.Count == 0 && !(a.OnceAt > now)))
        {
            a.Enabled = false;
            changed = true;
        }
        return changed;
    }
}
