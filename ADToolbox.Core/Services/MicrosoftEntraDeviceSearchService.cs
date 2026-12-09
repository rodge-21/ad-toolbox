using System.Net.Http.Headers;
using System.Text.Json;
using ADToolbox.Core.Models;

namespace ADToolbox.Core.Services;

public class MicrosoftEntraDeviceSearchService
{
    private static readonly JsonSerializerOptions GraphJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private const int DefaultPageSize = 100;

    public async Task<MicrosoftEntraPageResult<MicrosoftEntraDeviceInfo>> GetDevicesPageAsync(
        MicrosoftGraphSessionContext graphSession,
        string? nextLink = null,
        int pageSize = DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        EnsureSession(graphSession);

        var requestUri = string.IsNullOrWhiteSpace(nextLink)
            ? BuildBrowseRequestUri(pageSize)
            : nextLink;

        using var httpClient = new HttpClient();
        httpClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", graphSession.AccessToken);

        using var response = await httpClient.GetAsync(requestUri, cancellationToken);
        response.EnsureSuccessStatusCode();

        var payload = await response.Content.ReadAsStringAsync(cancellationToken);
        var root = JsonSerializer.Deserialize<DevicesRoot>(payload, GraphJsonOptions);
        var devices = root?.Value ?? [];

        var mapped = devices.Select(d => new MicrosoftEntraDeviceInfo
        {
            Id = d.Id ?? string.Empty,
            DisplayName = d.DisplayName ?? string.Empty,
            DeviceId = d.DeviceId ?? string.Empty,
            OperatingSystem = d.OperatingSystem ?? string.Empty,
            OperatingSystemVersion = d.OperatingSystemVersion ?? string.Empty,
            AccountEnabled = d.AccountEnabled,
            TrustType = d.TrustType ?? string.Empty,
            ApproximateLastSignInDateTime = d.ApproximateLastSignInDateTime ?? string.Empty,
            RegisteredOwner = "Not available"
        })
        .OrderBy(d => d.DisplayName, StringComparer.OrdinalIgnoreCase)
        .ToList();

        await PopulateRegisteredOwnersAsync(httpClient, mapped, cancellationToken);

        return new MicrosoftEntraPageResult<MicrosoftEntraDeviceInfo>
        {
            Items = mapped,
            NextLink = root?.NextLink
        };
    }

    // Legacy API retained for compatibility; now single-page + local filter only.
    public async Task<List<MicrosoftEntraDeviceInfo>> SearchDevicesAsync(
        MicrosoftGraphSessionContext graphSession,
        string? searchQuery,
        CancellationToken cancellationToken = default)
    {
        var page = await GetDevicesPageAsync(graphSession, null, DefaultPageSize, cancellationToken);
        IEnumerable<MicrosoftEntraDeviceInfo> mapped = page.Items;

        var query = searchQuery?.Trim();
        if (!string.IsNullOrWhiteSpace(query))
        {
            mapped = mapped.Where(d =>
                (!string.IsNullOrWhiteSpace(d.DisplayName) && d.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(d.DeviceId) && d.DeviceId.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(d.OperatingSystem) && d.OperatingSystem.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(d.RegisteredOwner) && d.RegisteredOwner.Contains(query, StringComparison.OrdinalIgnoreCase)));
        }

        return mapped
            .OrderBy(d => d.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static async Task PopulateRegisteredOwnersAsync(
        HttpClient httpClient,
        IReadOnlyCollection<MicrosoftEntraDeviceInfo> devices,
        CancellationToken cancellationToken)
    {
        using var throttler = new SemaphoreSlim(6);

        var tasks = devices.Select(async d =>
        {
            if (string.IsNullOrWhiteSpace(d.Id))
                return;

            await throttler.WaitAsync(cancellationToken);
            try
            {
                d.RegisteredOwner = await GetRegisteredOwnerAsync(httpClient, d.Id, cancellationToken);
            }
            finally
            {
                throttler.Release();
            }
        });

        await Task.WhenAll(tasks);
    }

    private static async Task<string> GetRegisteredOwnerAsync(
        HttpClient httpClient,
        string deviceObjectId,
        CancellationToken cancellationToken)
    {
        var uri =
            $"https://graph.microsoft.com/v1.0/devices/{Uri.EscapeDataString(deviceObjectId)}/registeredUsers?$top=1&$select=displayName,userPrincipalName";

        using var response = await httpClient.GetAsync(uri, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return "Not available";

        var payload = await response.Content.ReadAsStringAsync(cancellationToken);
        var root = JsonSerializer.Deserialize<RegisteredUsersRoot>(payload, GraphJsonOptions);
        var owner = root?.Value?.FirstOrDefault();

        if (owner is null)
            return "Not available";

        if (!string.IsNullOrWhiteSpace(owner.DisplayName) && !string.IsNullOrWhiteSpace(owner.UserPrincipalName))
            return $"{owner.DisplayName} ({owner.UserPrincipalName})";

        if (!string.IsNullOrWhiteSpace(owner.DisplayName))
            return owner.DisplayName;

        if (!string.IsNullOrWhiteSpace(owner.UserPrincipalName))
            return owner.UserPrincipalName;

        return "Not available";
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

    private static string BuildBrowseRequestUri(int pageSize)
    {
        var size = Math.Clamp(pageSize, 1, 999);
        return $"https://graph.microsoft.com/v1.0/devices?$top={size}&$select=id,displayName,deviceId,operatingSystem,operatingSystemVersion,accountEnabled,trustType,approximateLastSignInDateTime";
    }

    private sealed class DevicesRoot
    {
        public List<DeviceItem>? Value { get; set; }

        [System.Text.Json.Serialization.JsonPropertyName("@odata.nextLink")]
        public string? NextLink { get; set; }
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
    }

    private sealed class RegisteredUsersRoot
    {
        public List<RegisteredUserItem>? Value { get; set; }
    }

    private sealed class RegisteredUserItem
    {
        public string? DisplayName { get; set; }
        public string? UserPrincipalName { get; set; }
    }
}
