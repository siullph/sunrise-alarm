using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SunriseAlarm.Core;
using Forms = System.Windows.Forms;

namespace SunriseAlarm;

/// <summary>
/// "SunriseAlarm.exe --selftest folder" walks the real app through a sunrise and saves
/// pictures. CI runs it on Windows arm64. It uses settings in that folder, not the user's.
/// </summary>
internal static class SelfTest
{
    public static async Task Run(string folder, Settings settings, SunriseController controller, MainWindow main)
    {
        Directory.CreateDirectory(folder);
        var log = new List<string>();
        var failed = false;
        void Check(string what, bool ok)
        {
            failed |= !ok;
            log.Add($"{(ok ? "ok  " : "FAIL")} {what}");
        }
        void Shot(Window w, string name) => Save(w, Path.Combine(folder, name + ".png"));
        System.Drawing.Color Middle()
        {
            var b = Forms.Screen.PrimaryScreen!.Bounds;
            using var bmp = new System.Drawing.Bitmap(1, 1);
            using var g = System.Drawing.Graphics.FromImage(bmp);
            g.CopyFromScreen(b.X + b.Width / 2, b.Y + b.Height / 2, 0, 0, bmp.Size);
            return bmp.GetPixel(0, 0);
        }
        try
        {
            log.Add($"process {RuntimeInformation.ProcessArchitecture}, {RuntimeInformation.OSDescription}, "
                + $"backlight {controller.Display.HasBacklight}");
            var blue = Rgb.Parse("#0000FF");
            settings.Colors.Add(new ColorSlot { Name = "Pure blue", Color = blue });
            settings.Colors.Add(new ColorSlot { Name = "Candle", Color = Rgb.FromKelvin(1900) });
            foreach (var a in new[]
                     {
                         new Alarm { Hour = 6, Minute = 30, Color = blue, Days =
                             [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday] },
                         new Alarm { Hour = 9, FadeMinutes = 45, Days = [DayOfWeek.Saturday, DayOfWeek.Sunday] },
                     })
            {
                a.Arm(DateTime.Now);
                settings.SaveAlarm(a);
            }
            main.Show();
            main.Rebuild();
            await Task.Delay(1200);
            Shot(main, "1-main");
            var editor = main.Edit(settings.Alarms[0]);
            await Task.Delay(900);
            Shot(main, "2-alarm");
            editor.OpenColor(settings.Colors[0]);
            await Task.Delay(900);
            Shot(main, "3-color");

            controller.StartBedside();
            await Task.Delay(800);
            Check("bedside mode is on", controller.Phase == Phase.Bedside);
            Shot(controller.PrimaryWindow!, "4-bedside");
            await Task.Delay(6500);
            using (var all = new System.Drawing.Bitmap(Forms.Screen.PrimaryScreen!.Bounds.Width, Forms.Screen.PrimaryScreen.Bounds.Height))
            {
                using (var g = System.Drawing.Graphics.FromImage(all)) g.CopyFromScreen(0, 0, 0, 0, all.Size);
                all.Save(Path.Combine(folder, "6-screen.png"));
            }
            foreach (var p in System.Diagnostics.Process.GetProcesses().Where(p => p.MainWindowHandle != 0))
                log.Add($"info window: {p.ProcessName} \"{p.MainWindowTitle}\"");
            var dark = Middle();
            Check($"bedside screen is black: {dark}", dark is { R: 0, G: 0, B: 0 });

            // A real alarm, set so its fade is already halfway when the clock reaches it.
            var now = DateTime.Now;
            var wake = now.AddMinutes(3);
            wake = wake.Date.AddHours(wake.Hour).AddMinutes(wake.Minute);
            var soon = new Alarm { Hour = wake.Hour, Minute = wake.Minute, FadeMinutes = 5, Color = blue };
            soon.Arm(now);
            settings.SaveAlarm(soon);
            controller.Tick(DateTime.Now);
            Check("alarm starts from bedside mode", controller.Phase == Phase.Light);
            Check("one-time alarm switched off", !soon.Enabled);
            await Task.Delay(1500);
            var lit = Middle();
            Check($"screen is partly blue: {lit}", lit is { R: 0, G: 0, B: > 30 });
            controller.Touched();
            await Task.Delay(1500);
            Check("touch leads to the slider", controller.Phase == Phase.Slider);
            Shot(controller.PrimaryWindow!, "5-slider");
            controller.SnoozeAlarm();
            await Task.Delay(300);
            Check("snoozed", controller.Phase == Phase.Snoozed);
            controller.Tick(DateTime.Now.AddMinutes(11));
            Check("snooze returns to the slider without light", controller.Phase == Phase.Slider);
            controller.Finish();
            await Task.Delay(500);
            Check("dismissed", controller.Phase == Phase.Idle && controller.PrimaryWindow == null);

            controller.Test(Rgb.White, 3);
            await Task.Delay(3800);
            var full = Middle();
            Check($"test light reaches full white: {full}", full is { R: 255, G: 255, B: 255 });
            await Task.Delay(6000);
            Check("test light ends by itself", controller.Phase == Phase.Idle);

            const string filter = @"HKEY_CURRENT_USER\Software\Microsoft\ColorFiltering";
            string State() => $"{Microsoft.Win32.Registry.GetValue(filter, "Active", null) ?? "unset"}";
            log.Add($"info color filter: {State()}");
            DisplayControl.ToggleColorFilter();
            await Task.Delay(1500);
            log.Add($"info after AtBroker: {State()}");
            Microsoft.Win32.Registry.SetValue(filter, "HotkeyEnabled", 1);
            Native.PressColorFilterShortcut();
            await Task.Delay(1500);
            log.Add($"info after Win+Ctrl+C: {State()}");
            Native.PressColorFilterShortcut();
            await Task.Delay(1500);
            log.Add($"info after Win+Ctrl+C again: {State()}");
        }
        catch (Exception e)
        {
            Check(e.ToString(), false);
        }
        await File.WriteAllLinesAsync(Path.Combine(folder, "result.txt"), log);
        Environment.Exit(failed ? 1 : 0);
    }

    private static void Save(Window w, string path)
    {
        var dpi = VisualTreeHelper.GetDpi(w);
        var content = (FrameworkElement)w.Content;
        var bmp = new RenderTargetBitmap((int)(content.ActualWidth * 2), (int)(content.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
        var back = new DrawingVisual();
        using (var c = back.RenderOpen()) c.DrawRectangle(w.Background, null, new Rect(content.RenderSize));
        bmp.Render(back);
        bmp.Render(content);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bmp) } };
        using var file = File.Create(path);
        png.Save(file);
    }
}
