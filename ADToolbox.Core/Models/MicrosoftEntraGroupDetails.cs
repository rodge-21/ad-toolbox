namespace ADToolbox.Core.Models;

public class MicrosoftEntraGroupDetails
{
    public string GroupId { get; set; } = string.Empty;
    public string GroupName { get; set; } = string.Empty;
    public string GroupType { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public bool? MailEnabled { get; set; }
    public bool? SecurityEnabled { get; set; }
    public int? MembershipCount { get; set; }

    public string MailEnabledText => MailEnabled.HasValue
        ? (MailEnabled.Value ? "True" : "False")
        : "Unknown";

    public string SecurityEnabledText => SecurityEnabled.HasValue
        ? (SecurityEnabled.Value ? "True" : "False")
        : "Unknown";

    public string MembershipCountText => MembershipCount.HasValue
        ? MembershipCount.Value.ToString()
        : "Not Available";
}
