using System.IO;
using System.Text.Json;

namespace SpearCAD.App.Services;

/// <summary>
/// Persisted per-user preferences for SpearCAD (language, canvas theme, and PDF Cartouche defaults).
/// </summary>
public sealed class UserAppSettings
{
    public string Language { get; set; } = "en";
    public bool IsLightCanvas { get; set; }
    public string PdfSchoolName { get; set; } = string.Empty;
    public string PdfStudentName { get; set; } = string.Empty;
    public string PdfClassName { get; set; } = string.Empty;
}

/// <summary>
/// Safely loads and atomically saves <see cref="UserAppSettings"/> in local app data.
/// </summary>
public static class AppSettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static string DefaultSettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SpearCAD",
        "settings.json");

    public static UserAppSettings Load(string? filePath = null)
    {
        string path = string.IsNullOrWhiteSpace(filePath) ? DefaultSettingsPath : filePath;
        if (!File.Exists(path))
        {
            return new UserAppSettings();
        }

        try
        {
            string json = File.ReadAllText(path);
            UserAppSettings? loaded = JsonSerializer.Deserialize<UserAppSettings>(json, JsonOptions);
            if (loaded is null)
            {
                return new UserAppSettings();
            }

            string lang = (loaded.Language ?? "en").Trim().ToLowerInvariant();
            loaded.Language = lang is "en" or "fr" or "ar" ? lang : "en";
            loaded.PdfSchoolName ??= string.Empty;
            loaded.PdfStudentName ??= string.Empty;
            loaded.PdfClassName ??= string.Empty;
            return loaded;
        }
        catch
        {
            return new UserAppSettings();
        }
    }

    public static void Save(UserAppSettings settings, string? filePath = null)
    {
        ArgumentNullException.ThrowIfNull(settings);

        string path = string.IsNullOrWhiteSpace(filePath) ? DefaultSettingsPath : filePath;
        string? directory = Path.GetDirectoryName(path);
        string tempPath = $"{path}.{Guid.NewGuid():N}.tmp";

        try
        {
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, path, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch
            {
                // Ignore temp cleanup failures for non-critical user preferences.
            }
        }
    }
}
