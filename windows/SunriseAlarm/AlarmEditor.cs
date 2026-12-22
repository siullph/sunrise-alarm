using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using SunriseAlarm.Core;

namespace SunriseAlarm;

public sealed class AlarmEditor : StackPanel
{
    private readonly Settings _settings;
    private readonly MainWindow _window;
    private readonly Alarm _alarm;
    private readonly WrapPanel _colors = new();

    public static IEnumerable<DayOfWeek> Week()
    {
        var first = (int)CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
        return Enumerable.Range(first, 7).Select(d => (DayOfWeek)(d % 7));
    }

    public AlarmEditor(Settings settings, SunriseController controller, MainWindow window, Alarm alarm, bool isNew)
    {
        _settings = settings;
        _window = window;
        _alarm = alarm;

        Children.Add(Ui.Text(isNew ? "New alarm" : "Edit alarm", 22, weight: FontWeights.SemiBold));
        Children.Add(TimePicker());

        var fadeLabel = Section("");
        void Label() => fadeLabel.Text = $"Fade in over {_alarm.FadeMinutes} minutes";
        Label();
        var fade = new Slider
        {
            Minimum = 5, Maximum = 60, Value = _alarm.FadeMinutes, TickFrequency = 5, IsSnapToTickEnabled = true,
            SmallChange = 5, LargeChange = 5,
        };
        AutomationProperties.SetName(fade, "Fade minutes");
        fade.ValueChanged += (_, e) => { _alarm.FadeMinutes = (int)e.NewValue; Label(); };
        Children.Add(fadeLabel);
        Children.Add(fade);

        Children.Add(Section("Repeat"));
        var days = new UniformGrid { Rows = 1 };
        foreach (var d in Week())
        {
            var names = CultureInfo.CurrentCulture.DateTimeFormat;
            var chip = Ui.Chip(names.GetShortestDayName(d), _alarm.Days.Contains(d), names.GetDayName(d));
            chip.Padding = new Thickness(0, 10, 0, 10);
            chip.Margin = new Thickness(2, 0, 2, 0);
            chip.Click += (_, _) => { if (chip.IsChecked == true) _alarm.Days.Add(d); else _alarm.Days.Remove(d); };
            days.Children.Add(chip);
        }
        Children.Add(days);

        Children.Add(Section("Color"));
        Children.Add(_colors);
        ShowColors();

        var test = Ui.Tonal("Test this light (30 seconds)", () => controller.Test(_alarm.Color));
        test.Margin = new Thickness(0, 18, 0, 0);
        Children.Add(test);

        UIElement left = isNew ? new Border() : Ui.Plain("Delete", Delete, "Error");
        if (left is Button b) b.HorizontalAlignment = HorizontalAlignment.Left;
        var row = Ui.Row(left, Ui.Plain("Cancel", window.ClosePanel), Ui.Button("Save", Save));
        row.Margin = new Thickness(0, 22, 0, 0);
        Children.Add(row);
    }

    public static TextBlock Section(string text)
    {
        var t = Ui.Text(text, 14, "TextDim", FontWeights.SemiBold);
        t.Margin = new Thickness(0, 20, 0, 8);
        return t;
    }

    private void Save()
    {
        // Commits a time box that is still being typed in.
        Keyboard.ClearFocus();
        _alarm.Enabled = true;
        _alarm.Arm(DateTime.Now);
        _settings.SaveAlarm(_alarm);
        _window.ClosePanel();
        _window.Rebuild();
    }

    private void Delete()
    {
        _settings.Alarms.RemoveAll(a => a.Id == _alarm.Id);
        _settings.Save();
        _window.ClosePanel();
        _window.Rebuild();
    }

