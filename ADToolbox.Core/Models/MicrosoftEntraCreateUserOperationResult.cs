namespace ADToolbox.Core.Models;

public class MicrosoftEntraCreateUserOperationResult
{
    public bool UserCreated { get; set; }

    public string CreatedUserId { get; set; } = string.Empty;

    public string CreatedDisplayName { get; set; } = string.Empty;

    public string CreatedUserPrincipalName { get; set; } = string.Empty;

    public int GroupAssignmentsSucceeded { get; set; }

    public int GroupAssignmentsFailed { get; set; }

    public List<string> FailedGroupNames { get; set; } = [];
}
