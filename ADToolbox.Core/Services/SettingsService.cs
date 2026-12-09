using System.Text.Json;
using System.Text.Json.Serialization;
using ADToolbox.Core.Models;

namespace ADToolbox.Core.Services;

public class SettingsService
{
    private readonly string _settingsPath;
    private ApplicationSettings _settings = new();
    private readonly JsonSerializerOptions _jsonOptions;

    public SettingsService()
    {
        _settingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ADToolbox",
            "settings.json");

        _jsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        LoadSettings();
    }

    public ApplicationSettings GetSettings() => _settings;

    public DomainSettings GetDomainSettings(string domain)
    {
        if (_settings.DomainSettings.TryGetValue(domain, out var settings))
        {
            return settings;
        }

        return _settings.DefaultSettings;
    }

    public bool HasDomainSettings(string domain)
    {
        return _settings.DomainSettings.ContainsKey(domain);
    }

    public bool EnsureDomainSettingsInitializedFromPolicy(string domain, int minimumPasswordLength)
    {
        if (string.IsNullOrWhiteSpace(domain))
            return false;

        if (HasDomainSettings(domain))
            return false;

        var baseSettings = _settings.DefaultSettings;
        var seededSettings = new DomainSettings
        {
            Domain = domain,
            ChangePasswordAtLogonDefault = baseSettings.ChangePasswordAtLogonDefault,
            IncludeSpecialCharacters = baseSettings.IncludeSpecialCharacters,
            GeneratedPasswordLength = Math.Max(minimumPasswordLength, 1),
            LastModified = DateTime.UtcNow.ToString("O")
        };

        _settings.DomainSettings[domain] = seededSettings;
        SaveSettings();
        return true;
    }

    public void SaveDomainSettings(string domain, DomainSettings settings)
    {
        settings.Domain = domain;
        settings.LastModified = DateTime.UtcNow.ToString("O");

        _settings.DomainSettings[domain] = settings;
        SaveSettings();
    }

    public void SaveDefaultSettings(DomainSettings settings)
    {
        settings.LastModified = DateTime.UtcNow.ToString("O");
        _settings.DefaultSettings = settings;
        SaveSettings();
    }

    public string? GetLastUsername(string domain)
    {
        if (_settings.LastUsernames.TryGetValue(domain, out var username))
        {
            return username;
        }
        return null;
    }

    public void SaveLastUsername(string domain, string username)
    {
        _settings.LastUsernames[domain] = username;
        SaveSettings();
    }

    private void LoadSettings()
    {
        try
        {
            if (File.Exists(_settingsPath))
            {
                string json = File.ReadAllText(_settingsPath);
                var loaded = JsonSerializer.Deserialize<ApplicationSettings>(json, _jsonOptions);
                if (loaded is not null)
                {
                    _settings = loaded;
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to load settings: {ex.Message}");
        }
    }

    private void SaveSettings()
    {
        try
        {
            var directory = Path.GetDirectoryName(_settingsPath);
            if (directory is not null && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string json = JsonSerializer.Serialize(_settings, _jsonOptions);
            File.WriteAllText(_settingsPath, json);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to save settings: {ex.Message}");
        }
    }
}
