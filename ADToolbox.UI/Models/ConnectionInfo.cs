namespace ADToolbox.UI.Models;

public class ConnectionInfo
{
    public string? ConnectionType { get; set; }

    // Active Directory profile fields
    public string? Name { get; set; }
    public string? Domain { get; set; }

    // Microsoft Entra profile fields
    public string? FriendlyName { get; set; }
    public string? TenantId { get; set; }
    public string? ClientId { get; set; }
}
