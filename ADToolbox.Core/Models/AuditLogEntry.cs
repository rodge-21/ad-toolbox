namespace ADToolbox.Core.Models;

public class AuditLogEntry
{
    public int Id { get; set; }
    public DateTime Timestamp { get; set; }
    public string Action { get; set; } = "";
    public string AdminUsername { get; set; } = "";
    public string TargetUser { get; set; } = "";
    public string Domain { get; set; } = "";
    public string Status { get; set; } = ""; // "Success" or "Failed"
    public string Result { get; set; } = ""; // Success message or error message
    public int? PasswordLength { get; set; }
    public bool ChangeAtLogon { get; set; }
    public bool SpecialCharsEnabled { get; set; }
}
