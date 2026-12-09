using System;
using System.Collections.Generic;
using System.DirectoryServices.AccountManagement;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ADToolbox.Core.Models;

namespace ADToolbox.Core.Services;

public class BulkImportService
{
    private readonly AuditLogService _auditLogService;
    private Action<string>? _logCallback;

    public BulkImportService()
    {
        _auditLogService = new AuditLogService();
    }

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
    /// Generate a CSV template for bulk import
    /// </summary>
    public string GenerateTemplate()
    {
        var sb = new StringBuilder();
        sb.AppendLine("FirstName,LastName,Email,Department,Manager");
        sb.AppendLine("John,Doe,john.doe@company.com,IT,manager@company.com");
        sb.AppendLine("Jane,Smith,jane.smith@company.com,HR,hr-manager@company.com");
        return sb.ToString();
    }

    /// <summary>
    /// Parse CSV file for bulk import
    /// </summary>
    public List<BulkImportUser> ParseCsv(string filePath)
    {
        var users = new List<BulkImportUser>();

        try
        {
            // Use FileStream with FileShare.Read to avoid file locking issues
            string[] lines;
            using (var fileStream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var reader = new StreamReader(fileStream, Encoding.UTF8))
            {
                var linesList = new List<string>();
                string? line;
                while ((line = reader.ReadLine()) != null)
                {
                    linesList.Add(line);
                }
                lines = linesList.ToArray();
            }

            if (lines.Length < 2)
            {
                Log("❌ CSV file must have header and at least one data row");
                return users;
            }

            // Parse header
            var headers = lines[0].Split(',').Select(h => h.Trim().ToLower()).ToList();
            int firstNameIdx = headers.IndexOf("firstname");
            int lastNameIdx = headers.IndexOf("lastname");
            int emailIdx = headers.IndexOf("email");
            int deptIdx = headers.IndexOf("department");
            int managerIdx = headers.IndexOf("manager");

            if (firstNameIdx < 0 || lastNameIdx < 0)
            {
                Log("❌ CSV must contain FirstName and LastName columns");
                return users;
            }

            // Parse data rows
            for (int i = 1; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i]))
                    continue;

                var parts = lines[i].Split(',').Select(p => p.Trim()).ToList();
                if (parts.Count < 2 || string.IsNullOrWhiteSpace(parts[firstNameIdx]))
                    continue;

                var user = new BulkImportUser
                {
                    FirstName = parts[firstNameIdx],
                    LastName = parts[lastNameIdx],
                    Email = emailIdx >= 0 && emailIdx < parts.Count ? parts[emailIdx] : "",
                    Department = deptIdx >= 0 && deptIdx < parts.Count ? parts[deptIdx] : "",
                    Manager = managerIdx >= 0 && managerIdx < parts.Count ? parts[managerIdx] : ""
                };

