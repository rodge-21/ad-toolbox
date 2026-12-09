namespace ADToolbox.Core.Models;

public class MicrosoftGraphSessionContext : IDisposable
{
    public required MicrosoftTenantProfile TenantProfile { get; init; }

    public required string AccessToken { get; set; }

    public DateTimeOffset ExpiresOnUtc { get; set; }

    public string? AccountUsername { get; set; }

    public bool IsDisposed { get; private set; }

    public void Dispose()
    {
        if (IsDisposed)
        {
            return;
        }

        AccessToken = string.Empty;
        ExpiresOnUtc = DateTimeOffset.MinValue;
        AccountUsername = null;
        IsDisposed = true;
    }
}
