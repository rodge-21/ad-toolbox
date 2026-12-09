using System.Collections.Generic;

namespace ADToolbox.Core.Models;

public class MicrosoftEntraUserDetails
{
    public string Id { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string UserPrincipalName { get; set; } = string.Empty;
    public string Mail { get; set; } = string.Empty;
    public bool? AccountEnabled { get; set; }

    public string GivenName { get; set; } = string.Empty;
    public string Surname { get; set; } = string.Empty;
    public string CompanyName { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
    public string JobTitle { get; set; } = string.Empty;
    public string OfficeLocation { get; set; } = string.Empty;
    public string MobilePhone { get; set; } = string.Empty;

    public string CreatedDateTime { get; set; } = string.Empty;

    public List<string> AssignedLicenseSkuIds { get; set; } = new List<string>();

    public List<string> AssignedApplications { get; set; } = new List<string>();

    public string AccountEnabledText => AccountEnabled.HasValue
        ? (AccountEnabled.Value ? "True" : "False")
        : "Unknown";
}
