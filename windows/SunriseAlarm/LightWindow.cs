using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SunriseAlarm.Core;

namespace SunriseAlarm;

/// <summary>The dithered tile all light windows are painted with.</summary>
public sealed class LightSurface
{
    private readonly int[] _pixels = new int[Dither.Size * Dither.Size];
    public WriteableBitmap Bitmap { get; } = new(Dither.Size, Dither.Size, 96, 96, PixelFormats.Bgra32, null);

    public void Show(Rgb color, double intensity)
    {
        Dither.Fill(_pixels, color, intensity);
        Bitmap.WritePixels(new Int32Rect(0, 0, Dither.Size, Dither.Size), _pixels, Dither.Size * 4, 0);
    }
}

/// <summary>Covers one screen above everything: black, the light, or the dismiss / snooze slider.</summary>
public sealed class LightWindow : Window
{
    private const double MoveToWake = 40;

    private readonly SunriseController _controller;
    private readonly bool _primary;
    private readonly Border _light = new() { Background = Brushes.Black };
    private readonly Grid _front = new();
    private readonly DispatcherTimer _hideHint = new() { Interval = TimeSpan.FromSeconds(6) };
    private Point? _anchor;
    private long _anchorAt;
    private System.Drawing.Rectangle _bounds;

    public LightWindow(SunriseController controller, bool primary)
    {
        _controller = controller;
        _primary = primary;
        Title = "Sunrise light";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = primary;
        Topmost = true;
        Background = Brushes.Black;
        Theme.Fill(Resources, light: false); // it's seen in a dark bedroom, whatever Windows uses
        FontFamily = Ui.Font;
        WindowStartupLocation = WindowStartupLocation.Manual;
        RenderOptions.SetBitmapScalingMode(_light, BitmapScalingMode.NearestNeighbor);
        Content = new Grid { Children = { _light, _front } };

        _hideHint.Tick += (_, _) => { _hideHint.Stop(); HideFront(); };
        MouseMove += (_, e) => Moved(e.GetPosition(this));
        PreviewMouseDown += (_, _) => { if (_controller.Phase == Phase.Light) _controller.Touched(); };
        MouseDown += (_, _) => _controller.Touched();
        KeyDown += Key;
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Place);
        Closing += (_, e) => e.Cancel = !_closing && _controller.Phase != Phase.Idle; // Alt+F4
    }

    private bool _closing;

    public void Fit(System.Drawing.Rectangle bounds)
    {
        _bounds = bounds;
        if (!IsVisible) Show();
        Place();
        if (!_primary) return;
        Activate();
        Native.SetForegroundWindow(new WindowInteropHelper(this).Handle);
    }

    public new void Close()
    {
        _closing = true;
        base.Close();
    }

    public void StayOnTop() => Place();

    private void Place()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle != 0)
            Native.SetWindowPos(handle, Native.TopMost, _bounds.X, _bounds.Y, _bounds.Width, _bounds.Height,
                Native.NoActivate);
    }

    public void ShowBlack(string hint)
    {
        _light.Background = Brushes.Black;
        ShowHint(hint);
    }

    public void ShowLight(LightSurface surface)
    {
        _hideHint.Stop();
        _front.Children.Clear();
        Cursor = Cursors.None;
        _anchor = null;
        var dpi = VisualTreeHelper.GetDpi(this);
        _light.Background = new ImageBrush(surface.Bitmap)
        {
            // One tile pixel per screen pixel; stretched, the dithering would show as grain.
            TileMode = TileMode.Tile,
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, Dither.Size / dpi.DpiScaleX, Dither.Size / dpi.DpiScaleY),
        };
    }

    public void ShowHint(string text)
    {
        if (!_primary) { Cursor = Cursors.None; return; }
        _hideHint.Stop();
        _hideHint.Start();
        if (_front.Children.Count > 0) return;
        Cursor = Cursors.Arrow;
        var end = Ui.Tonal("End", _controller.Finish);
        end.HorizontalAlignment = HorizontalAlignment.Center;
        end.Margin = new Thickness(0, 20, 0, 0);
        end.IsCancel = false;
        var panel = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Children =
            {
                Hint(text, 20),
                Hint("Leave the lid open and the charger plugged in. The screen stays black until then.", 14),
                end,
            },
        };
        _front.Children.Add(panel);
        Ui.FadeIn(panel);
    }

    private static TextBlock Hint(string text, double size) => new()
    {
        Text = text,
        FontSize = size,
        Foreground = Brushes.Gray,
        TextAlignment = TextAlignment.Center,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(24, 0, 24, 8),
    };

    private void HideFront()
    {
        Cursor = Cursors.None;
        if (_front.Children.Count == 0) return;
        var old = _front.Children[0];
        Ui.FadeOut(old, () => _front.Children.Remove(old));
    }

    public void ShowSlider()
    {
        _hideHint.Stop();
        _light.Background = Brushes.Black;
        _front.Children.Clear();
        if (!_primary) return;
        Cursor = Cursors.Arrow;

        var clock = Ui.Text(DateTime.Now.ToString("t"), 84, "Text", FontWeights.Medium);
        clock.HorizontalAlignment = HorizontalAlignment.Center;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) =>
        {
            clock.Text = DateTime.Now.ToString("t");
            if (!clock.IsVisible) timer.Stop();
        };
        timer.Start();

        var title = Ui.Text("Sunrise alarm", 18, "TextDim");
        title.HorizontalAlignment = HorizontalAlignment.Center;
        var help = Ui.Text("Slide right to dismiss, left to snooze. Or press Enter to dismiss, S to snooze.", 13, "TextDim");
        help.HorizontalAlignment = HorizontalAlignment.Center;
        var slider = new AlarmSlider(_controller.SnoozeAlarm, _controller.Finish) { Margin = new Thickness(0, 90, 0, 18) };

        var root = new Grid
        {
            Children =
            {
                new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    Children = { clock, title, slider, help },
                },
            },
        };
        root.SetResourceReference(Panel.BackgroundProperty, "Back");
        _front.Children.Add(root);
        Ui.FadeIn(root);
    }

    public void CloseSmoothly()
    {
        _hideHint.Stop();
        IsHitTestVisible = false;
        // Fades out what is showing; the window itself isn't layered, so it closes after that.
        var content = (UIElement)Content;
        if (!IsVisible) Close();
        else Ui.FadeOut(content, Close);
    }

    /// <summary>A nudge of the desk moves the mouse a few pixels; that shouldn't end the light.</summary>
    private void Moved(Point p)
    {
        var now = Environment.TickCount64;
        if (_anchor is not { } a || now - _anchorAt > 2000)
        {
            _anchor = p;
            _anchorAt = now;
        }
        else if ((p - a).Length > MoveToWake)
        {
            _anchor = null;
            _controller.Touched();
        }
    }

    private void Key(object sender, KeyEventArgs e)
    {
        switch (_controller.Phase, e.Key)
        {
            case (Phase.Slider, System.Windows.Input.Key.Enter or System.Windows.Input.Key.Escape):
            case (Phase.Bedside or Phase.Snoozed, System.Windows.Input.Key.Escape):
                _controller.Finish();
                break;
            case (Phase.Slider, System.Windows.Input.Key.S):
                _controller.SnoozeAlarm();
                break;
            default:
                _controller.Touched();
                break;
        }
        e.Handled = true;
    }
}

