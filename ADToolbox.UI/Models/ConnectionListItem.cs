using ADToolbox.Core.Models;

namespace ADToolbox.UI.Models;

public class ConnectionListItem
{
    public string Name { get; private set; } = string.Empty;

    public string Subtitle { get; private set; } = string.Empty;

    public string Icon { get; private set; } = string.Empty;

    public string OrderKey { get; private set; } = string.Empty;

    public ConnectionProfile? ActiveDirectoryProfile { get; private set; }

    public MicrosoftTenantProfile? MicrosoftTenantProfile { get; private set; }

    private ConnectionListItem()
    {
    }

    public static ConnectionListItem FromAd(ConnectionProfile profile)
    {
        return new ConnectionListItem
        {
            Name = profile.Name,
            Subtitle = profile.Domain,
            Icon = "🖥",
            OrderKey = BuildAdOrderKey(profile),
            ActiveDirectoryProfile = profile
        };
    }

    public static ConnectionListItem FromMicrosoftTenant(MicrosoftTenantProfile profile)
    {
        return new ConnectionListItem
        {
            Name = profile.FriendlyName,
            Subtitle = profile.TenantId,
            Icon = "☁",
            OrderKey = BuildTenantOrderKey(profile),
            MicrosoftTenantProfile = profile
        };
    }

    public static string BuildAdOrderKey(ConnectionProfile profile)
    {
        return $"AD|{profile.Name?.Trim()}|{profile.Domain?.Trim()}";
    }

    public static string BuildTenantOrderKey(MicrosoftTenantProfile profile)
    {
        return $"ENTRA|{profile.TenantId?.Trim()}|{profile.FriendlyName?.Trim()}";
    }
}