    private StackPanel TimePicker()
    {
        var twelve = CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern.Contains('h');
        var am = Ui.Chip(Designator(CultureInfo.CurrentCulture.DateTimeFormat.AMDesignator, "AM"), _alarm.Hour < 12);
        var pm = Ui.Chip(Designator(CultureInfo.CurrentCulture.DateTimeFormat.PMDesignator, "PM"), _alarm.Hour >= 12);
        void HalfDay(bool afternoon)
        {
            _alarm.Hour = _alarm.Hour % 12 + (afternoon ? 12 : 0);
            (am.IsChecked, pm.IsChecked) = (!afternoon, afternoon);
        }
        am.Click += (_, _) => HalfDay(false);
        pm.Click += (_, _) => HalfDay(true);

        var hour = NumberBox("Hour", twelve ? 1 : 0, twelve ? 12 : 23, twelve ? "0" : "00",
            () => twelve ? (_alarm.Hour + 11) % 12 + 1 : _alarm.Hour,
            v => _alarm.Hour = twelve ? v % 12 + (_alarm.Hour >= 12 ? 12 : 0) : v);
        var minute = NumberBox("Minute", 0, 59, "00", () => _alarm.Minute, v => _alarm.Minute = v);
        var colon = Ui.Text(":", 48, weight: FontWeights.SemiBold);
        colon.Margin = new Thickness(8, 0, 8, 6);
        colon.VerticalAlignment = VerticalAlignment.Center;
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 18, 0, 0),
            Children = { hour, colon, minute },
        };
        if (twelve)
        {
            am.Margin = new Thickness(0, 0, 0, 6);
            row.Children.Add(new StackPanel
            {
                Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Children = { am, pm },
            });
        }
        return row;

        static string Designator(string s, string fallback) => s.Length > 0 ? s : fallback;
    }

    /// <summary>A big two-digit box: type, press up / down, or turn the mouse wheel.</summary>
    private static TextBox NumberBox(string name, int min, int max, string format, Func<int> get, Action<int> set)
    {
        var box = new TextBox
        {
            Text = get().ToString(format), FontSize = 48, FontWeight = FontWeights.SemiBold, Width = 108, MaxLength = 2,
            Padding = new Thickness(6), TextAlignment = TextAlignment.Center,
        };
        AutomationProperties.SetName(box, name);
        void Step(int by)
        {
            set(min + (get() - min + by + (max - min + 1)) % (max - min + 1));
            box.Text = get().ToString(format);
            box.SelectAll();
        }
        box.PreviewTextInput += (_, e) => e.Handled = !e.Text.All(char.IsAsciiDigit);
        box.TextChanged += (_, _) => { if (int.TryParse(box.Text, out var v) && v >= min && v <= max) set(v); };
        box.GotKeyboardFocus += (_, _) => box.Dispatcher.BeginInvoke(box.SelectAll);
        box.LostKeyboardFocus += (_, _) => box.Text = get().ToString(format);
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Up or Key.Down)) return;
            Step(e.Key == Key.Up ? 1 : -1);
            e.Handled = true;
        };
        box.PreviewMouseWheel += (_, e) => { Step(Math.Sign(e.Delta)); e.Handled = true; };
        return box;
    }

    public void ShowColors()
    {
        _colors.Children.Clear();
        AddSwatch("White", Rgb.White, null);
        foreach (var slot in _settings.Colors) AddSwatch(slot.Name, slot.Color, slot);
        if (_settings.Colors.Count >= ColorSlot.Max) return;
        var plus = Ui.IconButton("\uE710", "Add a color", () => OpenColor(null));
        plus.SetResourceReference(Control.BackgroundProperty, "CardHigh");
        _colors.Children.Add(Cell(plus, "Add"));
    }

    private void AddSwatch(string name, Rgb color, ColorSlot? slot)
    {
        var chosen = _alarm.Color == color;
        var circle = new Ellipse { Width = 34, Height = 34, Fill = Theme.Brush(color), StrokeThickness = 1 };
        circle.SetResourceReference(Shape.StrokeProperty, "Outline");
        var ring = new Border
        {
            Width = 44, Height = 44, CornerRadius = new CornerRadius(22), BorderThickness = new Thickness(chosen ? 3 : 0), Child = circle,
        };
        ring.SetResourceReference(Border.BorderBrushProperty, "Primary");
        var pick = Ui.Plain(ring, () =>
        {
            // A second click on a color of yours edits it.
            if (_alarm.Color == color && slot != null) OpenColor(slot);
            else { _alarm.Color = color; ShowColors(); }
        });
        pick.Padding = new Thickness(0);
        pick.ToolTip = slot == null ? name : $"{name} (click again to edit)";
        AutomationProperties.SetName(pick, name);
        if (slot != null) pick.MouseRightButtonUp += (_, _) => OpenColor(slot);
        _colors.Children.Add(Cell(pick, name));
    }

    private static StackPanel Cell(UIElement top, string name)
    {
        var label = Ui.Text(name, 12, "TextDim");
        label.TextAlignment = TextAlignment.Center;
        label.TextWrapping = TextWrapping.NoWrap;
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        label.Margin = new Thickness(2, 4, 2, 6);
        return new StackPanel { Width = 66, Children = { top, label } };
    }

    public void OpenColor(ColorSlot? slot) => _window.OpenPanel(new ColorEditor(slot, _settings.Colors.Count + 1,
        cancel: _window.ClosePanel,
        save: (name, color) =>
        {
            if (slot == null) _settings.Colors.Add(slot = new ColorSlot());
            else foreach (var a in _settings.Alarms.Where(a => a.Color == slot.Color)) a.Color = color;
            (slot.Name, slot.Color) = (name, color);
            _alarm.Color = color;
            Done();
        },
        delete: () =>
        {
            _settings.Colors.Remove(slot!);
            Done();
        }));

    private void Done()
    {
        _settings.Save();
        _window.ClosePanel();
        _window.Rebuild();
        ShowColors();
    }
}
