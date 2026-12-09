namespace ADToolbox.Core.Models;

public class MicrosoftTenantProfile
{
    public string FriendlyName { get; set; } = string.Empty;

    public string TenantId { get; set; } = string.Empty;

    public string ClientId { get; set; } = string.Empty;

    public string ConnectionIcon => "☁";

    public string ConnectionSubtitle => TenantId;

    public override string ToString()
    {
        return $"{FriendlyName} ({TenantId})";
    }
}
