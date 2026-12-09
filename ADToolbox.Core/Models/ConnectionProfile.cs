namespace ADToolbox.Core.Models;

public class ConnectionProfile
{
    public string Name { get; set; } = string.Empty;

    public string Domain { get; set; } = string.Empty;

    public string ConnectionIcon => "🖥";

    public string ConnectionSubtitle => Domain;

    public override string ToString()
    {
        return $"{Name} ({Domain})";
    }
}
