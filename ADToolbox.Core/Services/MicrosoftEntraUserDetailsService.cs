using System;
using System.Threading;
using System.Threading.Tasks;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using ADToolbox.Core.Models;

namespace ADToolbox.Core.Services;

public class MicrosoftEntraUserDetailsService
{
    private static readonly JsonSerializerOptions GraphJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<MicrosoftEntraUserDetails> GetUserDetailsAsync(
        MicrosoftGraphSessionContext graphSession,
        string userId,
        CancellationToken cancellationToken = default)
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

        if (string.IsNullOrWhiteSpace(userId))
        {
            throw new InvalidOperationException("User ID is required.");
        }

        var requestUri =
            $"https://graph.microsoft.com/v1.0/users/{Uri.EscapeDataString(userId)}?$select=id,displayName,userPrincipalName,mail,accountEnabled,givenName,surname,companyName,department,jobTitle,officeLocation,mobilePhone,createdDateTime,assignedLicenses";

        using var httpClient = new HttpClient();
        httpClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", graphSession.AccessToken);

        using var response = await httpClient.GetAsync(requestUri, cancellationToken);
        response.EnsureSuccessStatusCode();

        var payload = await response.Content.ReadAsStringAsync(cancellationToken);
        var item = JsonSerializer.Deserialize<UserItem>(payload, GraphJsonOptions)
            ?? throw new InvalidOperationException("Microsoft Entra user details could not be retrieved.");

        var details = new MicrosoftEntraUserDetails
        {
            Id = item.Id ?? string.Empty,
            DisplayName = item.DisplayName ?? string.Empty,
            UserPrincipalName = item.UserPrincipalName ?? string.Empty,
            Mail = item.Mail ?? string.Empty,
            AccountEnabled = item.AccountEnabled,
            GivenName = item.GivenName ?? string.Empty,
            Surname = item.Surname ?? string.Empty,
            CompanyName = item.CompanyName ?? string.Empty,
            Department = item.Department ?? string.Empty,
            JobTitle = item.JobTitle ?? string.Empty,
            OfficeLocation = item.OfficeLocation ?? string.Empty,
            MobilePhone = item.MobilePhone ?? string.Empty,
            CreatedDateTime = item.CreatedDateTime ?? string.Empty,
            AssignedLicenseSkuIds = item.AssignedLicenses?
                .Where(l => !string.IsNullOrWhiteSpace(l.SkuId))
                .Select(l => l.SkuId!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList() ?? []
        };

        details.AssignedApplications = await GetAssignedApplicationsAsync(
            httpClient,
            userId,
            cancellationToken);

        return details;
    }

    private static async Task<List<string>> GetAssignedApplicationsAsync(
        HttpClient httpClient,
        string userId,
        CancellationToken cancellationToken)
    {
        var endpoint =
            $"https://graph.microsoft.com/v1.0/users/{Uri.EscapeDataString(userId)}/appRoleAssignments?$select=resourceDisplayName";

        using var response = await httpClient.GetAsync(endpoint, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return [];
        }

        var payload = await response.Content.ReadAsStringAsync(cancellationToken);
        var root = JsonSerializer.Deserialize<AppRoleAssignmentRoot>(payload, GraphJsonOptions);

        return root?.Value?
            .Where(a => !string.IsNullOrWhiteSpace(a.ResourceDisplayName))
            .Select(a => a.ResourceDisplayName!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(a => a, StringComparer.OrdinalIgnoreCase)
            .ToList() ?? [];
    }

    private sealed class UserItem
    {
        public string? Id { get; set; }
        public string? DisplayName { get; set; }
        public string? UserPrincipalName { get; set; }
        public string? Mail { get; set; }
        public bool? AccountEnabled { get; set; }
        public string? GivenName { get; set; }
        public string? Surname { get; set; }
        public string? CompanyName { get; set; }
        public string? Department { get; set; }
        public string? JobTitle { get; set; }
        public string? OfficeLocation { get; set; }
        public string? MobilePhone { get; set; }
        public string? CreatedDateTime { get; set; }
        public List<AssignedLicenseItem>? AssignedLicenses { get; set; }
    }

    private sealed class AssignedLicenseItem
    {
        [JsonPropertyName("skuId")]
        public string? SkuId { get; set; }
    }

    private sealed class AppRoleAssignmentRoot
    {
        public List<AppRoleAssignmentItem>? Value { get; set; }
    }

    private sealed class AppRoleAssignmentItem
    {
        public string? ResourceDisplayName { get; set; }
    }
}
