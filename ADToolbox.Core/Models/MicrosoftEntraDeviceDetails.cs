namespace ADToolbox.Core.Models;

public class MicrosoftEntraDeviceDetails
{
    public string Id { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string DeviceId { get; set; } = string.Empty;

    public string OperatingSystem { get; set; } = string.Empty;

    public string OperatingSystemVersion { get; set; } = string.Empty;

    public bool? AccountEnabled { get; set; }

    public string TrustType { get; set; } = string.Empty;

    public string ApproximateLastSignInDateTime { get; set; } = string.Empty;

    public string Manufacturer { get; set; } = string.Empty;

    public string Model { get; set; } = string.Empty;

    public string ProfileType { get; set; } = string.Empty;

    public string EnrollmentType { get; set; } = string.Empty;

    public string AccountEnabledText => AccountEnabled.HasValue
        ? (AccountEnabled.Value ? "True" : "False")
        : "Unknown";
}
