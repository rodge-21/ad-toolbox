using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ADToolbox.Core.Models;

namespace ADToolbox.Core.Services;

public class MicrosoftEntraUserGroupMembershipService
{
    private static readonly JsonSerializerOptions GraphJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static void Log(string message)
    {
        Trace.WriteLine(message);
        Debugger.Log(0, "GraphUserGroups", message + Environment.NewLine);

        try
        {
            var appFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "ADToolbox");
            Directory.CreateDirectory(appFolder);
            var logPath = Path.Combine(appFolder, "graph-diagnostics.log");
            File.AppendAllText(logPath, $"{DateTime.UtcNow:O} {message}{Environment.NewLine}", Encoding.UTF8);
        }
        catch
        {
            // best effort logging
        }
    }

    public async Task<List<MicrosoftEntraUserGroupMembershipInfo>> GetUserGroupMembershipsAsync(
        MicrosoftGraphSessionContext graphSession,
        string userId,
        CancellationToken cancellationToken = default)
    {
        if (graphSession is null)
        {
            throw new InvalidOperationException("Microsoft Graph session context is required.");
        }

        if (graphSession.IsDisposed)
        {
            throw new InvalidOperationException("Microsoft Graph session is disconnected.");
        }

        if (string.IsNullOrWhiteSpace(graphSession.AccessToken))
        {
            throw new InvalidOperationException("Microsoft Graph session context is missing access token.");
        }

        if (string.IsNullOrWhiteSpace(userId))
        {
            throw new InvalidOperationException("User ID is required.");
        }

        var requestUri =
            $"https://graph.microsoft.com/v1.0/users/{Uri.EscapeDataString(userId)}/memberOf/microsoft.graph.group?$select=id,displayName,groupTypes,mailEnabled,securityEnabled";

        Log($"[GraphUserGroups] RequestUri={requestUri}");

        using var httpClient = new HttpClient();
        httpClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", graphSession.AccessToken);

        using var response = await httpClient.GetAsync(requestUri, cancellationToken);
        Log($"[GraphUserGroups] HTTP Status={(int)response.StatusCode} {response.StatusCode}");

        var payload = await response.Content.ReadAsStringAsync(cancellationToken);
        Log($"[GraphUserGroups] ResponseBody={payload}");

        response.EnsureSuccessStatusCode();

        var root = JsonSerializer.Deserialize<GroupsRoot>(payload, GraphJsonOptions);
        var items = root?.Value ?? [];

        var groups = items
            .Select(MapGroup)
            .OrderBy(g => g.GroupName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        await PopulateMemberCountsAsync(httpClient, groups, cancellationToken);

        return groups;
    }

    private static async Task PopulateMemberCountsAsync(
        HttpClient httpClient,
        IReadOnlyCollection<MicrosoftEntraUserGroupMembershipInfo> groups,
        CancellationToken cancellationToken)
    {
        // Keep concurrency modest to avoid overloading Graph while still filling the UI quickly.
        using var throttler = new SemaphoreSlim(6);

        var tasks = groups.Select(async g =>
        {
            if (string.IsNullOrWhiteSpace(g.GroupId))
                return;

            await throttler.WaitAsync(cancellationToken);
            try
            {
                g.MemberCount = await TryGetMembershipCountAsync(httpClient, g.GroupId, cancellationToken);
            }
            finally
            {
                throttler.Release();
            }
        });

        await Task.WhenAll(tasks);
    }

    private static async Task<int?> TryGetMembershipCountAsync(
        HttpClient httpClient,
        string groupId,
        CancellationToken cancellationToken)
    {
        var countUri =
            $"https://graph.microsoft.com/v1.0/groups/{Uri.EscapeDataString(groupId)}/members/$count";

        using var countRequest = new HttpRequestMessage(HttpMethod.Get, countUri);
        countRequest.Headers.Add("ConsistencyLevel", "eventual");

        using var countResponse = await httpClient.SendAsync(countRequest, cancellationToken);

        var countPayload = await countResponse.Content.ReadAsStringAsync(cancellationToken);
        Log($"[GraphUserGroups] Count GroupId={groupId} Status={(int)countResponse.StatusCode} {countResponse.StatusCode} Body={countPayload}");

        if (!countResponse.IsSuccessStatusCode)
            return null;

        return int.TryParse(countPayload, out var count)
            ? count
            : null;
    }

    private static MicrosoftEntraUserGroupMembershipInfo MapGroup(GroupItem item)
    {
        return new MicrosoftEntraUserGroupMembershipInfo
        {
            GroupId = item.Id ?? string.Empty,
            GroupName = item.DisplayName ?? string.Empty,
            GroupType = ComputeGroupType(item)
        };
    }

    private static string ComputeGroupType(GroupItem item)
    {
        var hasUnified = item.GroupTypes?.Any(t => string.Equals(t, "Unified", StringComparison.OrdinalIgnoreCase)) == true;

        if (hasUnified)
        {
            return "Microsoft 365";
        }

        if (item.SecurityEnabled == true)
        {
            return "Security";
        }

        if (item.MailEnabled == true)
        {
            return "Distribution";
        }

        return "Unknown";
    }

    private sealed class GroupsRoot
    {
        public List<GroupItem>? Value { get; set; }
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
