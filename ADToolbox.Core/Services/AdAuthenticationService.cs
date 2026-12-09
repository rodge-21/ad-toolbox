using System.DirectoryServices.AccountManagement;

namespace ADToolbox.Core.Services;

public class AdAuthenticationService
{
    public bool ValidateCredentials(
        string domain,
        string username,
        string password)
    {
        string normalizedUsername =
            NormalizeUsername(username);

        using var context =
            new PrincipalContext(
                ContextType.Domain,
                domain);

        return context.ValidateCredentials(
            normalizedUsername,
            password);
    }

    private static string NormalizeUsername(
        string username)
    {
        string normalized = username.Trim();

        int slashIndex = normalized.LastIndexOf('\\');

        if (slashIndex >= 0 &&
            slashIndex < normalized.Length - 1)
        {
            normalized =
                normalized[(slashIndex + 1)..];
        }

        int atIndex = normalized.IndexOf('@');

        if (atIndex > 0)
        {
            normalized =
                normalized[..atIndex];
        }

        return normalized;
    }
}