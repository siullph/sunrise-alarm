using System.Windows.Media;
using System.Windows.Threading;
using SunriseAlarm.Core;
using Forms = System.Windows.Forms;

namespace SunriseAlarm;

public enum Phase
{
    Idle,
    /// <summary>Black screen, waiting for the next sunrise.</summary>
    Bedside,
    Light,
    /// <summary>The light is out and the dismiss / snooze slider is showing.</summary>
    Slider,
    Snoozed,
}

/// <summary>Decides when the light runs and moves it from phase to phase. UI thread only.</summary>
public sealed class SunriseController(Settings settings)
{
    private static readonly TimeSpan Hold = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan Snooze = TimeSpan.FromMinutes(10);
    private const double FadeOutMs = 450;

    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly LightSurface _surface = new();
    private readonly List<LightWindow> _windows = [];
    private DateTime _start, _wake, _until;
    private DateTime? _fadeOut;
    private long _phaseStarted;
    private Rgb _color;
    private bool _test;
    private long _lastFrame;

    public DisplayControl Display { get; } = new(settings);
    public Phase Phase { get; private set; }
    public event Action? Changed;

    public void Start()
    {
        _tick.Tick += (_, _) => Tick(DateTime.Now);
        _tick.Start();
        Tick(DateTime.Now);
    }

    public Upcoming? Next => Schedule.Next(settings.Alarms, DateTime.Now);

    public void StartBedside()
    {
        if (Phase != Phase.Idle) return;
        Enter(Phase.Bedside);
        Display.SetBrightness(0);
        foreach (var w in _windows) w.ShowBlack(BedsideText());
    }

    public void Test(Rgb color, double seconds = 30)
    {
        if (Phase != Phase.Idle) return;
        var now = DateTime.Now;
        StartLight(color, now, now.AddSeconds(seconds), now.AddSeconds(seconds + 5), test: true);
    }

    internal void StartLight(Rgb color, DateTime start, DateTime wake, DateTime until, bool test)
    {
        (_color, _start, _wake, _until, _test) = (color, start, wake, until, test);
        _fadeOut = null;
        _lastFrame = 0;
        Enter(Phase.Light);
        Display.ClearFilters();
        _phaseStarted = Environment.TickCount64;
        foreach (var w in _windows) w.ShowLight(_surface);
        CompositionTarget.Rendering -= Frame;
        CompositionTarget.Rendering += Frame;
    }

    /// <summary>The person moved the mouse, touched the screen or pressed a key.</summary>
    public void Touched()
    {
        if (Phase == Phase.Light)
        {
            // The first moment is skipped: switching off grayscale presses keys of its own.
            if (Environment.TickCount64 - _phaseStarted > 700) _fadeOut ??= DateTime.Now;
        }
        else if (Phase is Phase.Bedside or Phase.Snoozed)
            foreach (var w in _windows) w.ShowHint(Phase == Phase.Bedside ? BedsideText() : SnoozeText());
    }

    public void SnoozeAlarm()
    {
        if (Phase != Phase.Slider) return;
        _until = DateTime.Now + Snooze;
        Enter(Phase.Snoozed);
        Display.SetBrightness(0);
        foreach (var w in _windows) w.ShowBlack(SnoozeText());
    }

    /// <summary>Ends whatever is running and gives the display back.</summary>
    public void Finish()
    {
        CompositionTarget.Rendering -= Frame;
        if (Phase == Phase.Idle) return;
        var morning = Phase != Phase.Bedside && !_test;
        Phase = Phase.Idle;
        Display.Restore(nightLight: !morning);
        Display.Flush();
        foreach (var w in _windows) w.CloseSmoothly();
        _windows.Clear();
        Native.KeepAwake(false);
        Changed?.Invoke();
    }

    /// <summary>One window per screen, matched again whenever screens come, go or change.</summary>
    public void FitScreens()
    {
        if (Phase == Phase.Idle) return;
        var screens = Forms.Screen.AllScreens.OrderByDescending(s => s.Primary).ToList();
        while (_windows.Count > screens.Count)
        {
            _windows[^1].Close();
            _windows.RemoveAt(_windows.Count - 1);
        }
        for (var i = 0; i < screens.Count; i++)
        {
            if (i < _windows.Count)
            {
                _windows[i].Fit(screens[i].Bounds);
                continue;
            }
            var w = new LightWindow(this, primary: i == 0);
            _windows.Add(w);
            w.Fit(screens[i].Bounds);
            if (Phase == Phase.Light) w.ShowLight(_surface);
        }
    }

    internal LightWindow? PrimaryWindow => _windows.FirstOrDefault();

    internal void Tick(DateTime now)
    {
        if (Schedule.ExpireMissed(settings.Alarms, now))
        {
            settings.Save();
            Changed?.Invoke();
        }
        switch (Phase)
        {
            case Phase.Idle or Phase.Bedside:
                if (Schedule.Next(settings.Alarms, now) is { } next && next.Start <= now)
                {
                    next.Alarm.Fired(next.Wake);
                    settings.Save();
                    StartLight(next.Alarm.Color, next.Start, next.Wake, next.Wake + Hold, test: false);
                    Changed?.Invoke();
                }
                break;
            case Phase.Light when !_windows.Any(w => w.IsActive) && Native.IdleMs() < 1000
                                                                 && Environment.TickCount64 - _phaseStarted > 3000:
                // Windows kept the focus elsewhere, so the keys pressed don't reach our window.
                Touched();
                break;
            case Phase.Slider when now >= _until:
                Finish();
                break;
            case Phase.Snoozed when now >= _until:
                ShowSlider();
                break;
        }
        if (Phase != Phase.Idle)
        {
            Native.KeepAwake(true);
            foreach (var w in _windows) w.StayOnTop();
        }
    }

    private void Enter(Phase phase)
    {
        Phase = phase;
        _phaseStarted = Environment.TickCount64;
        Native.KeepAwake(true);
        FitScreens();
    }

    private void Frame(object? sender, EventArgs e)
    {
        var now = DateTime.Now;
        var ticks = Environment.TickCount64;
        // A long fade needs ten updates a second at most: each is far below one color step.
        var quick = _fadeOut != null || (_wake - _start).TotalMinutes < 2;
        if (!quick && ticks - _lastFrame < 100) return;
        _lastFrame = ticks;

        var fade = 1.0;
        if (_fadeOut is { } since)
        {
            var t = (now - since).TotalMilliseconds / FadeOutMs;
            if (t >= 1)
            {
                CompositionTarget.Rendering -= Frame;
                if (_test) Finish(); else ShowSlider();
                return;
            }
            fade = (1 - t) * (1 - t);
        }
        else if (now >= _until)
        {
            if (_test) _fadeOut = now;
            else Finish();
            return;
        }
        var f = LightRamp.Frame((now - _start) / (_wake - _start), Display.HasBacklight);
        _surface.Show(_color, f.Intensity * fade);
        if (_fadeOut == null) Display.SetBrightness(f.Backlight);
    }

    private void ShowSlider()
    {
        _until = DateTime.Now + Hold;
        Enter(Phase.Slider);
        Display.SetBrightness(20);
        foreach (var w in _windows) w.ShowSlider();
    }

    private string BedsideText() => Next is { } n
        ? $"Sunrise starts at {n.Start:t}, wake up at {n.Wake:t}"
        : "No sunrise is set";

    private string SnoozeText() => $"Snoozed until {_until:t}";
}
