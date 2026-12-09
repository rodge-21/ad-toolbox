using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ADToolbox.Core.Models;

namespace ADToolbox.Core.Services;

public class MicrosoftEntraCreateUserService
{
    private static readonly JsonSerializerOptions GraphJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public async Task<List<MicrosoftEntraVerifiedDomainInfo>> GetVerifiedDomainsAsync(
        MicrosoftGraphSessionContext graphSession,
        CancellationToken cancellationToken = default)
    {
        EnsureSession(graphSession);

        var requestUri = "https://graph.microsoft.com/v1.0/domains?$select=id,isDefault,isInitial,isVerified,authenticationType";

        using var httpClient = CreateHttpClient(graphSession);
        using var response = await httpClient.GetAsync(requestUri, cancellationToken);
        response.EnsureSuccessStatusCode();

        var payload = await response.Content.ReadAsStringAsync(cancellationToken);
        var root = JsonSerializer.Deserialize<DomainsRoot>(payload, GraphJsonOptions);
        var domains = root?.Value ?? [];

        return domains
            .Where(d => d.IsVerified == true && !string.IsNullOrWhiteSpace(d.Id))
            .Select(d => new MicrosoftEntraVerifiedDomainInfo
            {
                Name = d.Id ?? string.Empty,
                IsDefault = d.IsDefault == true,
                IsInitial = d.IsInitial == true,
                IsVerified = d.IsVerified == true,
                Type = d.AuthenticationType ?? string.Empty
            })
            .OrderByDescending(d => d.IsDefault)
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<bool> UserPrincipalNameExistsAsync(
        MicrosoftGraphSessionContext graphSession,
        string userPrincipalName,
        CancellationToken cancellationToken = default)
    {
        EnsureSession(graphSession);

        var escaped = userPrincipalName.Replace("'", "''").Trim();
        var filter = Uri.EscapeDataString($"userPrincipalName eq '{escaped}'");
        var requestUri = $"https://graph.microsoft.com/v1.0/users?$top=1&$select=id&$filter={filter}";

        using var httpClient = CreateHttpClient(graphSession);
        using var response = await httpClient.GetAsync(requestUri, cancellationToken);
        response.EnsureSuccessStatusCode();

        var payload = await response.Content.ReadAsStringAsync(cancellationToken);
        var root = JsonSerializer.Deserialize<UsersRoot>(payload, GraphJsonOptions);
        return (root?.Value?.Count ?? 0) > 0;
    }

    public async Task<List<MicrosoftEntraGroupInfo>> SearchGroupsAsync(
        MicrosoftGraphSessionContext graphSession,
        string? query,
        CancellationToken cancellationToken = default)
    {
        EnsureSession(graphSession);

        var requestUri = BuildGroupSearchRequestUri();

        using var httpClient = CreateHttpClient(graphSession);
        using var response = await httpClient.GetAsync(requestUri, cancellationToken);
        response.EnsureSuccessStatusCode();

        var payload = await response.Content.ReadAsStringAsync(cancellationToken);
        var root = JsonSerializer.Deserialize<GroupsRoot>(payload, GraphJsonOptions);
        var groups = root?.Value ?? [];

        var mapped = groups
            .Select(MapGroup)
            .Where(g => !string.IsNullOrWhiteSpace(g.GroupName));

        var trimmedQuery = query?.Trim();
        if (!string.IsNullOrWhiteSpace(trimmedQuery))
        {
            mapped = mapped.Where(g => g.GroupName.Contains(trimmedQuery, StringComparison.OrdinalIgnoreCase));
        }

        return mapped
            .OrderBy(g => g.GroupName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<MicrosoftEntraCreateUserOperationResult> CreateMemberUserAsync(
        MicrosoftGraphSessionContext graphSession,
        MicrosoftEntraCreateMemberUserRequest request,
        IReadOnlyCollection<MicrosoftEntraGroupInfo> selectedGroups,
        CancellationToken cancellationToken = default)
    {
        EnsureSession(graphSession);
        ValidateRequest(request);

        var payload = BuildCreateUserPayload(request);
        var json = JsonSerializer.Serialize(payload, GraphJsonOptions);

        using var httpClient = CreateHttpClient(graphSession);
        using var response = await httpClient.PostAsync(
            "https://graph.microsoft.com/v1.0/users",
            new StringContent(json, Encoding.UTF8, "application/json"),
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.Forbidden)
        {
            throw new InvalidOperationException(
                "Microsoft Graph denied user creation. Ensure delegated permissions include User.ReadWrite.All (or higher) and admin consent is granted.");
        }

        response.EnsureSuccessStatusCode();

        var responsePayload = await response.Content.ReadAsStringAsync(cancellationToken);
        var created = JsonSerializer.Deserialize<CreatedUserRoot>(responsePayload, GraphJsonOptions)
            ?? throw new InvalidOperationException("User create response was empty.");

        var createdUserId = created.Id?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(createdUserId))
        {
            throw new InvalidOperationException("Graph did not return a new user object ID.");
        }

        var result = new MicrosoftEntraCreateUserOperationResult
        {
            UserCreated = true,
            CreatedUserId = createdUserId,
            CreatedDisplayName = created.DisplayName ?? request.DisplayName,
            CreatedUserPrincipalName = created.UserPrincipalName ?? request.UserPrincipalName
        };

        if (selectedGroups.Count == 0)
        {
            return result;
        }

        foreach (var group in selectedGroups)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                await AddMemberToGroupAsync(httpClient, createdUserId, group.GroupId, cancellationToken);
                result.GroupAssignmentsSucceeded++;
            }
            catch
            {
                result.GroupAssignmentsFailed++;
                result.FailedGroupNames.Add(group.GroupName);
            }
        }

        return result;
    }

