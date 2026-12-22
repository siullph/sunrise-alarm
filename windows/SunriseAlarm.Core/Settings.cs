using System.Text.Json;

namespace SunriseAlarm.Core;

/// <summary>A color the user saved and named.</summary>
public sealed class ColorSlot
{
    public const int Max = 10;
    public string Name { get; set; } = "";
    public Rgb Color { get; set; }
}

public sealed class Settings
{
    public List<Alarm> Alarms { get; set; } = [];
    public List<ColorSlot> Colors { get; set; } = [];
    public int NextId { get; set; } = 1;

    // What the display had before the light changed it. Kept on disk, so it is put back
    // even if the app or the PC stopped halfway.
    public int? SavedBrightness { get; set; }
    public bool SavedNightLight { get; set; }
    public bool SavedColorFilter { get; set; }

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private string _path = "";

    public static Settings Load(string path)
    {
        Settings? s = null;
        try
        {
            if (File.Exists(path)) s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(path));
        }
        catch (Exception e) when (e is JsonException or FormatException or IOException)
        {
            // Keep the unreadable file for a look later instead of overwriting it.
            try { File.Copy(path, path + ".bad", true); } catch (IOException) { }
        }
        s ??= new Settings();
        s._path = path;
        return s;
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, Json));
        File.Move(temp, _path, true);
    }

    public void SaveAlarm(Alarm alarm)
    {
        if (alarm.Id == 0) alarm.Id = NextId++;
        Alarms.RemoveAll(a => a.Id == alarm.Id);
        Alarms.Add(alarm);
        Alarms = [.. Alarms.OrderBy(a => a.Hour).ThenBy(a => a.Minute)];
        Save();
    }
}
