namespace ADToolbox.Core.Models;

public class BulkImportUser
{
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Department { get; set; } = "";
    public string Manager { get; set; } = "";

    /// <summary>
    /// Generate SAM account name from first and last name
    /// </summary>
    public string GetSamAccountName()
    {
        // Format: firstname.lastname (lowercase)
        return $"{FirstName.ToLower()}.{LastName.ToLower()}".Replace(" ", "");
    }
}