    private static object BuildCreateUserPayload(MicrosoftEntraCreateMemberUserRequest request)
    {
        return new
        {
            accountEnabled = request.AccountEnabled,
            displayName = request.DisplayName,
            mailNickname = request.MailNickname,
            userPrincipalName = request.UserPrincipalName,
            givenName = NullIfWhiteSpace(request.FirstName),
            surname = NullIfWhiteSpace(request.LastName),
            jobTitle = NullIfWhiteSpace(request.JobTitle),
            department = NullIfWhiteSpace(request.Department),
            companyName = NullIfWhiteSpace(request.CompanyName),
            officeLocation = NullIfWhiteSpace(request.OfficeLocation),
            employeeId = NullIfWhiteSpace(request.EmployeeId),
            employeeType = NullIfWhiteSpace(request.EmployeeType),
            businessPhones = string.IsNullOrWhiteSpace(request.BusinessPhone)
                ? null
                : new[] { request.BusinessPhone.Trim() },
            mobilePhone = NullIfWhiteSpace(request.MobilePhone),
            streetAddress = NullIfWhiteSpace(request.StreetAddress),
            city = NullIfWhiteSpace(request.City),
            state = NullIfWhiteSpace(request.State),
            postalCode = NullIfWhiteSpace(request.PostalCode),
            country = NullIfWhiteSpace(request.Country),
            passwordProfile = new
            {
                password = request.Password,
                forceChangePasswordNextSignIn = request.RequirePasswordChangeAtNextSignIn
            }
        };
    }

    private static async Task AddMemberToGroupAsync(
        HttpClient httpClient,
        string userId,
        string groupId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(groupId))
            throw new InvalidOperationException("Group ID is required for assignment.");

        var body = new Dictionary<string, string>
        {
            ["@odata.id"] = $"https://graph.microsoft.com/v1.0/directoryObjects/{userId}"
        };

        var endpoint = $"https://graph.microsoft.com/v1.0/groups/{Uri.EscapeDataString(groupId)}/members/$ref";
        var json = JsonSerializer.Serialize(body, GraphJsonOptions);

        using var response = await httpClient.PostAsync(
            endpoint,
            new StringContent(json, Encoding.UTF8, "application/json"),
            cancellationToken);

        response.EnsureSuccessStatusCode();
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

    private static string BuildGroupSearchRequestUri()
    {
        return "https://graph.microsoft.com/v1.0/groups?$top=999&$select=id,displayName,groupTypes,mailEnabled,securityEnabled";
    }

    private static string? NullIfWhiteSpace(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static HttpClient CreateHttpClient(MicrosoftGraphSessionContext graphSession)
    {
        var httpClient = new HttpClient();
        httpClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", graphSession.AccessToken);
        return httpClient;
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

    private static void ValidateRequest(MicrosoftEntraCreateMemberUserRequest request)
    {
        if (request is null)
            throw new InvalidOperationException("Create user request is required.");

        if (string.IsNullOrWhiteSpace(request.DisplayName))
            throw new InvalidOperationException("Display name is required.");

        if (string.IsNullOrWhiteSpace(request.Username))
            throw new InvalidOperationException("Username is required.");

        if (string.IsNullOrWhiteSpace(request.Domain))
            throw new InvalidOperationException("Domain is required.");

        if (string.IsNullOrWhiteSpace(request.MailNickname))
            throw new InvalidOperationException("Mail nickname is required.");

        if (string.IsNullOrWhiteSpace(request.Password))
            throw new InvalidOperationException("Password is required.");
    }

    private sealed class DomainsRoot
    {
        public List<DomainItem>? Value { get; set; }
    }

    private sealed class DomainItem
    {
        public string? Id { get; set; }
        public bool? IsDefault { get; set; }
        public bool? IsInitial { get; set; }
        public bool? IsVerified { get; set; }
        public string? AuthenticationType { get; set; }
    }

    private sealed class UsersRoot
    {
        public List<CreatedUserRoot>? Value { get; set; }
    }

    private sealed class CreatedUserRoot
    {
        public string? Id { get; set; }
        public string? DisplayName { get; set; }
        public string? UserPrincipalName { get; set; }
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
