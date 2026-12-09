using System;
using System.DirectoryServices;
using System.DirectoryServices.AccountManagement;
using System.Threading.Tasks;

namespace ADToolbox.Core.Services;

public class MoveObjectService
{
    private Action<string>? _logCallback;

    /// <summary>
    /// Set a callback for logging messages during move operation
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
    /// <summary>
    /// Move a user or computer to a different OU using DirectoryEntry with credentials
    /// </summary>
    public async Task<string> MoveObjectAsync(
        string domain,
        string objectDistinguishedName,
        string targetOUDistinguishedName,
        string adminUsername,
        string adminPassword)
    {
        return await Task.Run(() => 
            MoveObjectSync(domain, objectDistinguishedName, targetOUDistinguishedName, adminUsername, adminPassword));
    }

    /// <summary>
    /// Move a user or computer using an existing PrincipalContext (with credentials already set)
    /// </summary>
    public async Task<string> MoveObjectAsync(
        string domain,
        string objectDistinguishedName,
        string targetOUDistinguishedName,
        PrincipalContext context)
    {
        return await Task.Run(() => 
            MoveObjectSync(domain, objectDistinguishedName, targetOUDistinguishedName, context));
    }

    /// <summary>
    /// Move a user or computer using PrincipalContext with explicit credentials for DirectoryEntry
    /// </summary>
    public async Task<string> MoveObjectAsync(
        string domain,
        string objectDistinguishedName,
        string targetOUDistinguishedName,
        PrincipalContext context,
        string username,
        string password)
    {
        return await Task.Run(() => 
            MoveObjectSync(domain, objectDistinguishedName, targetOUDistinguishedName, context, username, password));
    }

    private string MoveObjectSync(
        string domain,
        string objectDistinguishedName,
        string targetOUDistinguishedName,
        string adminUsername,
        string adminPassword)
    {
        try
        {
            Log($"🔄 Starting object move operation...");
            Log($"📍 Source Object: {objectDistinguishedName}");
            Log($"📍 Target OU: {targetOUDistinguishedName}");

            // Validate input
            if (string.IsNullOrWhiteSpace(objectDistinguishedName))
            {
                Log("❌ Error: Object DN is empty.");
                return "Error: Object DN is empty.";
            }

            if (string.IsNullOrWhiteSpace(targetOUDistinguishedName))
            {
                Log("❌ Error: Target OU DN is empty.");
                return "Error: Target OU DN is empty.";
            }

            if (objectDistinguishedName == targetOUDistinguishedName)
            {
                Log("❌ Error: Object is already in the target OU.");
                return "Error: Object is already in the target OU.";
            }

            // Get the object's current parent
            var parts = objectDistinguishedName.Split(',');
            if (parts.Length < 2)
            {
                Log("❌ Error: Invalid object DN format.");
                return "Error: Invalid object DN format.";
            }

            var currentParent = string.Join(",", parts, 1, parts.Length - 1);

            // If already in target, stop
            if (currentParent == targetOUDistinguishedName)
            {
                Log("❌ Error: Object is already in the target OU.");
                return "Error: Object is already in the target OU.";
            }

            Log($"🔐 Authenticating to domain: {domain}");
            // Connect to AD with explicit credentials
            using (var entry = new DirectoryEntry($"LDAP://{domain}"))
            {
                entry.Username = adminUsername;
                entry.Password = adminPassword;
                entry.AuthenticationType = AuthenticationTypes.Secure;

                Log($"🔍 Retrieving object details...");
                using (var objectEntry = new DirectoryEntry($"LDAP://{domain}/{objectDistinguishedName}"))
                {
                    objectEntry.Username = adminUsername;
                    objectEntry.Password = adminPassword;
                    objectEntry.AuthenticationType = AuthenticationTypes.Secure;
                    objectEntry.RefreshCache();

                    using (var targetOU = new DirectoryEntry($"LDAP://{domain}/{targetOUDistinguishedName}"))
                    {
                        targetOU.Username = adminUsername;
                        targetOU.Password = adminPassword;
                        targetOU.AuthenticationType = AuthenticationTypes.Secure;
                        targetOU.RefreshCache();

                        Log($"➡️  Moving object...");
                        // Perform the move
                        objectEntry.MoveTo(targetOU);
                        Log($"💾 Committing changes...");
                        objectEntry.CommitChanges();
                        Log($"✓ Move completed successfully!");
                    }
                }
            }

            return $"Success: Object moved to {targetOUDistinguishedName}";
        }
        catch (UnauthorizedAccessException)
        {
            Log("❌ Error: Access denied. Insufficient permissions to move object.");
            return "Error: Access denied. Insufficient permissions to move object.";
        }
        catch (System.DirectoryServices.DirectoryServicesCOMException ex)
        {
            Log($"❌ Error: AD operation failed - {ex.Message}");
            return $"Error: AD operation failed - {ex.Message}";
        }
        catch (Exception ex)
        {
            Log($"❌ Error: {ex.Message}");
            return $"Error: {ex.Message}";
        }
    }

