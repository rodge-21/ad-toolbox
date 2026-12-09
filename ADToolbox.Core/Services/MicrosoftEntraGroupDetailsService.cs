using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ADToolbox.Core.Models;

namespace ADToolbox.Core.Services;

public class MicrosoftEntraGroupDetailsService
{
    private static readonly JsonSerializerOptions GraphJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static void Log(string message)
    {
        Trace.WriteLine(message);
        Debugger.Log(0, "GraphGroupDetails", message + Environment.NewLine);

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

    public async Task<MicrosoftEntraGroupDetails> GetGroupDetailsAsync(
        MicrosoftGraphSessionContext graphSession,
        string groupId,
        CancellationToken cancellationToken = default)
    {
        if (graphSession is null)
            throw new InvalidOperationException("Microsoft Graph session context is required.");

        if (graphSession.IsDisposed)
            throw new InvalidOperationException("Microsoft Graph session is disconnected.");

        if (string.IsNullOrWhiteSpace(graphSession.AccessToken))
            throw new InvalidOperationException("Microsoft Graph session context is missing access token.");

        if (string.IsNullOrWhiteSpace(groupId))
            throw new InvalidOperationException("Group ID is required.");

        var detailsUri =
            $"https://graph.microsoft.com/v1.0/groups/{Uri.EscapeDataString(groupId)}?$select=id,displayName,description,groupTypes,mailEnabled,securityEnabled";

        Log($"[GraphGroupDetails] RequestUri={detailsUri}");

        using var httpClient = new HttpClient();
        httpClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", graphSession.AccessToken);

        using var detailsResponse = await httpClient.GetAsync(detailsUri, cancellationToken);
        Log($"[GraphGroupDetails] Details HTTP Status={(int)detailsResponse.StatusCode} {detailsResponse.StatusCode}");

        var detailsPayload = await detailsResponse.Content.ReadAsStringAsync(cancellationToken);
        Log($"[GraphGroupDetails] Details ResponseBody={detailsPayload}");

        detailsResponse.EnsureSuccessStatusCode();

        var item = JsonSerializer.Deserialize<GroupItem>(detailsPayload, GraphJsonOptions)
            ?? throw new InvalidOperationException("Microsoft Entra group details could not be retrieved.");

        var count = await TryGetMembershipCountAsync(httpClient, groupId, cancellationToken);

        return new MicrosoftEntraGroupDetails
        {
            GroupId = item.Id ?? string.Empty,
            GroupName = item.DisplayName ?? string.Empty,
            GroupType = ComputeGroupType(item),
            Description = item.Description ?? string.Empty,
            MailEnabled = item.MailEnabled,
            SecurityEnabled = item.SecurityEnabled,
            MembershipCount = count
        };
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
        Log($"[GraphGroupDetails] Count HTTP Status={(int)countResponse.StatusCode} {countResponse.StatusCode}");

        var countPayload = await countResponse.Content.ReadAsStringAsync(cancellationToken);
        Log($"[GraphGroupDetails] Count ResponseBody={countPayload}");

        if (!countResponse.IsSuccessStatusCode)
            return null;

        return int.TryParse(countPayload, out var count) ? count : null;
    }

    private static string ComputeGroupType(GroupItem item)
    {
        var hasUnified = item.GroupTypes?.Any(t => string.Equals(t, "Unified", StringComparison.OrdinalIgnoreCase)) == true;

        if (hasUnified)
            return "Microsoft 365";

        if (item.SecurityEnabled == true)
            return "Security";

        if (item.MailEnabled == true)
            return "Distribution";

        return "Unknown";
    }

    private sealed class GroupItem
    {
        public string? Id { get; set; }
        public string? DisplayName { get; set; }
        public string? Description { get; set; }
        public List<string>? GroupTypes { get; set; }
        public bool? MailEnabled { get; set; }
        public bool? SecurityEnabled { get; set; }
    }
}
