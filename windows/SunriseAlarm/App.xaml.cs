using System.IO;
using System.Windows;
using Microsoft.Win32;
using SunriseAlarm.Core;
using Forms = System.Windows.Forms;

namespace SunriseAlarm;

public partial class App : Application
{
    private const string ShowSignal = @"Local\SunriseAlarm.Show";
    public static readonly string DataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SunriseAlarm");

    private Mutex? _single;
    private Forms.NotifyIcon? _tray;
    private SunriseController _controller = null!;
    private MainWindow _main = null!;
    private bool _toldAboutTray;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var selfTest = Array.IndexOf(e.Args, "--selftest");
        var folder = selfTest >= 0 ? Path.GetFullPath(e.Args[selfTest + 1]) : DataFolder;
        if (selfTest < 0 && !TakeSingleInstance()) return;

        Theme.Apply(this);
        var settings = Settings.Load(Path.Combine(folder, "settings.json"));
        _controller = new SunriseController(settings);
        _controller.Display.Restore(nightLight: true); // left over from a crash or power cut
        _main = new MainWindow(settings, _controller);

        DispatcherUnhandledException += (_, a) =>
        {
            Log(a.Exception);
            _controller.Finish();
        };
        SessionEnding += (_, _) => _controller.Finish();
        SystemEvents.UserPreferenceChanged += (_, _) => Dispatcher.BeginInvoke(() => Theme.Apply(this));
        SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.BeginInvoke(_controller.FitScreens);

        if (selfTest >= 0)
        {
            _ = SelfTest.Run(folder, settings, _controller, _main);
            return;
        }

        _controller.Start();
        AddTray();
        if (!e.Args.Contains("--tray")) ShowMain();
    }

    public static void Log(Exception ex)
    {
        try
        {
            Directory.CreateDirectory(DataFolder);
            File.AppendAllText(Path.Combine(DataFolder, "error.log"), $"{DateTime.Now:s} {ex}\n");
        }
        catch (IOException) { }
    }

    /// <summary>A second launch only brings the first one's window forward.</summary>
    private bool TakeSingleInstance()
    {
        _single = new Mutex(true, @"Local\SunriseAlarm", out var first);
        var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSignal);
        if (!first)
        {
            show.Set();
            Shutdown();
            return false;
        }
        ThreadPool.RegisterWaitForSingleObject(show, (_, _) => Dispatcher.BeginInvoke(ShowMain), null, -1, false);
        return true;
    }

    private void ShowMain()
    {
        _main.Show();
        _main.WindowState = WindowState.Normal;
        _main.Activate();
    }

    private void AddTray()
    {
        using var icon = GetResourceStream(new Uri("app.ico", UriKind.Relative))!.Stream;
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open Sunrise Alarm", null, (_, _) => ShowMain());
        menu.Items.Add("Start bedside mode", null, (_, _) => _controller.StartBedside());
        menu.Items.Add("Exit", null, (_, _) =>
        {
            _controller.Finish();
            _tray!.Visible = false;
            Shutdown();
        });
        _tray = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(icon, Forms.SystemInformation.SmallIconSize),
            Text = "Sunrise Alarm",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.MouseClick += (_, a) => { if (a.Button == Forms.MouseButtons.Left) ShowMain(); };
        _main.HiddenToTray += () =>
        {
            if (_toldAboutTray) return;
            _toldAboutTray = true;
            _tray.ShowBalloonTip(4000, "Sunrise Alarm is still running",
                "It waits here in the tray. Start bedside mode before you go to sleep.", Forms.ToolTipIcon.None);
        };
    }
}