    private string MoveObjectSync(
        string domain,
        string objectDistinguishedName,
        string targetOUDistinguishedName,
        PrincipalContext context)
    {
        // Fallback version without explicit credentials
        // This will fail if the context doesn't have proper auth
        try
        {
            Log($"🔄 Starting object move operation (using context)...");
            Log($"📍 Source Object: {objectDistinguishedName}");
            Log($"📍 Target OU: {targetOUDistinguishedName}");

            // Validate input
            if (string.IsNullOrWhiteSpace(objectDistinguishedName))
            {
                Log("❌ Error: Object DN is empty.");
                return "Error: Object DN is empty.";
            }

            if (string.IsNullOrWhiteSpace(targetOUDistinguishedName))
            {
                Log("❌ Error: Target OU DN is empty.");
                return "Error: Target OU DN is empty.";
            }

            if (objectDistinguishedName == targetOUDistinguishedName)
            {
                Log("❌ Error: Object is already in the target OU.");
                return "Error: Object is already in the target OU.";
            }

            // Get the object's current parent
            var parts = objectDistinguishedName.Split(',');
            if (parts.Length < 2)
            {
                Log("❌ Error: Invalid object DN format.");
                return "Error: Invalid object DN format.";
            }

            var currentParent = string.Join(",", parts, 1, parts.Length - 1);

            // If already in target, stop
            if (currentParent == targetOUDistinguishedName)
            {
                Log("❌ Error: Object is already in the target OU.");
                return "Error: Object is already in the target OU.";
            }

            Log($"🔐 Authenticating to domain: {domain}");
            // Use the context's authenticated server connection
            string server = context.ConnectedServer ?? domain;
            
            Log($"🔍 Retrieving object details...");
            using (var objectEntry = new DirectoryEntry($"LDAP://{server}/{objectDistinguishedName}"))
            {
                objectEntry.RefreshCache();

                using (var targetOU = new DirectoryEntry($"LDAP://{server}/{targetOUDistinguishedName}"))
                {
                    targetOU.RefreshCache();

                    Log($"➡️  Moving object...");
                    // Perform the move
                    objectEntry.MoveTo(targetOU);
                    Log($"💾 Committing changes...");
                    objectEntry.CommitChanges();
                    Log($"✓ Move completed successfully!");
                }
            }

            return $"Success: Object moved to {targetOUDistinguishedName}";
        }
        catch (UnauthorizedAccessException)
        {
            Log("❌ Error: Access denied. Insufficient permissions to move object.");
            return "Error: Access denied. Insufficient permissions to move object.";
        }
        catch (System.DirectoryServices.DirectoryServicesCOMException ex)
        {
            Log($"❌ Error: AD operation failed - {ex.Message}");
            return $"Error: AD operation failed - {ex.Message}";
        }
        catch (Exception ex)
        {
            Log($"❌ Error: {ex.Message}");
            return $"Error: {ex.Message}";
        }
    }

    private string MoveObjectSync(
        string domain,
        string objectDistinguishedName,
        string targetOUDistinguishedName,
        PrincipalContext context,
        string username,
        string password)
    {
        // Version with explicit credentials - use this when available
        try
        {
            Log($"🔄 Starting object move operation (with explicit credentials)...");
            Log($"📍 Source Object: {objectDistinguishedName}");
            Log($"📍 Target OU: {targetOUDistinguishedName}");

            // Validate input
            if (string.IsNullOrWhiteSpace(objectDistinguishedName))
            {
                Log("❌ Error: Object DN is empty.");
                return "Error: Object DN is empty.";
            }

            if (string.IsNullOrWhiteSpace(targetOUDistinguishedName))
            {
                Log("❌ Error: Target OU DN is empty.");
                return "Error: Target OU DN is empty.";
            }

            if (objectDistinguishedName == targetOUDistinguishedName)
            {
                Log("❌ Error: Object is already in the target OU.");
                return "Error: Object is already in the target OU.";
            }

            // Get the object's current parent
            var parts = objectDistinguishedName.Split(',');
            if (parts.Length < 2)
            {
                Log("❌ Error: Invalid object DN format.");
                return "Error: Invalid object DN format.";
            }

            var currentParent = string.Join(",", parts, 1, parts.Length - 1);

            // If already in target, stop
            if (currentParent == targetOUDistinguishedName)
            {
                Log("❌ Error: Object is already in the target OU.");
                return "Error: Object is already in the target OU.";
            }

            Log($"🔐 Authenticating with user: {username}");
            // Use the context's authenticated server with explicit credentials
            string server = context.ConnectedServer ?? domain;
            
            Log($"🔍 Retrieving object details...");
            using (var objectEntry = new DirectoryEntry($"LDAP://{server}/{objectDistinguishedName}", username, password, AuthenticationTypes.Secure))
            {
                objectEntry.RefreshCache();

                using (var targetOU = new DirectoryEntry($"LDAP://{server}/{targetOUDistinguishedName}", username, password, AuthenticationTypes.Secure))
                {
                    targetOU.RefreshCache();

                    Log($"➡️  Moving object...");
                    // Perform the move
                    objectEntry.MoveTo(targetOU);
                    Log($"💾 Committing changes...");
                    objectEntry.CommitChanges();
                    Log($"✓ Move completed successfully!");
                }
            }

            return $"Success: Object moved to {targetOUDistinguishedName}";
        }
        catch (UnauthorizedAccessException)
        {
            Log("❌ Error: Access denied. Insufficient permissions to move object.");
            return "Error: Access denied. Insufficient permissions to move object.";
        }
        catch (System.DirectoryServices.DirectoryServicesCOMException ex)
        {
            Log($"❌ Error: AD operation failed - {ex.Message}");
            return $"Error: AD operation failed - {ex.Message}";
        }
        catch (Exception ex)
        {
            Log($"❌ Error: {ex.Message}");
            return $"Error: {ex.Message}";
        }
    }
}
