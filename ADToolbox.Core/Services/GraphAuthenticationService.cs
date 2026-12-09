using Microsoft.Identity.Client;
using ADToolbox.Core.Models;
using ADToolbox.Core.Interfaces;
using System.Diagnostics;
using System.Text;

namespace ADToolbox.Core.Services;

public class GraphAuthenticationService : IGraphAuthenticationService
{
    private static readonly string[] Scopes =
    [
        "User.Read",
        "User.Read.All",
        "User.ReadWrite.All",
        "Group.Read.All",
        "GroupMember.Read.All",
        "GroupMember.ReadWrite.All",
        "Device.Read.All",
        "Domain.Read.All",
        "Organization.Read.All"
    ];

    private static void Log(string message)
    {
        Trace.WriteLine(message);
        Debugger.Log(0, "GraphAuth", message + Environment.NewLine);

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

    public GraphAuthenticationService()
    {
    }

    public async Task<MicrosoftGraphSessionContext> AuthenticateInteractiveAsync(
        MicrosoftTenantProfile tenantProfile,
        CancellationToken cancellationToken = default)
    {
        if (tenantProfile is null)
        {
            throw new InvalidOperationException("Microsoft tenant profile is required for sign-in.");
        }

        var clientId = tenantProfile.ClientId?.Trim() ?? string.Empty;
        var tenantId = tenantProfile.TenantId?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(clientId))
        {
            throw new InvalidOperationException(
                "Microsoft 365 Client ID is not configured for the selected tenant profile.");
        }

        if (string.IsNullOrWhiteSpace(tenantId))
        {
            throw new InvalidOperationException(
                "Microsoft 365 Tenant ID is not configured for the selected tenant profile.");
        }

        var authority = $"https://login.microsoftonline.com/{tenantId}";
        Log($"[GraphAuth] Starting interactive authentication. TenantId={tenantId}, ClientId={clientId}, Authority={authority}");

        try
        {
            var app = PublicClientApplicationBuilder
                .Create(clientId)
                .WithAuthority(authority)
                .WithDefaultRedirectUri()
                .Build();

            var authResult = await app
                .AcquireTokenInteractive(Scopes)
                .WithUseEmbeddedWebView(false)
                .ExecuteAsync(cancellationToken);

            Log($"[GraphAuth] Token acquisition succeeded. ExpiresOnUtc={authResult.ExpiresOn.UtcDateTime:O}");
            Log($"[GraphAuth] Account.Username={authResult.Account?.Username ?? "(null)"}");
            Log($"[GraphAuth] Account.HomeAccountId={authResult.Account?.HomeAccountId?.Identifier ?? "(null)"}");
            Log($"[GraphAuth] Account.Environment={authResult.Account?.Environment ?? "(null)"}");

            return new MicrosoftGraphSessionContext
            {
                TenantProfile = tenantProfile,
                AccessToken = authResult.AccessToken,
                ExpiresOnUtc = authResult.ExpiresOn.ToUniversalTime(),
                AccountUsername = authResult.Account?.Username
            };
        }
        catch (Exception ex)
        {
            Log("[GraphAuth] Token acquisition failed.");
            Log(ex.ToString());
            throw;
        }
    }

    public async Task ClearCachedAuthenticationStateAsync(
        MicrosoftGraphSessionContext graphSession,
        CancellationToken cancellationToken = default)
    {
        if (graphSession is null)
        {
            return;
        }

        var clientId = graphSession.TenantProfile.ClientId?.Trim() ?? string.Empty;
        var tenantId = graphSession.TenantProfile.TenantId?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(tenantId))
        {
            return;
        }

        var authority = $"https://login.microsoftonline.com/{tenantId}";

        try
        {
            Log($"[GraphAuth] Clearing cached account state. TenantId={tenantId}, ClientId={clientId}");

            var app = PublicClientApplicationBuilder
                .Create(clientId)
                .WithAuthority(authority)
                .WithDefaultRedirectUri()
                .Build();

            var accounts = await app.GetAccountsAsync().ConfigureAwait(false);
            foreach (var account in accounts)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await app.RemoveAsync(account).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            Log("[GraphAuth] Failed while clearing cached authentication state.");
            Log(ex.ToString());
        }
    }
}
