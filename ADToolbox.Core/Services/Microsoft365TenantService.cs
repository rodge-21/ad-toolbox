using System.Net.Http.Headers;
using System.Text.Json;
using ADToolbox.Core.Models;
using ADToolbox.Core.Interfaces;
using System.Diagnostics;
using System.Text;

namespace ADToolbox.Core.Services;

public class Microsoft365TenantService
{
    private readonly IGraphAuthenticationService _graphAuthenticationService;
    private static readonly JsonSerializerOptions GraphJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static void Log(string message)
    {
        Trace.WriteLine(message);
        Debugger.Log(0, "GraphTenant", message + Environment.NewLine);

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

    public Microsoft365TenantService(IGraphAuthenticationService? graphAuthenticationService = null)
    {
        _graphAuthenticationService = graphAuthenticationService ?? new GraphAuthenticationService();
    }

    public async Task<MicrosoftGraphSessionContext> AuthenticateAsync(
        MicrosoftTenantProfile tenantProfile,
        CancellationToken cancellationToken = default)
    {
        return await _graphAuthenticationService.AuthenticateInteractiveAsync(tenantProfile, cancellationToken);
    }

    public async Task<Microsoft365TenantInfo> ConnectAndLoadTenantInfoAsync(
        MicrosoftGraphSessionContext graphSession,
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

            var requestUri = "https://graph.microsoft.com/v1.0/organization?$select=id,displayName,verifiedDomains";
            Log($"[GraphTenant] Starting tenant info retrieval. TenantId={graphSession.TenantProfile.TenantId}, Account={graphSession.AccountUsername ?? "(null)"}");
            Log($"[GraphTenant] RequestUri={requestUri}");

            using var httpClient = new HttpClient();
            httpClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", graphSession.AccessToken);

            using var response = await httpClient.GetAsync(requestUri, cancellationToken);

            Log($"[GraphTenant] HTTP Status={(int)response.StatusCode} {response.StatusCode}");

            var payload = await response.Content.ReadAsStringAsync(cancellationToken);
            Log($"[GraphTenant] ResponseBody={payload}");

            response.EnsureSuccessStatusCode();

            OrganizationRoot? root;
            try
            {
                root = JsonSerializer.Deserialize<OrganizationRoot>(payload, GraphJsonOptions);
            }
            catch (Exception ex)
            {
                Log("[GraphTenant] JSON deserialization failed.");
                Log(ex.ToString());
                throw;
            }

            var org = root?.Value?.FirstOrDefault()
                ?? throw new InvalidOperationException("Microsoft 365 tenant information could not be retrieved.");

            var verifiedDomains = org.VerifiedDomains?
                .Where(d => !string.IsNullOrWhiteSpace(d.Name))
                .Select(d => d.Name!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
                .ToList() ?? [];

            var tenantInfo = new Microsoft365TenantInfo
            {
                TenantId = org.Id ?? string.Empty,
                TenantName = string.IsNullOrWhiteSpace(org.DisplayName) ? "Microsoft 365 Tenant" : org.DisplayName,
                VerifiedDomains = verifiedDomains
            };

            Log($"[GraphTenant] Tenant retrieval succeeded. TenantName={tenantInfo.TenantName}, TenantId={tenantInfo.TenantId}, VerifiedDomainCount={tenantInfo.VerifiedDomains.Count}");
            return tenantInfo;
        }
        catch (Exception ex)
        {
            Log("[GraphTenant] Tenant info retrieval failed.");
            Log(ex.ToString());
            throw;
        }
    }

    private sealed class OrganizationRoot
    {
        public List<OrganizationItem>? Value { get; set; }
    }

    private sealed class OrganizationItem
    {
        public string? Id { get; set; }
        public string? DisplayName { get; set; }
        public List<VerifiedDomainItem>? VerifiedDomains { get; set; }
    }

    private sealed class VerifiedDomainItem
    {
        public string? Name { get; set; }
    }
}
