using System;
using System.DirectoryServices;
using System.DirectoryServices.AccountManagement;
using System.Security.Principal;
using ADToolbox.Core.Interfaces;
using ADToolbox.Core.Models;

namespace ADToolbox.Core.Services;

public class PasswordResetService : IPasswordResetService
{
    /// <summary>
    /// Generates a password with alphanumeric characters and special characters (excluding $)
    /// </summary>
    public string GeneratePassword(int length = 18)
    {
        const string alphanumeric = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
        const string specialChars = "!@#%^&*()-_=+[]{}|;:,.<>?";
        const string allChars = alphanumeric + specialChars;
        
        var random = new Random();
        var password = new char[length];
        
        // Ensure at least one special character and one digit
        password[0] = specialChars[random.Next(specialChars.Length)];
        password[1] = alphanumeric[random.Next(10, 36)]; // Ensure digit
        
        // Fill the rest with random characters from all available
        for (int i = 2; i < password.Length; i++)
        {
            password[i] = allChars[random.Next(allChars.Length)];
        }
        
        // Shuffle the array
        for (int i = password.Length - 1; i > 0; i--)
        {
            int randomIndex = random.Next(i + 1);
            (password[i], password[randomIndex]) = (password[randomIndex], password[i]);
        }
        
        return new string(password);
    }

    /// <summary>
    /// Resets an AD account password using PowerShell
    /// </summary>
    public string ResetAdAccountPassword(
        ConnectionSession session,
        string username,
        string newPassword,
        bool changePasswordAtLogon = true)
    {
        try
        {
            if (session is null)
                return "Error: No authenticated session is available.";

            if (string.IsNullOrWhiteSpace(username))
                return "Error: Username is required.";

            if (string.IsNullOrWhiteSpace(newPassword))
                return "Error: New password is required.";

            string domain = session.Domain;
            var context = session.Context;
            string runAsIdentity = WindowsIdentity.GetCurrent().Name;
            string server = context.ConnectedServer ?? domain;

            using var userFilter = new UserPrincipal(context) { SamAccountName = username };
            using var searcher = new PrincipalSearcher(userFilter);
            var user = searcher.FindOne() as UserPrincipal;
            if (user is null)
                return $"Error: User '{username}' not found.";

            long? prePwdLastSet = ReadPwdLastSet(user);
            user.SetPassword(newPassword);
            ApplyChangePasswordAtLogon(user, changePasswordAtLogon);
            TryUnlock(user);
            user.Save();

            using var refreshedFilter = new UserPrincipal(context) { SamAccountName = username };
            using var refreshedSearcher = new PrincipalSearcher(refreshedFilter);
            var refreshedUser = refreshedSearcher.FindOne() as UserPrincipal;
            if (refreshedUser is null)
                return $"Error: User '{username}' could not be reloaded after password reset.";

            long? postPwdLastSet = ReadPwdLastSet(refreshedUser);

            if (!postPwdLastSet.HasValue)
            {
                return $"Error: Password reset could not be verified on target server '{server}' (pwdLastSet could not be read).";
            }

            if (!changePasswordAtLogon && prePwdLastSet.HasValue && postPwdLastSet.Value <= prePwdLastSet.Value)
            {
                return $"Error: Password reset could not be verified on target server '{server}' (pwdLastSet did not advance).";
            }

            if (!changePasswordAtLogon)
            {
                var validation = ValidateResetPassword(context, domain, username, newPassword);

                Console.WriteLine($"[PasswordValidation] ResetDC={server}");
                Console.WriteLine($"[PasswordValidation] ValidationDC={validation.ValidationServer}");
                Console.WriteLine($"[PasswordValidation] SameDC={string.Equals(server, validation.ValidationServer, StringComparison.OrdinalIgnoreCase)}");
                Console.WriteLine($"[PasswordValidation] ActualUPN={validation.ActualUserPrincipalName ?? "(null)"}");
                Console.WriteLine($"[PasswordValidation] ActualSAM={validation.ActualSamAccountName ?? "(null)"}");
                Console.WriteLine($"[PasswordValidation] ActualDN={validation.ActualDistinguishedName ?? "(null)"}");
                Console.WriteLine($"[PasswordValidation] NetBIOS={validation.NetbiosDomainName ?? "(not resolved)"}");

                foreach (var attempt in validation.Attempts)
                {
                    Console.WriteLine($"[PasswordValidation] Attempt={attempt.Format}, Identity={attempt.Identity}, Success={attempt.Succeeded}, Error={attempt.Error ?? ""}");
                }

                if (!validation.IsConfirmed)
                {
                    return $"⚠ Password reset succeeded on '{server}', but validation could not be confirmed.";
                }
            }

            string message = $"Password reset successful on '{server}'.";
            if (changePasswordAtLogon)
                message += " User must change password on next login.";

            message += $" Runspace identity: {runAsIdentity}.";
            return message;
        }
        catch (Exception ex)
        {
            return $"Error: Failed to reset password: {ex.Message}";
        }
    }

