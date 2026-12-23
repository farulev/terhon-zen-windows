#nullable enable
using System;
using System.IO;
using System.Text.Json;
using TerhonZen.Core.Catalog;
using TerhonZen.Core.Localization;

namespace TerhonZen.Windows.Services;

public sealed class UserSettings
{
    public int SelectedSoundIndex { get; set; } = 0;
    public bool SilentMode { get; set; } = false;
    public bool ScenePhotoEnabled { get; set; } = true;
    public float MasterVolume { get; set; } = SoundCatalog.DefaultVolume;
    public AppLanguage Language { get; set; } = AppLanguage.Ru;
    public string? ProLicenseKey { get; set; }
    public string? CustomAiBaseUrl { get; set; }
    public string? CustomAiApiKey { get; set; }
    public string? CustomAiModel { get; set; }
}

public static class SettingsStore
{
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TerhonZen",
        "settings.json");

    public static UserSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                return JsonSerializer.Deserialize<UserSettings>(json) ?? new UserSettings();
            }
        }
        catch
        {
            // Fall back to defaults
        }
        return new UserSettings();
    }

    public static void Save(UserSettings settings)
    {
        try
        {
            var dir = Path.GetDirectoryName(SettingsPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(SettingsPath, json);
        }
        catch
        {
            // Ignore write errors
        }
    }
}
