using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using SunriseAlarm.Core;

namespace SunriseAlarm;

/// <summary>Names a color and picks it from a wheel, a temperature, or exact RGB under the ⋮ menu.</summary>
public sealed class ColorEditor : StackPanel
{
    private const int WheelSize = 230;
    private static readonly BitmapSource Wheel = DrawWheel();

    private readonly Border _preview = new() { Height = 56, CornerRadius = new CornerRadius(18), Margin = new Thickness(0, 14, 0, 0) };
    private readonly Ellipse _mark = new()
    {
        Width = 22, Height = 22, Stroke = Brushes.White, StrokeThickness = 3, IsHitTestVisible = false,
        Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 6, ShadowDepth = 0, Opacity = 0.7 },
    };
    private readonly Slider _kelvin;
    private readonly TextBlock _kelvinText = Ui.Text("", 14, "TextDim");
    private readonly Slider[] _rgb = new Slider[3];
    private readonly TextBlock[] _rgbText = new TextBlock[3];
    private Rgb _color;
    private bool _updating;

    public ColorEditor(ColorSlot? slot, int number, Action cancel, Action<string, Rgb> save, Action delete)
    {
        _color = slot?.Color ?? Rgb.Parse("#0000FF");
        var name = new TextBox { Text = slot?.Name ?? $"Color {number}", MaxLength = 24, Margin = new Thickness(0, 14, 0, 0) };
        AutomationProperties.SetName(name, "Color name");

        var wheel = MakeWheel();
        _kelvin = new Slider { Minimum = 1500, Maximum = 10000, Value = 2700, SmallChange = 100, LargeChange = 500 };
        AutomationProperties.SetName(_kelvin, "Color temperature");
        _kelvin.Background = Gradient(Enumerable.Range(0, 18).Select(i => Rgb.FromKelvin(1500 + i * 500)));
        _kelvin.ValueChanged += (_, _) =>
        {
            if (_updating) return;
            Set(Rgb.FromKelvin((int)_kelvin.Value));
        };
        var warm = new StackPanel { Margin = new Thickness(0, 18, 0, 0), Children = { _kelvinText, _kelvin }, Visibility = Visibility.Collapsed };
        var fine = MakeFineTune();

        var wheelTab = Ui.Chip("Color wheel", true);
        var warmTab = Ui.Chip("Temperature", false);
        void Tab(bool isWheel)
        {
            (wheelTab.IsChecked, warmTab.IsChecked) = (isWheel, !isWheel);
            wheel.Visibility = isWheel ? Visibility.Visible : Visibility.Collapsed;
            warm.Visibility = isWheel ? Visibility.Collapsed : Visibility.Visible;
            Ui.FadeIn(isWheel ? wheel : warm, 12);
        }
        wheelTab.Click += (_, _) => Tab(true);
        warmTab.Click += (_, _) => Tab(false);
        warmTab.Margin = new Thickness(8, 0, 0, 0);

        Popup? menu = null;
        var more = Ui.IconButton("\uE712", "More", () => menu!.IsOpen = true);
        var items = new StackPanel();
        items.Children.Add(MenuItem("Fine-tune color", () =>
        {
            menu!.IsOpen = false;
            fine.Visibility = fine.IsVisible ? Visibility.Collapsed : Visibility.Visible;
            if (fine.Visibility == Visibility.Visible) Ui.FadeIn(fine, 12);
        }));
        if (slot != null) items.Children.Add(MenuItem("Delete color", () => { menu!.IsOpen = false; delete(); }, "Error"));
        var menuCard = Ui.Card(items, "CardHigh");
        menuCard.Padding = new Thickness(6);
        menuCard.Margin = new Thickness(0);
        menu = new Popup
        {
            PlacementTarget = more, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade, Child = menuCard,
        };

        Children.Add(Ui.Row(Ui.Text(slot == null ? "New color" : "Edit color", 22, weight: FontWeights.SemiBold), more));
        Children.Add(_preview);
        Children.Add(name);
        Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0), Children = { wheelTab, warmTab },
        });
        Children.Add(wheel);
        Children.Add(warm);
        Children.Add(fine);
        var row = Ui.Row(new Border(), Ui.Plain("Cancel", cancel), Ui.Button("Save color",
            () => save(name.Text.Trim() is { Length: > 0 } n ? n : $"Color {number}", _color)));
        row.Margin = new Thickness(0, 22, 0, 0);
        Children.Add(row);
        Set(_color);
    }

    private static Button MenuItem(string text, Action click, string color = "Text")
    {
        var b = Ui.Plain(text, click, color);
        b.HorizontalContentAlignment = HorizontalAlignment.Left;
        return b;
    }

    private Grid MakeWheel()
    {
        var grid = new Grid
        {
            Width = WheelSize, Height = WheelSize, Margin = new Thickness(0, 18, 0, 0), Cursor = Cursors.Cross, Background = Brushes.Transparent,
            Children = { new Image { Source = Wheel, Width = WheelSize, Height = WheelSize }, _mark },
        };
        void Pick(MouseEventArgs e)
        {
            var p = e.GetPosition(grid) - new Point(WheelSize / 2.0, WheelSize / 2.0);
            var hue = (Math.Atan2(p.Y, p.X) * 180 / Math.PI + 360) % 360;
            Set(Rgb.FromHsv(hue, Math.Min(1, p.Length / (WheelSize / 2.0)), 1));
        }
        grid.MouseLeftButtonDown += (_, e) => { grid.CaptureMouse(); Pick(e); };
        grid.MouseMove += (_, e) => { if (grid.IsMouseCaptured) Pick(e); };
        grid.MouseLeftButtonUp += (_, _) => grid.ReleaseMouseCapture();
        return grid;
    }

    private StackPanel MakeFineTune()
    {
        var panel = new StackPanel { Margin = new Thickness(0, 14, 0, 0), Visibility = Visibility.Collapsed };
        string[] names = ["Red", "Green", "Blue"];
        for (var i = 0; i < 3; i++)
        {
            var s = _rgb[i] = new Slider { Maximum = 255, SmallChange = 1, LargeChange = 10, IsSnapToTickEnabled = true, TickFrequency = 1 };
            AutomationProperties.SetName(s, names[i]);
            var label = _rgbText[i] = Ui.Text("", 13, "TextDim");
            label.Tag = names[i];
            s.ValueChanged += (_, _) =>
            {
                if (!_updating) Set(new Rgb((byte)_rgb[0].Value, (byte)_rgb[1].Value, (byte)_rgb[2].Value));
            };
            panel.Children.Add(label);
            panel.Children.Add(s);
        }
        return panel;
    }

    private void Set(Rgb color)
    {
        _color = color;
        _updating = true;
        _preview.Background = Theme.Brush(color);
        _mark.Fill = Theme.Brush(color);
        var (h, s, _) = color.ToHsv();
        var angle = h * Math.PI / 180;
        var reach = s * WheelSize / 2;
        _mark.RenderTransform = new TranslateTransform(Math.Cos(angle) * reach, Math.Sin(angle) * reach);
        _kelvinText.Text = $"{Math.Round(_kelvin.Value / 50) * 50:0} K";
        byte[] parts = [color.R, color.G, color.B];
        for (var i = 0; i < 3; i++)
        {
            _rgb[i].Value = parts[i];
            _rgbText[i].Text = $"{_rgbText[i].Tag}: {parts[i]}";
        }
        _updating = false;
    }

    private static LinearGradientBrush Gradient(IEnumerable<Rgb> colors)
    {
        var list = colors.ToList();
        return new LinearGradientBrush(new GradientStopCollection(
            list.Select((c, i) => new GradientStop(Theme.ToColor(c), i / (list.Count - 1.0)))), 0);
    }

    private static WriteableBitmap DrawWheel()
    {
        const int n = WheelSize * 2; // sharp at 200 % scaling
        var pixels = new int[n * n];
        for (var y = 0; y < n; y++)
        for (var x = 0; x < n; x++)
        {
            double dx = x - n / 2.0 + 0.5, dy = y - n / 2.0 + 0.5, r = Math.Sqrt(dx * dx + dy * dy);
            var alpha = Math.Clamp(n / 2.0 - r, 0, 1);
            if (alpha == 0) continue;
            var c = Rgb.FromHsv((Math.Atan2(dy, dx) * 180 / Math.PI + 360) % 360, Math.Min(1, r / (n / 2.0)), 1);
            pixels[y * n + x] = (int)(alpha * 255) << 24 | c.R << 16 | c.G << 8 | c.B;
        }
        var bitmap = new WriteableBitmap(n, n, 96, 96, PixelFormats.Bgra32, null);
        bitmap.WritePixels(new Int32Rect(0, 0, n, n), pixels, n * 4, 0);
        bitmap.Freeze();
        return bitmap;
    }
}
