using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using ADToolbox.Core.Models;

namespace ADToolbox.Core.Services;

public class MicrosoftEntraGroupSearchService
{
    private static readonly JsonSerializerOptions GraphJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private const int DefaultPageSize = 100;

    public async Task<MicrosoftEntraPageResult<MicrosoftEntraGroupInfo>> GetGroupsPageAsync(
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
        var root = JsonSerializer.Deserialize<GroupsRoot>(payload, GraphJsonOptions) ?? new GroupsRoot();

        var groups = (root.Value ?? [])
            .Select(MapGroup)
            .OrderBy(g => g.GroupName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new MicrosoftEntraPageResult<MicrosoftEntraGroupInfo>
        {
            Items = groups,
            NextLink = root.NextLink
        };
    }

    // Legacy API retained for compatibility; now single-page + local filter only.
    public async Task<List<MicrosoftEntraGroupInfo>> SearchGroupsAsync(
        MicrosoftGraphSessionContext graphSession,
        string? searchQuery,
        CancellationToken cancellationToken = default)
    {
        var page = await GetGroupsPageAsync(graphSession, null, DefaultPageSize, cancellationToken);

        var query = searchQuery?.Trim();
        IEnumerable<MicrosoftEntraGroupInfo> result = page.Items;

        if (!string.IsNullOrWhiteSpace(query))
        {
            result = result.Where(g =>
                !string.IsNullOrWhiteSpace(g.GroupName) &&
                g.GroupName.Contains(query, StringComparison.OrdinalIgnoreCase));
        }

        return result
            .OrderBy(g => g.GroupName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static MicrosoftEntraGroupInfo MapGroup(GroupItem group)
    {
        return new MicrosoftEntraGroupInfo
        {
            GroupId = group.Id ?? string.Empty,
            GroupName = group.DisplayName ?? string.Empty,
            GroupType = ComputeGroupType(group)
        };
    }

    private static string ComputeGroupType(GroupItem group)
    {
        var hasUnified = group.GroupTypes?.Any(t => string.Equals(t, "Unified", StringComparison.OrdinalIgnoreCase)) == true;
        if (hasUnified)
            return "Microsoft 365";

        if (group.SecurityEnabled == true)
            return "Security";

        if (group.MailEnabled == true)
            return "Distribution";

        return "Unknown";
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
        return $"https://graph.microsoft.com/v1.0/groups?$top={size}&$select=id,displayName,groupTypes,mailEnabled,securityEnabled";
    }

    private sealed class GroupsRoot
    {
        public List<GroupItem>? Value { get; set; }

        [JsonPropertyName("@odata.nextLink")]
        public string? NextLink { get; set; }
    }

    private sealed class GroupItem
    {
        public string? Id { get; set; }
        public string? DisplayName { get; set; }
        public List<string>? GroupTypes { get; set; }
        public bool? MailEnabled { get; set; }
        public bool? SecurityEnabled { get; set; }
    }
}