                users.Add(user);
            }

            Log($"✓ Parsed {users.Count} users from CSV");
            return users;
        }
        catch (Exception ex)
        {
            Log($"❌ Error parsing CSV: {ex.Message}");
            return users;
        }
    }

    /// <summary>
    /// Bulk import users to AD
    /// </summary>
    public async Task<int> BulkImportUsersAsync(
        PrincipalContext context,
        List<BulkImportUser> users,
        string username,
        string password)
    {
        var result = await BulkImportUsersWithResultAsync(context, users, username, password);
        return result.SuccessCount;
    }

    public async Task<BulkImportResult> BulkImportUsersWithResultAsync(
        PrincipalContext context,
        List<BulkImportUser> users,
        string username,
        string password)
    {
        return await Task.Run(() => BulkImportUsersSync(context, users, username, password));
    }

    private BulkImportResult BulkImportUsersSync(
        PrincipalContext context,
        List<BulkImportUser> users,
        string username,
        string password)
    {
        var result = new BulkImportResult();

        Log($"🔄 Starting bulk import of {users.Count} users...\n");

        // Get Users container once
        System.DirectoryServices.DirectoryEntry usersContainer = null;
        try
        {
            usersContainer = GetUsersContainer(context, username, password);
        }
        catch (Exception ex)
        {
            Log($"❌ Error accessing Users container: {ex.Message}");
            return result;
        }

        foreach (var user in users)
        {
            try
            {
                string samAccountName = user.GetSamAccountName();

                // Check if user already exists
                var existingUser = UserPrincipal.FindByIdentity(
                    context,
                    IdentityType.SamAccountName,
                    samAccountName);

                if (existingUser != null)
                {
                    Log($"⏭️ Skipping {samAccountName} (already exists)");
                    result.SkipCount++;
                    continue;
                }

                // Create user using DirectoryEntry (more reliable for container placement)
                string userCN = $"CN={user.FirstName} {user.LastName}";
                System.DirectoryServices.DirectoryEntry newUserEntry = usersContainer.Children.Add(
                    userCN,
                    "user");

                newUserEntry.Properties["sAMAccountName"].Value = samAccountName;
                string userPrincipalName = $"{samAccountName}@{(context.Name ?? context.ConnectedServer)}";
                newUserEntry.Properties["userPrincipalName"].Value = userPrincipalName;
                newUserEntry.Properties["givenName"].Value = user.FirstName;
                newUserEntry.Properties["sn"].Value = user.LastName;
                newUserEntry.Properties["displayName"].Value = $"{user.FirstName} {user.LastName}";
                
                if (!string.IsNullOrEmpty(user.Email))
                    newUserEntry.Properties["mail"].Value = user.Email;
                    
                if (!string.IsNullOrEmpty(user.Department))
                    newUserEntry.Properties["department"].Value = user.Department;

                // Save the user entry
                newUserEntry.CommitChanges();

                Log($"✓ Created: {samAccountName}");

                // Enable account and set password
                try
                {
                    newUserEntry.Properties["userAccountControl"].Value = 512; // NORMAL_ACCOUNT
                    
                    // Set password (must be done after creation)
                    string generatedPassword = GenerateRandomPassword();
                    newUserEntry.Invoke("SetPassword", new object[] { generatedPassword });
                    newUserEntry.Properties["pwdLastSet"].Value = 0; // Force change at next login
                    newUserEntry.CommitChanges();
                    
                    Log($"  🔐 Password: {generatedPassword}");

                    result.CreatedCredentials.Add(new BulkImportCreatedCredential
                    {
                        FirstName = user.FirstName,
                        LastName = user.LastName,
                        SamAccountName = samAccountName,
                        UserPrincipalName = userPrincipalName,
                        TemporaryPassword = generatedPassword,
                        MustChangeAtLogon = true
                    });
                }
                catch (Exception pwdEx)
                {
                    Log($"  ⚠ Password set warning: {pwdEx.Message}");
                }

                // Assign manager if specified
                if (!string.IsNullOrEmpty(user.Manager))
                {
                    try
                    {
                        var manager = FindUserByEmail(context, user.Manager);
                        if (manager != null)
                        {
                            newUserEntry.Properties["manager"].Clear();
                            newUserEntry.Properties["manager"].Add(manager.DistinguishedName);
                            newUserEntry.CommitChanges();
                            Log($"  👤 Manager assigned: {user.Manager}");
                        }
                    }
                    catch (Exception managerEx)
                    {
                        Log($"  ⚠ Manager assignment skipped: {managerEx.Message}");
                    }
                }

                newUserEntry.Dispose();
                result.SuccessCount++;
            }
            catch (Exception ex)
            {
                Log($"❌ Error creating {user.FirstName} {user.LastName}: {ex.Message}");
            }
        }

        usersContainer?.Dispose();

        Log($"\n✅ Import complete: {result.SuccessCount} created, {result.SkipCount} skipped");

        // Audit log
        _auditLogService.LogAuditEntry(new AuditLogEntry
        {
            Action = "Bulk Import Users",
            TargetUser = "Multiple",
            Result = $"Imported {result.SuccessCount} users, skipped {result.SkipCount}",
            Status = "Success",
            Timestamp = DateTime.Now,
            AdminUsername = Environment.UserName,
            Domain = context.ConnectedServer
        });

        return result;
    }

    public void ExportCreatedCredentialsCsv(
        string filePath,
        IReadOnlyCollection<BulkImportCreatedCredential> createdCredentials,
        string adminUsername,
        string domain)
    {
        var sb = new StringBuilder();
        sb.AppendLine("FirstName,LastName,SamAccountName,UserPrincipalName,TemporaryPassword,MustChangeAtLogon");

        foreach (var item in createdCredentials)
        {
            sb.AppendLine(
                $"{EscapeCsv(item.FirstName)},{EscapeCsv(item.LastName)},{EscapeCsv(item.SamAccountName)},{EscapeCsv(item.UserPrincipalName)},{EscapeCsv(item.TemporaryPassword)},{item.MustChangeAtLogon}");
        }

        File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);

        _auditLogService.LogAuditEntry(new AuditLogEntry
        {
            Action = "Export Bulk Import Credentials",
            TargetUser = "Multiple",
            Result = $"Exported {createdCredentials.Count} created user credentials to CSV",
            Status = "Success",
            Timestamp = DateTime.Now,
            AdminUsername = adminUsername,
            Domain = domain
        });
    }

    private static string EscapeCsv(string? value)
    {
        var safe = value ?? string.Empty;
        return $"\"{safe.Replace("\"", "\"\"")}\"";
    }

    private System.DirectoryServices.DirectoryEntry GetUsersContainer(
        PrincipalContext context,
        string username,
        string password)
    {
        // Get the Users container in the domain using authenticated session credentials
        var entry = new System.DirectoryServices.DirectoryEntry(
            $"LDAP://{context.ConnectedServer}",
            username,
            password,
            System.DirectoryServices.AuthenticationTypes.Secure);
        var search = new System.DirectoryServices.DirectorySearcher(entry)
        {
            Filter = "(cn=Users)"
        };

        var result = search.FindOne();
        return result?.GetDirectoryEntry() ?? entry;
    }

    private UserPrincipal? FindUserByEmail(PrincipalContext context, string email)
    {
        try
        {
            return UserPrincipal.FindByIdentity(context, IdentityType.Name, email) ??
                   UserPrincipal.FindByIdentity(context, IdentityType.SamAccountName, email);
        }
        catch
        {
            return null;
        }
    }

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

        string allChars = lowercase + uppercase + digits + special;
        for (int i = 0; i < 8; i++)
        {
            password.Add(allChars[random.Next(allChars.Length)]);
        }

        return new string(password.OrderBy(x => random.Next()).ToArray());
    }

    private bool SetPassword(UserPrincipal user, string password)
    {
        try
        {
            user.SetPassword(password);
            // Don't call ExpirePasswordNow() - user can use password as-is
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