    private static PasswordValidationResult ValidateResetPassword(PrincipalContext context, string domain, string username, string password)
    {
        var result = new PasswordValidationResult
        {
            ValidationServer = context.ConnectedServer ?? domain
        };

        try
        {
            var domainName = string.IsNullOrWhiteSpace(domain) ? context.Name : domain;

            using var lookupFilter = new UserPrincipal(context) { SamAccountName = username };
            using var lookupSearcher = new PrincipalSearcher(lookupFilter);
            var foundUser = lookupSearcher.FindOne() as UserPrincipal;

            result.ActualUserPrincipalName = foundUser?.UserPrincipalName;
            result.ActualSamAccountName = foundUser?.SamAccountName;
            result.ActualDistinguishedName = foundUser?.DistinguishedName;

            var upnIdentity = !string.IsNullOrWhiteSpace(result.ActualUserPrincipalName)
                ? result.ActualUserPrincipalName
                : $"{username}@{domainName}";

            var upnAttempt = TryValidate(context, "UPN", upnIdentity, password);
            result.Attempts.Add(upnAttempt);
            if (upnAttempt.Succeeded)
            {
                result.IsConfirmed = true;
                return result;
            }

            var samAttempt = TryValidate(context, "SAM", username, password);
            result.Attempts.Add(samAttempt);
            if (samAttempt.Succeeded)
            {
                result.IsConfirmed = true;
                return result;
            }

            result.NetbiosDomainName = TryGetNetbiosDomainName(context, domainName);
            if (!string.IsNullOrWhiteSpace(result.NetbiosDomainName))
            {
                var downLevelIdentity = $"{result.NetbiosDomainName}\\{username}";
                var downLevelAttempt = TryValidate(context, "DOMAIN\\user", downLevelIdentity, password);
                result.Attempts.Add(downLevelAttempt);
                result.IsConfirmed = downLevelAttempt.Succeeded;
                return result;
            }

            result.Attempts.Add(new ValidationAttemptResult
            {
                Format = "DOMAIN\\user",
                Identity = $"(skipped)\\{username}",
                Succeeded = false,
                Error = "NetBIOS domain could not be resolved from AD."
            });

            result.IsConfirmed = false;
            return result;
        }
        catch (Exception ex)
        {
            result.Attempts.Add(new ValidationAttemptResult
            {
                Format = "Exception",
                Identity = username,
                Succeeded = false,
                Error = ex.Message
            });

            result.IsConfirmed = false;
            return result;
        }
    }

    private static ValidationAttemptResult TryValidate(PrincipalContext context, string format, string identity, string password)
    {
        try
        {
            var success = context.ValidateCredentials(identity, password, ContextOptions.Negotiate);
            return new ValidationAttemptResult
            {
                Format = format,
                Identity = identity,
                Succeeded = success
            };
        }
        catch (Exception ex)
        {
            return new ValidationAttemptResult
            {
                Format = format,
                Identity = identity,
                Succeeded = false,
                Error = ex.Message
            };
        }
    }

