using ADToolbox.Core.Models;

namespace ADToolbox.Core.Interfaces;

public interface IGraphAuthenticationService
{
    Task<MicrosoftGraphSessionContext> AuthenticateInteractiveAsync(
        MicrosoftTenantProfile tenantProfile,
        CancellationToken cancellationToken = default);

    Task ClearCachedAuthenticationStateAsync(
        MicrosoftGraphSessionContext graphSession,
        CancellationToken cancellationToken = default);
}
