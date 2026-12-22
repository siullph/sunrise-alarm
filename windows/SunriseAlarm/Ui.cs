using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace SunriseAlarm;

/// <summary>Small builders shared by the windows.</summary>
public static class Ui
{
    public static readonly FontFamily Font = new("Segoe UI Variable Display, Segoe UI");
    private static readonly FontFamily Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public static TextBlock Text(string text, double size, string brush = "Text", FontWeight? weight = null)
    {
        var t = new TextBlock
        {
            Text = text, FontSize = size, FontWeight = weight ?? FontWeights.Normal, TextWrapping = TextWrapping.Wrap,
        };
        t.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return t;
    }

    public static TextBlock Icon(string glyph, double size, string brush)
    {
        var t = Text(glyph, size, brush);
        t.FontFamily = Icons;
        t.HorizontalAlignment = HorizontalAlignment.Center;
        t.VerticalAlignment = VerticalAlignment.Center;
        return t;
    }

    public static Button Button(object content, Action click, string back = "Primary", string fore = "OnPrimary")
    {
        var b = new Button { Content = content };
        b.SetResourceReference(Control.BackgroundProperty, back);
        b.SetResourceReference(Control.ForegroundProperty, fore);
        b.Click += (_, _) => click();
        return b;
    }

    public static Button Tonal(object content, Action click) => Button(content, click, "CardHigh", "Text");

    public static Button Plain(object content, Action click, string fore = "Primary")
    {
        var b = Button(content, click, "Primary", fore);
        b.Background = Brushes.Transparent;
        return b;
    }

    public static Button IconButton(string glyph, string name, Action click)
    {
        var b = Plain(Icon(glyph, 16, "Text"), click, "Text");
        b.Width = b.Height = 44;
        b.Padding = new Thickness(0);
        b.ToolTip = name;
        AutomationProperties.SetName(b, name);
        return b;
    }

    public static ToggleButton Switch(bool on, string name, Action<bool> changed)
    {
        var s = new ToggleButton { IsChecked = on, Style = (Style)Application.Current.FindResource("Switch") };
        AutomationProperties.SetName(s, name);
        s.Click += (_, _) => changed(s.IsChecked == true);
        return s;
    }

    public static ToggleButton Chip(string text, bool on, string? name = null)
    {
        var c = new ToggleButton
        {
            Content = text, IsChecked = on, Style = (Style)Application.Current.FindResource("Chip"),
        };
        AutomationProperties.SetName(c, name ?? text);
        return c;
    }

    public static Border Card(UIElement child, string back = "Card")
    {
        var b = new Border
        {
            CornerRadius = new CornerRadius(24), Padding = new Thickness(20), Margin = new Thickness(0, 0, 0, 12), Child = child,
        };
        b.SetResourceReference(Border.BackgroundProperty, back);
        return b;
    }

    /// <summary><paramref name="left"/> takes the free space, <paramref name="right"/> only what it needs.</summary>
    public static Grid Row(UIElement left, params UIElement[] right)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.Children.Add(left);
        foreach (var r in right)
        {
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(r, g.ColumnDefinitions.Count - 1);
            g.Children.Add(r);
        }
        return g;
    }

    public static void FadeIn(UIElement e, double rise = 24)
    {
        var move = new TranslateTransform();
        e.RenderTransform = move;
        e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
        move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(rise, 0, TimeSpan.FromMilliseconds(420))
        {
            EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut },
        });
    }

    public static void FadeOut(UIElement e, Action done)
    {
        var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(200));
        a.Completed += (_, _) => done();
        e.BeginAnimation(UIElement.OpacityProperty, a);
    }
}
