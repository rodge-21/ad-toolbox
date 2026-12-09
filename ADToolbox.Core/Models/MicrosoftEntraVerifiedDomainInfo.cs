namespace ADToolbox.Core.Models;

public class MicrosoftEntraVerifiedDomainInfo
{
    public string Name { get; set; } = string.Empty;

    public bool IsDefault { get; set; }

    public bool IsInitial { get; set; }

    public bool IsVerified { get; set; }

    public string Type { get; set; } = string.Empty;

    public override string ToString() => Name;
}
