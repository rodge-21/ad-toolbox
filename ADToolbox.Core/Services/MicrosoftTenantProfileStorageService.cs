using System.Text.Json;
using ADToolbox.Core.Models;

namespace ADToolbox.Core.Services;

public class MicrosoftTenantProfileStorageService
{
    private readonly string _appFolder;
    private readonly string _tenantsFile;

    public MicrosoftTenantProfileStorageService()
    {
        _appFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ADToolbox");

        _tenantsFile = Path.Combine(_appFolder, "microsoftTenants.json");
    }

    public async Task<List<MicrosoftTenantProfile>> LoadAsync()
    {
        if (!File.Exists(_tenantsFile))
        {
            return [];
        }

        string json = await File.ReadAllTextAsync(_tenantsFile);
        return JsonSerializer.Deserialize<List<MicrosoftTenantProfile>>(json) ?? [];
    }

    public async Task SaveAsync(List<MicrosoftTenantProfile> profiles)
    {
        Directory.CreateDirectory(_appFolder);

        string json = JsonSerializer.Serialize(
            profiles,
            new JsonSerializerOptions
            {
                WriteIndented = true
            });

        await File.WriteAllTextAsync(_tenantsFile, json);
    }
}