/// <summary>A knob in the middle of a pill: drag it right to dismiss or left to snooze.</summary>
public sealed class AlarmSlider : Grid
{
    private const double Knob = 76, Reach = 170;
    private readonly TranslateTransform _move = new();
    private double _from;

    public AlarmSlider(Action snooze, Action dismiss)
    {
        Width = Knob + 2 * Reach + 16;
        Height = Knob + 16;
        HorizontalAlignment = HorizontalAlignment.Center;
        var pill = new Border { CornerRadius = new CornerRadius(Height / 2) };
        pill.SetResourceReference(Border.BackgroundProperty, "CardHigh");
        var left = Label("Snooze", HorizontalAlignment.Left);
        var right = Label("Dismiss", HorizontalAlignment.Right);
        var knob = new Border
        {
            Width = Knob,
            Height = Knob,
            CornerRadius = new CornerRadius(Knob / 2),
            RenderTransform = _move,
            Cursor = Cursors.Hand,
            Child = Ui.Icon("\uE706", 30, "OnPrimary"),
        };
        knob.SetResourceReference(Border.BackgroundProperty, "Primary");
        AutomationProperties.SetName(knob, "Slide right to dismiss, left to snooze");
        Children.Add(pill);
        Children.Add(left);
        Children.Add(right);
        Children.Add(knob);

        knob.MouseLeftButtonDown += (_, e) =>
        {
            _move.BeginAnimation(TranslateTransform.XProperty, null);
            _from = e.GetPosition(this).X;
            knob.CaptureMouse();
            e.Handled = true;
        };
        knob.MouseMove += (_, e) =>
        {
            if (!knob.IsMouseCaptured) return;
            _move.X = Math.Clamp(e.GetPosition(this).X - _from, -Reach, Reach);
            left.Opacity = 1 - Math.Max(0, _move.X / Reach);
            right.Opacity = 1 - Math.Max(0, -_move.X / Reach);
        };
        knob.MouseLeftButtonUp += (_, _) => knob.ReleaseMouseCapture();
        knob.LostMouseCapture += (_, _) =>
        {
            var x = _move.X;
            if (x > Reach * 0.8) dismiss();
            else if (x < -Reach * 0.8) snooze();
            else
            {
                left.Opacity = right.Opacity = 1;
                _move.X = 0;
                _move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, 0, TimeSpan.FromMilliseconds(450))
                {
                    EasingFunction = new BackEase { Amplitude = 0.4, EasingMode = EasingMode.EaseOut },
                    FillBehavior = FillBehavior.Stop,
                });
            }
        };
    }

    private static TextBlock Label(string text, HorizontalAlignment side)
    {
        var t = Ui.Text(text, 16, "TextDim", FontWeights.SemiBold);
        t.HorizontalAlignment = side;
        t.VerticalAlignment = VerticalAlignment.Center;
        t.Margin = new Thickness(36, 0, 36, 0);
        return t;
    }
}
