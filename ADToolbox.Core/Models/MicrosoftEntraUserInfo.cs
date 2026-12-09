namespace ADToolbox.Core.Models;

public class MicrosoftEntraUserInfo
{
    public string Id { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string UserPrincipalName { get; set; } = string.Empty;

    public bool? AccountEnabled { get; set; }

    public string Mail { get; set; } = string.Empty;

    public string AccountEnabledText => AccountEnabled.HasValue
        ? (AccountEnabled.Value ? "True" : "False")
        : "Unknown";
}
