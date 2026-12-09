namespace ADToolbox.Core.Models;

public class LockedOutUserInfo
{
    public string DisplayName { get; set; } = string.Empty;
    public string SamAccountName { get; set; } = string.Empty;
    public bool IsLocked { get; set; } = true;
    public DateTime? LockedSince { get; set; }

    public string LockedStateText => IsLocked ? "Locked Out" : "Not Locked";

    public string LockedSinceText =>
        LockedSince.HasValue
            ? LockedSince.Value.ToString("yyyy-MM-dd hh:mm tt")
            : "(unavailable)";
}
