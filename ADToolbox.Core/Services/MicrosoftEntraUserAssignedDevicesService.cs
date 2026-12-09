using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using ADToolbox.Core.Models;

namespace ADToolbox.Core.Services;

public class MicrosoftEntraUserAssignedDevicesService
{
    private static readonly JsonSerializerOptions GraphJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<List<MicrosoftEntraUserAssignedDeviceInfo>> GetAssignedDevicesAsync(
        MicrosoftGraphSessionContext graphSession,
        string userId,
        CancellationToken cancellationToken = default)
    {
        EnsureSession(graphSession);

        if (string.IsNullOrWhiteSpace(userId))
            throw new InvalidOperationException("User ID is required.");

        var requestUri =
            $"https://graph.microsoft.com/v1.0/users/{Uri.EscapeDataString(userId)}/registeredDevices/microsoft.graph.device?$top=200&$select=id,displayName,deviceId,operatingSystem,trustType,approximateLastSignInDateTime,isCompliant";

        using var httpClient = new HttpClient();
        httpClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", graphSession.AccessToken);

        using var response = await httpClient.GetAsync(requestUri, cancellationToken);
        response.EnsureSuccessStatusCode();

        var payload = await response.Content.ReadAsStringAsync(cancellationToken);
        var root = JsonSerializer.Deserialize<DevicesRoot>(payload, GraphJsonOptions);

        var devices = root?.Value ?? [];

        return devices
            .Select(Map)
            .OrderBy(d => d.DeviceName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static MicrosoftEntraUserAssignedDeviceInfo Map(DeviceItem item)
    {
        var compliance = item.IsCompliant.HasValue
            ? (item.IsCompliant.Value ? "Compliant" : "Non-compliant")
            : "Not available";

        return new MicrosoftEntraUserAssignedDeviceInfo
        {
            DeviceName = item.DisplayName ?? "Not Set",
            OperatingSystem = item.OperatingSystem ?? "Not Set",
            JoinType = string.IsNullOrWhiteSpace(item.TrustType) ? "Not Set" : item.TrustType,
            ComplianceState = compliance,
            LastSignIn = string.IsNullOrWhiteSpace(item.ApproximateLastSignInDateTime)
                ? "Not available"
                : item.ApproximateLastSignInDateTime,
            DeviceId = string.IsNullOrWhiteSpace(item.DeviceId) ? "Not Set" : item.DeviceId,
            ObjectId = item.Id ?? string.Empty
        };
    }

    private static void EnsureSession(MicrosoftGraphSessionContext graphSession)
    {
        if (graphSession is null)
            throw new InvalidOperationException("Microsoft Graph session context is required.");

        if (graphSession.IsDisposed)
            throw new InvalidOperationException("Microsoft Graph session is disconnected.");

        if (string.IsNullOrWhiteSpace(graphSession.AccessToken))
            throw new InvalidOperationException("Microsoft Graph session context is missing access token.");
    }

    private sealed class DevicesRoot
    {
        public List<DeviceItem>? Value { get; set; }

        [JsonPropertyName("@odata.nextLink")]
        public string? NextLink { get; set; }
    }

    private sealed class DeviceItem
    {
        public string? Id { get; set; }
        public string? DisplayName { get; set; }
        public string? DeviceId { get; set; }
        public string? OperatingSystem { get; set; }
        public string? TrustType { get; set; }
        public string? ApproximateLastSignInDateTime { get; set; }
        public bool? IsCompliant { get; set; }
    }
}
