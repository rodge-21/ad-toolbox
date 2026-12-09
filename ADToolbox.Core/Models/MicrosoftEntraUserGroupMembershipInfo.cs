namespace ADToolbox.Core.Models;

public class MicrosoftEntraUserGroupMembershipInfo
{
    public string GroupId { get; set; } = string.Empty;
    public string GroupName { get; set; } = string.Empty;
    public string GroupType { get; set; } = string.Empty;

    public int? MemberCount { get; set; }

    public string MemberCountText => MemberCount.HasValue ? MemberCount.Value.ToString() : "-";
}
