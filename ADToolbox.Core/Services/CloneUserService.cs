using System;
using System.Collections.Generic;
using System.DirectoryServices;
using System.DirectoryServices.AccountManagement;
using System.Linq;
using System.Threading.Tasks;
using ADToolbox.Core.Models;

namespace ADToolbox.Core.Services;

public class CloneUserService
{
    private readonly AuditLogService _auditLogService;
    private Action<string>? _logCallback;
    public string LastAssignedPassword { get; private set; } = string.Empty;

    public CloneUserService()
    {
        _auditLogService = new AuditLogService();
    }

    /// <summary>
    /// Set a callback for logging messages during clone operation
    /// </summary>
    public void SetLogCallback(Action<string> callback)
    {
        _logCallback = callback;
    }

    private void Log(string message)
    {
        _logCallback?.Invoke(message + "\n");
        Console.WriteLine(message);
    }

    private static bool ValidateAssignedPassword(
        PrincipalContext context,
        string samAccountName,
        string password)
    {
        try
        {
            var domain = context.Name ?? string.Empty;
            var upn = string.IsNullOrWhiteSpace(domain)
                ? samAccountName
                : $"{samAccountName}@{domain}";
            var netbiosDomain = domain.Contains('.')
                ? domain.Split('.')[0].ToUpperInvariant()
                : domain.ToUpperInvariant();
            var downLevel = string.IsNullOrWhiteSpace(netbiosDomain)
                ? samAccountName
                : $"{netbiosDomain}\\{samAccountName}";

            return context.ValidateCredentials(upn, password, ContextOptions.Negotiate)
                || context.ValidateCredentials(samAccountName, password, ContextOptions.Negotiate)
                || context.ValidateCredentials(downLevel, password, ContextOptions.Negotiate);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Clone a user to a new account in the same OU, copying selected attributes
    /// </summary>
    public async Task<bool> CloneUserAsync(
        PrincipalContext context,
        string sourceUsername,
        string targetSamAccountName,
        string targetUserPrincipalName,
        string targetDisplayName,
        string targetEmail,
        string targetFirstName,
        string targetLastName,
        List<string> attributesToClone,
        bool requirePasswordChangeAtLogon,
        string? bindUsername,
        string? bindPassword)
    {
        return await Task.Run(() => CloneUserSync(
            context,
            sourceUsername,
            targetSamAccountName,
            targetUserPrincipalName,
            targetDisplayName,
            targetEmail,
            targetFirstName,
            targetLastName,
            attributesToClone,
            requirePasswordChangeAtLogon,
            bindUsername,
            bindPassword));
    }

    private bool CloneUserSync(
        PrincipalContext context,
        string sourceUsername,
        string targetSamAccountName,
        string targetUserPrincipalName,
        string targetDisplayName,
        string targetEmail,
        string targetFirstName,
        string targetLastName,
        List<string> attributesToClone,
        bool requirePasswordChangeAtLogon,
        string? bindUsername,
        string? bindPassword)
    {
        try
        {
            LastAssignedPassword = string.Empty;

            // Find source user
            var sourceUser = UserPrincipal.FindByIdentity(context, IdentityType.SamAccountName, sourceUsername);
            if (sourceUser == null)
            {
                Log($"❌ Source user not found: {sourceUsername}");
                return false;
            }

            Log($"✓ Found source user: {sourceUser.DisplayName}");

            // Determine source parent container DN from source user's DN
            string sourceDN = sourceUser.DistinguishedName;
            string sourceParentDn = ExtractParentContainerDn(sourceDN);
            Log($"✓ Source container: {sourceParentDn}");

            // Check if target user already exists
            var existingUser = UserPrincipal.FindByIdentity(context, IdentityType.SamAccountName, targetSamAccountName);
            if (existingUser != null)
            {
                Log($"❌ Target user already exists: {targetSamAccountName}");
                return false;
            }

            // Validate and bind source container before target creation
            ValidateTargetContainer(context, sourceParentDn, bindUsername, bindPassword);

            // Create target user directly in source container
            var targetContext = CreateScopedTargetContext(context, sourceParentDn, bindUsername, bindPassword);
            var targetUser = new UserPrincipal(targetContext);
            targetUser.SamAccountName = targetSamAccountName;
            targetUser.UserPrincipalName = targetUserPrincipalName;
            targetUser.Name = targetDisplayName;
            targetUser.GivenName = targetFirstName;
            targetUser.Surname = targetLastName;
            targetUser.DisplayName = targetDisplayName;
            targetUser.EmailAddress = targetEmail;
            targetUser.Enabled = true;

            Log($"✓ Creating target user: {targetUser.DisplayName}");

            // Save the user to the directory
            try
            {
                targetUser.Save();
                Log("✓ Target user created in source container.");
                Log($"✓ User created: {targetUser.DistinguishedName}");
            }
            catch (PasswordException ex)
            {
                Log($"ℹ️ Note: {ex.Message} (This is expected for new users)");
            }

            // Set initial password for the new user
            string initialPassword = GenerateRandomPassword();
            Log($"🔐 Generated password candidate: {initialPassword}");
            if (SetPassword(targetUser, initialPassword))
            {
                LastAssignedPassword = initialPassword;
                Log($"🔐 Password assigned: {initialPassword}");

                bool passwordAccepted = ValidateAssignedPassword(
                    context,
                    targetSamAccountName,
                    initialPassword);
                if (passwordAccepted)
                {
                    Log("✅ Password validation succeeded");
                }
                else
                {
                    Log("⚠ Password assigned, but credential validation could not be confirmed.");
                }

                if (requirePasswordChangeAtLogon)
                {
                    targetUser.ExpirePasswordNow();
                    targetUser.Save();
                    Log("✓ User will be required to change password at next logon.");
                }

                Log($"🔐 Password displayed/logged: {initialPassword}");
            }

            // Existing group clone behavior preserved
            if (attributesToClone.Contains("Group Memberships"))
            {
                CloneGroupMemberships(context, sourceUser, targetUser);
            }

            // Clone simple AD attributes directly from source entry to target entry
            bool managerRequested = attributesToClone.Contains("Manager");
            bool jobRequested = attributesToClone.Contains("Job Description");
            bool deptRequested = attributesToClone.Contains("Department");

            int copiedCount = 0;
            int skippedCount = 0;
            int failedCount = 0;
            bool hasSimpleAttributeSelection = managerRequested || jobRequested || deptRequested;

            if (hasSimpleAttributeSelection)
            {
                using var sourceEntry = sourceUser.GetUnderlyingObject() as DirectoryEntry;
                using var targetEntry = targetUser.GetUnderlyingObject() as DirectoryEntry;

                if (sourceEntry == null || targetEntry == null)
                {
                    Log("❌ Unable to access underlying DirectoryEntry objects for attribute cloning.");
                    failedCount = (managerRequested ? 1 : 0)
                                + (jobRequested ? 1 : 0)
                                + (deptRequested ? 1 : 0);
                }
                else
                {
                    bool targetEntryChanged = false;

                    if (managerRequested)
                    {
                        var outcome = CloneManager(sourceEntry, targetEntry, ref targetEntryChanged);
                        copiedCount += outcome.Copied;
                        skippedCount += outcome.Skipped;
                        failedCount += outcome.Failed;
                    }

                    if (jobRequested)
                    {
                        var outcome = CloneJobDescription(sourceEntry, targetEntry, ref targetEntryChanged);
                        copiedCount += outcome.Copied;
                        skippedCount += outcome.Skipped;
                        failedCount += outcome.Failed;
                    }

                    if (deptRequested)
                    {
                        var outcome = CloneDepartment(sourceEntry, targetEntry, ref targetEntryChanged);
                        copiedCount += outcome.Copied;
                        skippedCount += outcome.Skipped;
                        failedCount += outcome.Failed;
                    }

                    // Commit once for all selected simple attributes
                    if (targetEntryChanged)
                    {
                        try
                        {
                            targetEntry.CommitChanges();
                            Log("✓ Attribute changes committed to target user.");
                        }
                        catch (Exception ex)
                        {
                            Log($"❌ Failed to commit target attribute changes: {ex.Message}");
                            failedCount += copiedCount;
                            copiedCount = 0;
                        }
                    }
                }
            }

            // Final outcome reporting
            string operationStatus;
            string completionMessage;

            if (failedCount > 0)
            {
                operationStatus = "Partial Success";
                completionMessage = "⚠️ User created, but clone completed with warnings.";
            }
            else
            {
                operationStatus = "Success";
                completionMessage = "✓ Clone completed successfully.";
            }

            Log(completionMessage);

            var requestedSimple = (managerRequested ? 1 : 0) + (jobRequested ? 1 : 0) + (deptRequested ? 1 : 0);
            var summary = $"Cloned from {sourceUsername}. Requested simple attributes: {requestedSimple}, Copied: {copiedCount}, Skipped: {skippedCount}, Failed: {failedCount}.";

            TryWriteAuditEntry(
                new AuditLogEntry
                {
                    Action = "Clone User",
                    TargetUser = targetSamAccountName,
                    Result = summary,
                    Status = operationStatus,
                    Timestamp = DateTime.Now,
                    AdminUsername = Environment.UserName,
                    Domain = context.ConnectedServer
                },
                cloneSucceeded: true);

            return true;
        }
        catch (Exception ex)
        {
            Log($"❌ Error cloning user: {ex.Message}");
            Log($"Stack: {ex.StackTrace}");

            TryWriteAuditEntry(
                new AuditLogEntry
                {
                    Action = "Clone User",
                    TargetUser = targetSamAccountName,
                    Result = $"Failed to clone from {sourceUsername}: {ex.Message}",
                    Status = "Failed",
                    Timestamp = DateTime.Now,
                    AdminUsername = Environment.UserName,
                    Domain = context.ConnectedServer
                },
                cloneSucceeded: false);

            return false;
        }
    }

    private void TryWriteAuditEntry(AuditLogEntry entry, bool cloneSucceeded)
    {
        try
        {
            _auditLogService.LogAuditEntry(entry);
        }
        catch
        {
            if (cloneSucceeded)
            {
                Log("⚠ Clone succeeded, but the audit entry could not be written.");
            }
        }
    }

    private (int Copied, int Skipped, int Failed) CloneManager(
        DirectoryEntry sourceEntry,
        DirectoryEntry targetEntry,
        ref bool targetEntryChanged)
    {
        try
        {
            var sourceManager = sourceEntry.Properties["manager"];
            if (sourceManager == null || sourceManager.Count == 0)
            {
                Log("Manager not assigned on source user; skipped.");
                return (0, 1, 0);
            }

            var managerDn = sourceManager[0]?.ToString();
            if (string.IsNullOrWhiteSpace(managerDn))
            {
                Log("Manager not assigned on source user; skipped.");
                return (0, 1, 0);
            }

            targetEntry.Properties["manager"].Value = managerDn;
            targetEntryChanged = true;
            Log($"✓ Manager copied: {managerDn}");
            return (1, 0, 0);
        }
        catch (Exception ex)
        {
            Log($"❌ Failed to clone manager: {ex.Message}");
            return (0, 0, 1);
        }
    }

    private (int Copied, int Skipped, int Failed) CloneJobDescription(
        DirectoryEntry sourceEntry,
        DirectoryEntry targetEntry,
        ref bool targetEntryChanged)
    {
        try
        {
            int copied = 0;
            int skipped = 0;
            int failed = 0;

            var titleOutcome = CopyOptionalStringAttribute(sourceEntry, targetEntry, "title", "Title", ref targetEntryChanged);
            copied += titleOutcome.Copied;
            skipped += titleOutcome.Skipped;
            failed += titleOutcome.Failed;

            var descriptionOutcome = CopyOptionalStringAttribute(sourceEntry, targetEntry, "description", "Description", ref targetEntryChanged);
            copied += descriptionOutcome.Copied;
            skipped += descriptionOutcome.Skipped;
            failed += descriptionOutcome.Failed;

            return (copied, skipped, failed);
        }
        catch (Exception ex)
        {
            Log($"❌ Failed to clone job description attributes: {ex.Message}");
            return (0, 0, 1);
        }
    }

    private (int Copied, int Skipped, int Failed) CloneDepartment(
        DirectoryEntry sourceEntry,
        DirectoryEntry targetEntry,
        ref bool targetEntryChanged)
    {
        try
        {
            return CopyOptionalStringAttribute(sourceEntry, targetEntry, "department", "Department", ref targetEntryChanged);
        }
        catch (Exception ex)
        {
            Log($"❌ Failed to clone department: {ex.Message}");
            return (0, 0, 1);
        }
    }

    private (int Copied, int Skipped, int Failed) CopyOptionalStringAttribute(
        DirectoryEntry sourceEntry,
        DirectoryEntry targetEntry,
        string attributeName,
        string displayName,
        ref bool targetEntryChanged)
    {
        try
        {
            var sourceProperty = sourceEntry.Properties[attributeName];
            if (sourceProperty == null || sourceProperty.Count == 0)
            {
                Log($"{displayName} not assigned on source user; skipped.");
                return (0, 1, 0);
            }

            var value = sourceProperty[0]?.ToString();
            if (string.IsNullOrWhiteSpace(value))
            {
                Log($"{displayName} not assigned on source user; skipped.");
                return (0, 1, 0);
            }

            targetEntry.Properties[attributeName].Value = value;
            targetEntryChanged = true;
            Log($"✓ {displayName} copied.");
            return (1, 0, 0);
        }
        catch (Exception ex)
        {
            Log($"❌ Failed to clone {displayName}: {ex.Message}");
            return (0, 0, 1);
        }
    }

    /// <summary>
    /// Extract parent container DN from object DN using escaped-comma-safe parsing.
    /// Example: CN=User\, Name,OU=IT,DC=contoso,DC=local => OU=IT,DC=contoso,DC=local
    /// </summary>
    private static string ExtractParentContainerDn(string distinguishedName)
    {
        if (string.IsNullOrWhiteSpace(distinguishedName))
            throw new InvalidOperationException("Source user DistinguishedName is empty.");

        bool escaped = false;
        for (int i = 0; i < distinguishedName.Length; i++)
        {
            char c = distinguishedName[i];
            if (escaped)
            {
                escaped = false;
                continue;
            }

            if (c == '\\')
            {
                escaped = true;
                continue;
            }

            if (c == ',')
            {
                var parent = distinguishedName[(i + 1)..].Trim();
                if (string.IsNullOrWhiteSpace(parent))
                    throw new InvalidOperationException($"Unable to extract source parent container from DN '{distinguishedName}'.");

                return parent;
            }
        }

        throw new InvalidOperationException($"Unable to parse source parent container from DN '{distinguishedName}'.");
    }

    private static PrincipalContext CreateScopedTargetContext(
        PrincipalContext baseContext,
        string containerDn,
        string? bindUsername,
        string? bindPassword)
    {
        if (string.IsNullOrWhiteSpace(bindUsername) || string.IsNullOrEmpty(bindPassword))
        {
            throw new InvalidOperationException("Clone requires authenticated session credentials to create a target user in the source container.");
        }

        var serverOrDomain = !string.IsNullOrWhiteSpace(baseContext.ConnectedServer)
            ? baseContext.ConnectedServer
            : baseContext.Name;

        if (string.IsNullOrWhiteSpace(serverOrDomain))
            throw new InvalidOperationException("Unable to determine domain/server for scoped target context.");

        return new PrincipalContext(
            ContextType.Domain,
            serverOrDomain,
            containerDn,
            bindUsername,
            bindPassword);
    }

    private static void ValidateTargetContainer(
        PrincipalContext baseContext,
        string containerDn,
        string? bindUsername,
        string? bindPassword)
    {
        if (string.IsNullOrWhiteSpace(bindUsername) || string.IsNullOrEmpty(bindPassword))
            throw new InvalidOperationException("Clone requires authenticated session credentials to validate source container binding.");

        var serverOrDomain = !string.IsNullOrWhiteSpace(baseContext.ConnectedServer)
            ? baseContext.ConnectedServer
            : baseContext.Name;

        if (string.IsNullOrWhiteSpace(serverOrDomain))
            throw new InvalidOperationException("Unable to determine domain/server for source container validation.");

        using var containerEntry = new DirectoryEntry(
            $"LDAP://{serverOrDomain}/{containerDn}",
            bindUsername,
            bindPassword,
            AuthenticationTypes.Secure | AuthenticationTypes.ServerBind);

        _ = containerEntry.NativeObject;
    }

    private void CloneGroupMemberships(
        PrincipalContext context,
        UserPrincipal sourceUser,
        UserPrincipal targetUser)
    {
        try
        {
            // Get all groups the source user belongs to
            Log($"📋 Searching for groups containing {sourceUser.SamAccountName}...");

            var userGroups = sourceUser.GetGroups().ToList();
            Log($"📋 Found {userGroups.Count} groups for {sourceUser.SamAccountName}");

            foreach (var groupPrincipal in userGroups.OfType<GroupPrincipal>())
            {
                try
                {
                    // Re-fetch the group from context to ensure proper state
                    var groupToUpdate = GroupPrincipal.FindByIdentity(
                        context,
                        IdentityType.SamAccountName,
                        groupPrincipal.SamAccountName);

                    if (groupToUpdate != null)
                    {
                        groupToUpdate.Members.Add(targetUser);
                        groupToUpdate.Save();
                        Log($"  ✓ Added to group: {groupToUpdate.Name}");
                        groupToUpdate.Dispose();
                    }
                }
                catch (Exception ex)
                {
                    if (ex.Message.Contains("already exists", StringComparison.OrdinalIgnoreCase))
                    {
                        Log($"ℹ User is already a member of {groupPrincipal.Name}.");
                    }
                    else
                    {
                        Log($"❌ Failed to add to group {groupPrincipal.Name}: {ex.Message}");
                    }
                }
                finally
                {
                    groupPrincipal.Dispose();
                }
            }
        }
        catch (Exception ex)
        {
            Log($"⚠️ Error cloning group memberships: {ex.Message}");
        }
    }

    /// <summary>
    /// Generate a random password meeting AD complexity requirements
    /// </summary>
    private string GenerateRandomPassword()
    {
        const string lowercase = "abcdefghijklmnopqrstuvwxyz";
        const string uppercase = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        const string digits = "0123456789";
        const string special = "!@#$%^&*";

        var random = new Random();
        var password = new List<char>
        {
            lowercase[random.Next(lowercase.Length)],
            uppercase[random.Next(uppercase.Length)],
            digits[random.Next(digits.Length)],
            special[random.Next(special.Length)]
        };

        // Fill the rest with random characters
        string allChars = lowercase + uppercase + digits + special;
        for (int i = 0; i < 8; i++)
        {
            password.Add(allChars[random.Next(allChars.Length)]);
        }

        // Shuffle the password
        return new string(password.OrderBy(x => random.Next()).ToArray());
    }

    /// <summary>
    /// Set password for a user
    /// </summary>
    private bool SetPassword(UserPrincipal user, string password)
    {
        try
        {
            user.SetPassword(password);
            // Don't expire password - user can use it as-is
            user.Save();
            return true;
        }
        catch (Exception ex)
        {
            Log($"⚠️ Failed to set password: {ex.Message}");
            return false;
        }
    }
}

