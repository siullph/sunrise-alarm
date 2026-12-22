using System.Diagnostics;
using System.IO;
using System.Management;
using Microsoft.Win32;
using SunriseAlarm.Core;

namespace SunriseAlarm;

/// <summary>
/// The built-in display's brightness, plus the Windows filters (Night Light and the
/// grayscale color filter) that would change the light's color. Whatever it changes is
/// saved to disk first and put back by <see cref="Restore"/>.
/// </summary>
public sealed class DisplayControl(Settings settings)
{
    private const string NightLightKey =
        @"Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\DefaultAccount\Current\" +
        @"default$windows.data.bluelightreduction.bluelightreductionstate\" +
        "windows.data.bluelightreduction.bluelightreductionstate";
    private const string ColorFilterKey = @"Software\Microsoft\ColorFiltering";

    private readonly object _lock = new();
    private int? _wanted;
    private bool _writing;

    /// <summary>False on external monitors and anything else Windows can't dim.</summary>
    public bool HasBacklight { get; } = ReadBrightness() != null;

    public void SetBrightness(double level)
    {
        if (!HasBacklight) return;
        if (settings.SavedBrightness == null)
        {
            settings.SavedBrightness = ReadBrightness();
            settings.Save();
        }
        Write((int)Math.Round(Math.Clamp(level, 0, 100)));
    }

    public void ClearFilters()
    {
        if (!settings.SavedNightLight && NightLightOn() == true)
        {
            settings.SavedNightLight = true;
            settings.Save();
            SetNightLight(false);
        }
        if (!settings.SavedColorFilter && ColorFilterOn())
        {
            settings.SavedColorFilter = true;
            settings.Save();
            ToggleColorFilter();
        }
    }

    /// <param name="nightLight">
    /// False after a real alarm: it's morning, and Night Light would otherwise come back and
    /// stay until its schedule next turned it off.
    /// </param>
    public void Restore(bool nightLight)
    {
        if (settings.SavedBrightness is { } level) Write(level);
        if (settings.SavedNightLight && nightLight) SetNightLight(true);
        if (settings.SavedColorFilter && !ColorFilterOn()) ToggleColorFilter();
        if (settings.SavedBrightness == null && !settings.SavedNightLight && !settings.SavedColorFilter) return;
        settings.SavedBrightness = null;
        settings.SavedNightLight = false;
        settings.SavedColorFilter = false;
        settings.Save();
    }

    /// <summary>Waits for the last brightness change, so exiting doesn't lose it.</summary>
    public void Flush()
    {
        for (var i = 0; i < 40; i++)
        {
            lock (_lock) if (!_writing) return;
            Thread.Sleep(25);
        }
    }

    /// <summary>Writes off the UI thread. While one write runs, only the newest level is kept.</summary>
    private void Write(int level)
    {
        lock (_lock)
        {
            _wanted = level;
            if (_writing) return;
            _writing = true;
        }
        Task.Run(() =>
        {
            int? last = null;
            while (true)
            {
                int next;
                lock (_lock)
                {
                    if (_wanted == null || _wanted == last)
                    {
                        _wanted = null;
                        _writing = false;
                        return;
                    }
                    next = _wanted.Value;
                }
                WriteBrightness(next);
                last = next;
            }
        });
    }

    private static int? ReadBrightness()
    {
        try
        {
            using var search = new ManagementObjectSearcher(@"root\wmi",
                "SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active = TRUE");
            foreach (var m in search.Get()) return (byte)m["CurrentBrightness"];
        }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException
                                      or System.Runtime.InteropServices.COMException) { }
        return null;
    }

    private static void WriteBrightness(int level)
    {
        try
        {
            using var search = new ManagementObjectSearcher(@"root\wmi",
                "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active = TRUE");
            foreach (var m in search.Get().Cast<ManagementObject>())
                m.InvokeMethod("WmiSetBrightness", [0u, (byte)level]);
        }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException
                                      or System.Runtime.InteropServices.COMException) { App.Log(e); }
    }

    private static bool? NightLightOn()
    {
        using var key = Registry.CurrentUser.OpenSubKey(NightLightKey);
        return NightLightBlob.IsOn(key?.GetValue("Data") as byte[]);
    }

    private static void SetNightLight(bool on)
    {
        using var key = Registry.CurrentUser.OpenSubKey(NightLightKey, true);
        var data = key?.GetValue("Data") as byte[];
        if (NightLightBlob.With(data, on) is { } changed && !ReferenceEquals(changed, data))
            key!.SetValue("Data", changed, RegistryValueKind.Binary);
    }

    internal static bool ColorFilterOn() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\" + ColorFilterKey, "Active", 0) is 1;

    /// <summary>Runs what the Win+Ctrl+C shortcut runs; writing the registry alone has no effect.</summary>
    internal static void ToggleColorFilter()
    {
        // The shortcut does nothing while it is switched off in Settings, so allow it for a moment.
        const string path = @"HKEY_CURRENT_USER\" + ColorFilterKey, allowed = "HotkeyEnabled";
        var before = Registry.GetValue(path, allowed, null) as int? ?? 0;
        try
        {
            if (before != 1) Registry.SetValue(path, allowed, 1);
            using var p = Process.Start(new ProcessStartInfo(
                Path.Combine(Environment.SystemDirectory, "AtBroker.exe"),
                "/colorfiltershortcut /resettransferkeys") { UseShellExecute = false });
            p?.WaitForExit(2000);
        }
        catch (System.ComponentModel.Win32Exception e) { App.Log(e); }
        finally
        {
            if (before != 1) Registry.SetValue(path, allowed, before);
        }
    }
}
