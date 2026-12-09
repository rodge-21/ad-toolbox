namespace ADToolbox.Core.Models;

public class DomainPasswordPolicyInfo
{
    public string Domain { get; set; } = string.Empty;
    public int MinimumPasswordLength { get; set; }
    public bool ComplexityEnabled { get; set; }
    public bool IsAvailable { get; set; }
    public string Message { get; set; } = string.Empty;
}
