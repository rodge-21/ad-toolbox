namespace ADToolbox.Core.Models;

public class Microsoft365TenantInfo
{
    public string TenantName { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public List<string> VerifiedDomains { get; set; } = [];
}
