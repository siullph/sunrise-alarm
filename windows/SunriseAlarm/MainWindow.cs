using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using SunriseAlarm.Core;
using Forms = System.Windows.Forms;

namespace SunriseAlarm;

public sealed class MainWindow : Window
{
    private const string RunKey = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run";

    private readonly Settings _settings;
    private readonly SunriseController _controller;
    private readonly StackPanel _list = new() { Margin = new Thickness(20, 8, 20, 96), MaxWidth = 620 };
    private readonly Grid _root = new();
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromSeconds(20) };
    private string _shown = "";

    /// <summary>The window was closed while the app keeps waiting in the tray.</summary>
    public event Action? HiddenToTray;

    public MainWindow(Settings settings, SunriseController controller)
    {
        _settings = settings;
        _controller = controller;
        Title = "Sunrise Alarm";
        Icon = BitmapFrame.Create(new Uri("pack://application:,,,/app.ico"));
        Width = 500;
        Height = 780;
        MinWidth = 420;
        MinHeight = 480;
        FontFamily = Ui.Font;
        UseLayoutRounding = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SetResourceReference(BackgroundProperty, "Back");

        var add = Ui.Button("+  New alarm", () => Edit(null));
        add.HorizontalAlignment = HorizontalAlignment.Right;
        add.VerticalAlignment = VerticalAlignment.Bottom;
        add.Margin = new Thickness(24);
        add.Padding = new Thickness(24, 16, 24, 16);
        _root.Children.Add(new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        _root.Children.Add(add);
        Content = _root;

        _controller.Changed += Rebuild;
        _refresh.Tick += (_, _) => { if (IsVisible && Summary() != _shown) Rebuild(); };
        _refresh.Start();
        KeyDown += (_, e) => { if (e.Key == Key.Escape && _root.Children.Count > 2) ClosePanel(); };
        Rebuild();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = true;
        Hide();
        HiddenToTray?.Invoke();
    }

    // The part of the page that changes by itself as time passes.
    private string Summary() => $"{_controller.Next?.Wake} {DateTime.Today} {OnBattery}";

    private static bool OnBattery =>
        Forms.SystemInformation.PowerStatus.PowerLineStatus == Forms.PowerLineStatus.Offline;

    public void Rebuild()
    {
        _shown = Summary();
        _list.Children.Clear();
        var title = Ui.Text("Sunrise Alarm", 30, weight: FontWeights.SemiBold);
        title.Margin = new Thickness(4, 16, 0, 16);
        _list.Children.Add(title);
        _list.Children.Add(NextCard());
        foreach (var a in _settings.Alarms) _list.Children.Add(AlarmCard(a));
        _list.Children.Add(StartupCard());
    }

    private Border NextCard()
    {
        var panel = new StackPanel();
        if (_controller.Next is { } next)
        {
            var day = next.Wake.Date == DateTime.Today ? "Today"
                : next.Wake.Date == DateTime.Today.AddDays(1) ? "Tomorrow"
                : next.Wake.ToString("dddd");
            panel.Children.Add(Ui.Text("Next sunrise", 13, "OnPrimaryContainer", FontWeights.SemiBold));
            panel.Children.Add(Ui.Text($"{day}, {next.Wake:t}", 28, "OnPrimaryContainer", FontWeights.SemiBold));
            var starts = Ui.Text($"The light starts at {next.Start:t}.", 14, "OnPrimaryContainer");
            starts.Margin = new Thickness(0, 2, 0, 14);
            panel.Children.Add(starts);
            var start = Ui.Button("Start bedside mode", _controller.StartBedside);
            start.HorizontalAlignment = HorizontalAlignment.Left;
            panel.Children.Add(start);
            var how = Ui.Text("Start it when you go to bed. The screen goes black and the PC stays awake, "
                + "because a sleeping PC can't light the screen. Leave the lid open"
                + (OnBattery ? " and plug in the charger: you're on battery now." : " and the charger plugged in."),
                13, "OnPrimaryContainer");
            how.Margin = new Thickness(0, 14, 0, 0);
            panel.Children.Add(how);
        }
        else
        {
            panel.Children.Add(Ui.Text("No sunrise set", 22, "OnPrimaryContainer", FontWeights.SemiBold));
            panel.Children.Add(Ui.Text("Add an alarm and the screen will brighten slowly until it's time to wake up.",
                14, "OnPrimaryContainer"));
        }
        return Ui.Card(panel, "PrimaryContainer");
    }

    private Border AlarmCard(Alarm a)
    {
        var time = Ui.Text(DateTime.Today.AddHours(a.Hour).AddMinutes(a.Minute).ToString("t"), 32,
            a.Enabled ? "Text" : "TextDim", FontWeights.SemiBold);
        var dot = new Ellipse
        {
            Width = 14, Height = 14, Fill = Theme.Brush(a.Color), StrokeThickness = 1, Margin = new Thickness(0, 0, 8, 0),
        };
        dot.SetResourceReference(Shape.StrokeProperty, "Outline");
        var info = Ui.Text($"{DaysText(a)}, {a.FadeMinutes} min fade", 14, "TextDim");
        var left = new StackPanel
        {
            Children =
            {
                time,
                new StackPanel { Orientation = Orientation.Horizontal, Children = { dot, info } },
            },
        };
        var toggle = Ui.Switch(a.Enabled, "Alarm on", on =>
        {
            a.Enabled = on;
            if (on) a.Arm(DateTime.Now);
            _settings.Save();
            Dispatcher.InvokeAsync(async () => { await Task.Delay(260); Rebuild(); }); // let the switch slide
        });
        toggle.VerticalAlignment = VerticalAlignment.Center;
        var edit = Ui.IconButton("\uE70F", "Edit alarm", () => Edit(a));
        edit.Margin = new Thickness(0, 0, 10, 0);
        var card = Ui.Card(Ui.Row(left, edit, toggle));
        card.Cursor = Cursors.Hand;
        card.MouseLeftButtonUp += (_, _) => Edit(a);
        return card;
    }

    private static string DaysText(Alarm a)
    {
        if (a.Days.Count == 0) return "Once";
        if (a.Days.Count == 7) return "Every day";
        var weekend = a.Days.Count(d => d is DayOfWeek.Saturday or DayOfWeek.Sunday);
        if (weekend == 0 && a.Days.Count == 5) return "Weekdays";
        if (weekend == 2 && a.Days.Count == 2) return "Weekends";
        return string.Join(" ", AlarmEditor.Week().Where(a.Days.Contains)
            .Select(d => CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedDayName(d)));
    }

    private static Border StartupCard()
    {
        var command = $"\"{Environment.ProcessPath}\" --tray";
        var on = Registry.GetValue(RunKey, "SunriseAlarm", null) is string;
        var text = new StackPanel
        {
            Margin = new Thickness(0, 0, 16, 0),
            Children =
            {
                Ui.Text("Start with Windows", 16, weight: FontWeights.SemiBold),
                Ui.Text("Waits in the tray, so your alarms are ready after a restart.", 13, "TextDim"),
            },
        };
        var toggle = Ui.Switch(on, "Start with Windows", value =>
        {
            if (value) Registry.SetValue(RunKey, "SunriseAlarm", command);
            else
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey[(RunKey.IndexOf('\\') + 1)..], true);
                key?.DeleteValue("SunriseAlarm", false);
            }
        });
        toggle.VerticalAlignment = VerticalAlignment.Center;
        return Ui.Card(Ui.Row(text, toggle));
    }

    public AlarmEditor Edit(Alarm? alarm)
    {
        var editor = new AlarmEditor(_settings, _controller, this, alarm?.Copy() ?? new Alarm(), isNew: alarm == null);
        OpenPanel(editor);
        return editor;
    }

    public void OpenPanel(UIElement content)
    {
        var scrim = new Border { Background = new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)) };
        var sheet = new Border
        {
            CornerRadius = new CornerRadius(28),
            Margin = new Thickness(16),
            MaxWidth = 460,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new ScrollViewer
            {
                Content = content, Padding = new Thickness(24), VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            },
        };
        sheet.SetResourceReference(Border.BackgroundProperty, "Card");
        var layer = new Grid { Children = { scrim, sheet } };
        KeyboardNavigation.SetTabNavigation(layer, KeyboardNavigationMode.Cycle);
        _root.Children.Add(layer);
        Ui.FadeIn(layer, 0);
        Ui.FadeIn(sheet, 48);
        Dispatcher.BeginInvoke(() => content.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)),
            DispatcherPriority.Input);
    }

    public void ClosePanel()
    {
        var layer = _root.Children[^1];
        layer.IsHitTestVisible = false;
        Ui.FadeOut(layer, () => _root.Children.Remove(layer));
    }
}
