using System.IO;
using System.Text.Json;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SpearCAD.App.Localization;

/// <summary>
/// Runtime trilingual localization service supporting English (en), French (fr), and Arabic (ar).
/// Updates <see cref="CurrentFlowDirection"/> so the WPF shell mirrors cleanly to RTL for Arabic
/// while the CAD canvas remains locked to LeftToRight.
/// </summary>
public sealed class LocalizationService : ObservableObject
{
    private Dictionary<string, string> _strings = new(StringComparer.OrdinalIgnoreCase);
    private string _currentLanguage = "en";

    public LocalizationService()
    {
        LoadLanguage("en");
    }

    public string CurrentLanguage => _currentLanguage;

    public FlowDirection CurrentFlowDirection =>
        string.Equals(_currentLanguage, "ar", StringComparison.OrdinalIgnoreCase)
            ? FlowDirection.RightToLeft
            : FlowDirection.LeftToRight;

    public string this[string key] =>
        _strings.TryGetValue(key, out string? value) ? value : key;

    public void SetLanguage(string languageCode)
    {
        string normalized = languageCode.Trim().ToLowerInvariant();
        if (normalized is not ("en" or "fr" or "ar"))
        {
            normalized = "en";
        }

        if (string.Equals(_currentLanguage, normalized, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        LoadLanguage(normalized);
        OnPropertyChanged(nameof(CurrentLanguage));
        OnPropertyChanged(nameof(CurrentFlowDirection));
        OnPropertyChanged("Item[]");
    }

    public string Format(string key, params object[] args) =>
        string.Format(System.Globalization.CultureInfo.CurrentCulture, this[key], args);

    private void LoadLanguage(string languageCode)
    {
        _currentLanguage = languageCode;
        string path = Path.Combine(AppContext.BaseDirectory, "Resources", "Localization", $"{languageCode}.json");
        if (!File.Exists(path))
        {
            // Fallback to English if a resource file is missing.
            path = Path.Combine(AppContext.BaseDirectory, "Resources", "Localization", "en.json");
        }

        if (!File.Exists(path))
        {
            _strings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            return;
        }

        try
        {
            string json = File.ReadAllText(path);
            _strings = JsonSerializer.Deserialize<Dictionary<string, string>>(json)
                       ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            string fallbackPath = Path.Combine(AppContext.BaseDirectory, "Resources", "Localization", "en.json");
            if (!string.Equals(path, fallbackPath, StringComparison.OrdinalIgnoreCase) && File.Exists(fallbackPath))
            {
                try
                {
                    string fallbackJson = File.ReadAllText(fallbackPath);
                    _strings = JsonSerializer.Deserialize<Dictionary<string, string>>(fallbackJson)
                               ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    return;
                }
                catch
                {
                    // Fall back to empty dictionary below.
                }
            }

            _strings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }
}
