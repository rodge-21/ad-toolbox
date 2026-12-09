using System.Text.Json;
using ADToolbox.Core.Interfaces;
using ADToolbox.Core.Models;

namespace ADToolbox.Core.Services;

public class ConnectionStorageService : IConnectionStorageService
{
    private readonly string _appFolder;
    private readonly string _connectionsFile;

    public ConnectionStorageService()
    {
        _appFolder = Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.ApplicationData),
            "ADToolbox");

        _connectionsFile = Path.Combine(
            _appFolder,
            "connections.json");
    }

    public async Task<List<ConnectionProfile>> LoadAsync()
    {
        if (!File.Exists(_connectionsFile))
        {
            return [];
        }

        string json = await File.ReadAllTextAsync(_connectionsFile);

        try
        {
            using var document = JsonDocument.Parse(json);

            if (document.RootElement.ValueKind == JsonValueKind.Array)
            {
                return LoadProfilesFromLegacyArray(document.RootElement);
            }

            if (document.RootElement.ValueKind == JsonValueKind.Object &&
                TryGetPropertyIgnoreCase(document.RootElement, "profiles", out var profilesElement) &&
                profilesElement.ValueKind == JsonValueKind.Array)
            {
                return JsonSerializer.Deserialize<List<ConnectionProfile>>(profilesElement.GetRawText()) ?? [];
            }

            return [];
        }
        catch
        {
            return JsonSerializer.Deserialize<List<ConnectionProfile>>(json) ?? [];
        }
    }

    public async Task<List<string>> LoadDisplayOrderAsync()
    {
        if (!File.Exists(_connectionsFile))
        {
            return [];
        }

        string json = await File.ReadAllTextAsync(_connectionsFile);

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return [];
            }

            if (!TryGetPropertyIgnoreCase(document.RootElement, "displayOrder", out var displayOrderElement) ||
                displayOrderElement.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var keys = new List<string>();
            foreach (var item in displayOrderElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String)
                {
                    continue;
                }

                var key = item.GetString()?.Trim();
                if (string.IsNullOrWhiteSpace(key))
                {
                    continue;
                }

                keys.Add(key);
            }

            return keys;
        }
        catch
        {
            return [];
        }
    }

    public async Task SaveDisplayOrderAsync(List<string> displayOrder)
    {
        var profiles = await LoadAsync();
        await SaveFileAsync(profiles, displayOrder);
    }

    public async Task SaveAsync(List<ConnectionProfile> profiles)
    {
        var displayOrder = await LoadDisplayOrderAsync();
        await SaveFileAsync(profiles, displayOrder);
    }

    public async Task<List<MicrosoftTenantProfile>> LoadLegacyMicrosoftTenantProfilesAsync()
    {
        if (!File.Exists(_connectionsFile))
        {
            return [];
        }

        var json = await File.ReadAllTextAsync(_connectionsFile);

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var tenants = new List<MicrosoftTenantProfile>();
            foreach (var element in document.RootElement.EnumerateArray())
            {
                var connectionType = GetOptionalString(element, "connectionType");
                if (!string.Equals(connectionType, "Microsoft365Tenant", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var tenantId = GetOptionalString(element, "tenantId");
                if (string.IsNullOrWhiteSpace(tenantId))
                {
                    continue;
                }

                tenants.Add(new MicrosoftTenantProfile
                {
                    FriendlyName = GetOptionalString(element, "name"),
                    TenantId = tenantId,
                    ClientId = string.Empty
                });
            }

            return tenants;
        }
        catch
        {
            return [];
        }
    }

    public async Task RemoveLegacyMicrosoftTenantProfilesAsync()
    {
        var adProfiles = await LoadAsync();
        await SaveAsync(adProfiles);
    }

    private async Task SaveFileAsync(List<ConnectionProfile> profiles, List<string> displayOrder)
    {
        Directory.CreateDirectory(_appFolder);

        var payload = new ConnectionsFileModel
        {
            Profiles = profiles,
            DisplayOrder = displayOrder
        };

        string json = JsonSerializer.Serialize(
            payload,
            new JsonSerializerOptions
            {
                WriteIndented = true
            });

        await File.WriteAllTextAsync(_connectionsFile, json);
    }

    private static List<ConnectionProfile> LoadProfilesFromLegacyArray(JsonElement rootArray)
    {
        var adProfiles = new List<ConnectionProfile>();
        foreach (var element in rootArray.EnumerateArray())
        {
            var connectionType = GetOptionalString(element, "connectionType");
            if (string.Equals(connectionType, "Microsoft365Tenant", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            adProfiles.Add(new ConnectionProfile
            {
                Name = GetOptionalString(element, "name"),
                Domain = GetOptionalString(element, "domain")
            });
        }

        return adProfiles;
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement element, string propertyName, out JsonElement property)
    {
        foreach (var candidate in element.EnumerateObject())
        {
            if (string.Equals(candidate.Name, propertyName, StringComparison.OrdinalIgnoreCase))
            {
                property = candidate.Value;
                return true;
            }
        }

        property = default;
        return false;
    }

    private static string GetOptionalString(JsonElement element, string propertyName)
    {
        JsonElement property = default;
        var found = false;

        foreach (var candidate in element.EnumerateObject())
        {
            if (string.Equals(candidate.Name, propertyName, StringComparison.OrdinalIgnoreCase))
            {
                property = candidate.Value;
                found = true;
                break;
            }
        }

        if (!found)
        {
            return string.Empty;
        }

        return property.ValueKind == JsonValueKind.String
            ? property.GetString()?.Trim() ?? string.Empty
            : string.Empty;
    }

    private sealed class ConnectionsFileModel
    {
        public List<ConnectionProfile> Profiles { get; set; } = [];

        public List<string> DisplayOrder { get; set; } = [];
    }
}