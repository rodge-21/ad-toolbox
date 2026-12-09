using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using ADToolbox.Core.Models;

namespace ADToolbox.Core.Services;

public class MicrosoftEntraGroupMembersService
{
    private static readonly JsonSerializerOptions GraphJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<List<MicrosoftEntraUserInfo>> GetGroupMembersAsync(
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

        var requestUri =
            $"https://graph.microsoft.com/v1.0/groups/{Uri.EscapeDataString(groupId)}/members/microsoft.graph.user?$top=999&$select=id,displayName,userPrincipalName,mail,accountEnabled";

        using var httpClient = new HttpClient();
        httpClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", graphSession.AccessToken);

        var members = new List<MicrosoftEntraUserInfo>();
        var nextLink = requestUri;

        while (!string.IsNullOrWhiteSpace(nextLink))
        {
            using var response = await httpClient.GetAsync(nextLink, cancellationToken);
            response.EnsureSuccessStatusCode();

            var payload = await response.Content.ReadAsStringAsync(cancellationToken);
            var page = JsonSerializer.Deserialize<MembersRoot>(payload, GraphJsonOptions) ?? new MembersRoot();

            if (page.Value is not null)
            {
                members.AddRange(page.Value.Select(u => new MicrosoftEntraUserInfo
                {
                    Id = u.Id ?? string.Empty,
                    DisplayName = u.DisplayName ?? string.Empty,
                    UserPrincipalName = u.UserPrincipalName ?? string.Empty,
                    Mail = u.Mail ?? string.Empty,
                    AccountEnabled = u.AccountEnabled
                }));
            }

            nextLink = page.NextLink;
        }

        return members
            .OrderBy(m => m.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private sealed class MembersRoot
    {
        public List<MemberItem>? Value { get; set; }

        [JsonPropertyName("@odata.nextLink")]
        public string? NextLink { get; set; }
    }

    private sealed class MemberItem
    {
        public string? Id { get; set; }
        public string? DisplayName { get; set; }
        public string? UserPrincipalName { get; set; }
        public string? Mail { get; set; }
        public bool? AccountEnabled { get; set; }
    }
}
