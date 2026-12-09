namespace ADToolbox.Core.Models;

public class MicrosoftEntraCreateMemberUserRequest
{
    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string Username { get; set; } = string.Empty;

    public string Domain { get; set; } = string.Empty;

    public string MailNickname { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public bool RequirePasswordChangeAtNextSignIn { get; set; }

    public bool AccountEnabled { get; set; } = true;

    public string? JobTitle { get; set; }

    public string? Department { get; set; }

    public string? CompanyName { get; set; }

    public string? OfficeLocation { get; set; }

    public string? EmployeeId { get; set; }

    public string? EmployeeType { get; set; }

    public string? BusinessPhone { get; set; }

    public string? MobilePhone { get; set; }

    public string? StreetAddress { get; set; }

    public string? City { get; set; }

    public string? State { get; set; }

    public string? PostalCode { get; set; }

    public string? Country { get; set; }

    public string UserPrincipalName => $"{Username.Trim()}@{Domain.Trim()}";
}
