using System.Net.Http.Headers;
using System.Text.Json;
using ADToolbox.Core.Models;

namespace ADToolbox.Core.Services;

public class MicrosoftEntraDeviceDetailsService
{
    private static readonly JsonSerializerOptions GraphJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<MicrosoftEntraDeviceDetails> GetDeviceDetailsAsync(
        MicrosoftGraphSessionContext graphSession,
        string deviceId,
        CancellationToken cancellationToken = default)
    {
        EnsureSession(graphSession);

        if (string.IsNullOrWhiteSpace(deviceId))
            throw new InvalidOperationException("Device ID is required.");

        var requestUri =
            $"https://graph.microsoft.com/v1.0/devices/{Uri.EscapeDataString(deviceId)}?$select=id,displayName,deviceId,operatingSystem,operatingSystemVersion,accountEnabled,trustType,approximateLastSignInDateTime,manufacturer,model,profileType,enrollmentType";

        using var httpClient = new HttpClient();
        httpClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", graphSession.AccessToken);

        using var response = await httpClient.GetAsync(requestUri, cancellationToken);
        response.EnsureSuccessStatusCode();

        var payload = await response.Content.ReadAsStringAsync(cancellationToken);
        var item = JsonSerializer.Deserialize<DeviceItem>(payload, GraphJsonOptions)
            ?? throw new InvalidOperationException("Microsoft Entra device details could not be retrieved.");

        return new MicrosoftEntraDeviceDetails
        {
            Id = item.Id ?? string.Empty,
            DisplayName = item.DisplayName ?? string.Empty,
            DeviceId = item.DeviceId ?? string.Empty,
            OperatingSystem = item.OperatingSystem ?? string.Empty,
            OperatingSystemVersion = item.OperatingSystemVersion ?? string.Empty,
            AccountEnabled = item.AccountEnabled,
            TrustType = item.TrustType ?? string.Empty,
            ApproximateLastSignInDateTime = item.ApproximateLastSignInDateTime ?? string.Empty,
            Manufacturer = item.Manufacturer ?? string.Empty,
            Model = item.Model ?? string.Empty,
            ProfileType = item.ProfileType ?? string.Empty,
            EnrollmentType = item.EnrollmentType ?? string.Empty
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

    private sealed class DeviceItem
    {
        public string? Id { get; set; }
        public string? DisplayName { get; set; }
        public string? DeviceId { get; set; }
        public string? OperatingSystem { get; set; }
        public string? OperatingSystemVersion { get; set; }
        public bool? AccountEnabled { get; set; }
        public string? TrustType { get; set; }
        public string? ApproximateLastSignInDateTime { get; set; }
        public string? Manufacturer { get; set; }
        public string? Model { get; set; }
        public string? ProfileType { get; set; }
        public string? EnrollmentType { get; set; }
    }
}
