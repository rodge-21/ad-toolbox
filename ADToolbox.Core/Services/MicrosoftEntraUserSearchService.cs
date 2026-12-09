using System.Net.Http.Headers;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using ADToolbox.Core.Models;

namespace ADToolbox.Core.Services;

public class MicrosoftEntraUserSearchService
{
    private static readonly JsonSerializerOptions GraphJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private const int DefaultPageSize = 100;

    private static void Log(string message)
    {
        Trace.WriteLine(message);
        Debugger.Log(0, "GraphUsers", message + Environment.NewLine);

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

    public async Task<MicrosoftEntraPageResult<MicrosoftEntraUserInfo>> GetUsersPageAsync(
        MicrosoftGraphSessionContext graphSession,
        string? nextLink = null,
        int pageSize = DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (graphSession is null)
            {
                throw new InvalidOperationException("Microsoft Graph session context is required.");
            }

            if (string.IsNullOrWhiteSpace(graphSession.AccessToken))
            {
                throw new InvalidOperationException("Microsoft Graph session context is missing access token.");
            }

            if (graphSession.IsDisposed)
            {
                throw new InvalidOperationException("Microsoft Graph session is disconnected.");
            }

            var requestUri = string.IsNullOrWhiteSpace(nextLink)
                ? BuildBrowseRequestUri(pageSize)
                : nextLink;

            Log($"[GraphUsers] Browse RequestUri={requestUri}");

            using var httpClient = new HttpClient();
            httpClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", graphSession.AccessToken);

            using var response = await httpClient.GetAsync(requestUri, cancellationToken);
            Log($"[GraphUsers] Browse HTTP Status={(int)response.StatusCode} {response.StatusCode}");

            var payload = await response.Content.ReadAsStringAsync(cancellationToken);
            Log($"[GraphUsers] Browse ResponseBody={payload}");

            response.EnsureSuccessStatusCode();

            var root = JsonSerializer.Deserialize<UsersRoot>(payload, GraphJsonOptions) ?? new UsersRoot();
            var users = root.Value ?? [];

            return new MicrosoftEntraPageResult<MicrosoftEntraUserInfo>
            {
                Items = MapUsers(users),
                NextLink = root.NextLink
            };
        }
        catch (Exception ex)
        {
            Log("[GraphUsers] User browse page failed.");
            Log($"[GraphUsers] Exception={ex}");
            throw;
        }
    }

    // Legacy search API retained for compatibility; now backed by browse + local contains filter.
    public async Task<List<MicrosoftEntraUserInfo>> SearchUsersAsync(
        MicrosoftGraphSessionContext graphSession,
        string? searchQuery,
        CancellationToken cancellationToken = default)
    {
        var page = await GetUsersPageAsync(graphSession, null, DefaultPageSize, cancellationToken);
        var mapped = page.Items;

        var trimmedQuery = searchQuery?.Trim();
        if (string.IsNullOrWhiteSpace(trimmedQuery))
            return mapped;

        return mapped
            .Where(u =>
                (!string.IsNullOrWhiteSpace(u.DisplayName) && u.DisplayName.Contains(trimmedQuery, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(u.UserPrincipalName) && u.UserPrincipalName.Contains(trimmedQuery, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(u.Mail) && u.Mail.Contains(trimmedQuery, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    private static List<UserItem> DeserializeUsers(string payload)
    {
        var root = JsonSerializer.Deserialize<UsersRoot>(payload, GraphJsonOptions);
        return root?.Value ?? [];
    }

    private static List<MicrosoftEntraUserInfo> MapUsers(IEnumerable<UserItem> users)
    {
        return users
            .Select(u => new MicrosoftEntraUserInfo
            {
                Id = u.Id ?? string.Empty,
                DisplayName = u.DisplayName ?? string.Empty,
                UserPrincipalName = u.UserPrincipalName ?? string.Empty,
                AccountEnabled = u.AccountEnabled,
                Mail = u.Mail ?? string.Empty
            })
            .ToList();
    }

    private static string BuildBrowseRequestUri(int pageSize)
    {
        var size = Math.Clamp(pageSize, 1, 999);
        return $"https://graph.microsoft.com/v1.0/users?$top={size}&$select=id,displayName,userPrincipalName,accountEnabled,mail";
    }

    private sealed class UsersRoot
    {
        public List<UserItem>? Value { get; set; }

        [System.Text.Json.Serialization.JsonPropertyName("@odata.nextLink")]
        public string? NextLink { get; set; }
    }

    private sealed class UserItem
    {
        public string? Id { get; set; }
        public string? DisplayName { get; set; }
        public string? UserPrincipalName { get; set; }
        public bool? AccountEnabled { get; set; }
        public string? Mail { get; set; }
    }
}
