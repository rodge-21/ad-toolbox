namespace ADToolbox.Core.Models;

public class BulkImportCreatedCredential
{
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string SamAccountName { get; set; } = "";
    public string UserPrincipalName { get; set; } = "";
    public string TemporaryPassword { get; set; } = "";
    public bool MustChangeAtLogon { get; set; } = true;
}
