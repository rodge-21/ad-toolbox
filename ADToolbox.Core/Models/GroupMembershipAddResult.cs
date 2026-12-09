using System.Collections.Generic;

namespace ADToolbox.Core.Models;

public class GroupMembershipAddResult
{
    public List<string> Added { get; set; } = new();
    public List<string> AlreadyMembers { get; set; } = new();
    public List<string> Failed { get; set; } = new();
}