    private static string? TryGetNetbiosDomainName(PrincipalContext context, string domainName)
    {
        try
        {
            string server = context.ConnectedServer ?? domainName;

            using var rootDse = new DirectoryEntry($"LDAP://{server}/RootDSE");
            var defaultNamingContext = rootDse.Properties["defaultNamingContext"]?[0]?.ToString();
            var configurationNamingContext = rootDse.Properties["configurationNamingContext"]?[0]?.ToString();

            if (string.IsNullOrWhiteSpace(defaultNamingContext) || string.IsNullOrWhiteSpace(configurationNamingContext))
                return null;

            using var partitionsEntry = new DirectoryEntry($"LDAP://{server}/CN=Partitions,{configurationNamingContext}");
            using var searcher = new DirectorySearcher(partitionsEntry)
            {
                Filter = $"(&(objectClass=crossRef)(nCName={EscapeLdapFilterValue(defaultNamingContext)}))"
            };

            searcher.PropertiesToLoad.Add("nETBIOSName");
            var searchResult = searcher.FindOne();

            return searchResult?.Properties["nETBIOSName"]?.Count > 0
                ? searchResult.Properties["nETBIOSName"][0]?.ToString()
                : null;
        }
        catch
        {
            return null;
        }
    }

    private static string EscapeLdapFilterValue(string value)
    {
        return value
            .Replace("\\", "\\5c")
            .Replace("*", "\\2a")
            .Replace("(", "\\28")
            .Replace(")", "\\29")
            .Replace("\0", "\\00");
    }

    private sealed class PasswordValidationResult
    {
        public bool IsConfirmed { get; set; }
        public string ValidationServer { get; set; } = string.Empty;
        public string? ActualUserPrincipalName { get; set; }
        public string? ActualSamAccountName { get; set; }
        public string? ActualDistinguishedName { get; set; }
        public string? NetbiosDomainName { get; set; }
        public System.Collections.Generic.List<ValidationAttemptResult> Attempts { get; } = new();
    }

    private sealed class ValidationAttemptResult
    {
        public string Format { get; set; } = string.Empty;
        public string Identity { get; set; } = string.Empty;
        public bool Succeeded { get; set; }
        public string? Error { get; set; }
    }

    private static void TryUnlock(UserPrincipal user)
    {
        try
        {
            user.UnlockAccount();
        }
        catch
        {
            // Ignore unlock failures if account is not locked.
        }
    }

    private static void ApplyChangePasswordAtLogon(UserPrincipal user, bool changePasswordAtLogon)
    {
        if (changePasswordAtLogon)
        {
            user.ExpirePasswordNow();
            return;
        }

        if (user.GetUnderlyingObject() is DirectoryEntry entry)
        {
            entry.Properties["pwdLastSet"].Value = -1;
            entry.CommitChanges();
        }
    }

    private static long? ReadPwdLastSet(UserPrincipal user)
    {
        if (user.GetUnderlyingObject() is not DirectoryEntry entry)
            return null;

        var value = entry.Properties["pwdLastSet"]?.Value;
        if (value is null)
            return null;

        if (value is long longValue)
            return longValue;

        if (value is int intValue)
            return intValue;

        if (long.TryParse(value.ToString(), out var parsed))
            return parsed;

        try
        {
            var type = value.GetType();
            var highPart = (int)type.InvokeMember("HighPart", System.Reflection.BindingFlags.GetProperty, null, value, null);
            var lowPart = (int)type.InvokeMember("LowPart", System.Reflection.BindingFlags.GetProperty, null, value, null);
            return ((long)highPart << 32) | (uint)lowPart;
        }
        catch
        {
            return null;
        }
    }
}
