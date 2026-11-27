using System;
using System.IO;
using System.Text.Json;

namespace MinimalistVideoPlayer.Services;

public sealed class AppSettings
{
    public string Theme { get; set; } = "Dark";          // Dark | Light | System
    public double DefaultSpeed { get; set; } = 1.0;
    public int DefaultVolume { get; set; } = 80;         // 0-100
    public int SeekSeconds { get; set; } = 10;           // 5 | 10 | 15 | 30
    public bool HardwareAcceleration { get; set; } = true;
    public string SubtitleSize { get; set; } = "Normal"; // Small | Normal | Large
    public int SubtitleDelayMs { get; set; } = 0;
    public string Language { get; set; } = "English";

    public static readonly int[] SeekChoices = { 5, 10, 15, 30 };

    /// <summary>Repairs invalid values so a damaged settings file can never break the app.</summary>
    public void Sanitize()
    {
        if (Theme != "Dark" && Theme != "Light" && Theme != "System") Theme = "Dark";
        if (SubtitleSize != "Small" && SubtitleSize != "Normal" && SubtitleSize != "Large") SubtitleSize = "Normal";
        DefaultVolume = Math.Clamp(DefaultVolume, 0, 100);
        SubtitleDelayMs = Math.Clamp(SubtitleDelayMs, -60000, 60000);
        if (Array.IndexOf(SeekChoices, SeekSeconds) < 0) SeekSeconds = 10;
        double[] speeds = { 0.25, 0.5, 0.75, 1.0, 1.25, 1.5, 1.75, 2.0 };
        if (Array.IndexOf(speeds, DefaultSpeed) < 0) DefaultSpeed = 1.0;
        if (string.IsNullOrWhiteSpace(Language)) Language = "English";
    }
}

public sealed class SettingsService
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    readonly string _path = Path.Combine(Log.Folder, "settings.json");

    public AppSettings Current { get; private set; } = new();

    public void Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path), Json);
                if (loaded != null) Current = loaded;
            }
        }
        catch (Exception ex)
        {
            Log.Error("Settings file invalid, using defaults", ex);
            Current = new AppSettings();
        }
        Current.Sanitize();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Log.Folder);
            Current.Sanitize();
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Current, Json));
            File.Move(tmp, _path, true);
        }
        catch (Exception ex)
        {
            Log.Error("Could not save settings", ex);
        }
    }
}
