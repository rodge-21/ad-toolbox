using System;
using System.Collections.Generic;
using System.DirectoryServices;
using System.DirectoryServices.AccountManagement;
using System.Linq;
using System.Text.RegularExpressions;

namespace ADToolbox.Core.Services;

public class GroupManagementService
{
    /// <summary>
    /// Get all security groups in the domain
    /// </summary>
    public List<string> GetAllSecurityGroups(PrincipalContext context)
    {
        try
        {
            var groupSearcher = new PrincipalSearcher(new GroupPrincipal(context));
            var groups = new List<string>();

            foreach (var group in groupSearcher.FindAll().OfType<GroupPrincipal>())
            {
                groups.Add(group.SamAccountName);
                group.Dispose();
            }

            return groups.OrderBy(g => g).ToList();
        }
        catch (Exception ex)
        {
            throw new Exception($"Failed to retrieve groups: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Get groups that a user is a member of (optimized via memberOf attribute)
    /// </summary>
    public List<string> GetUserGroupMemberships(PrincipalContext context, string samAccountName)
    {
        try
        {
            var user = UserPrincipal.FindByIdentity(context, IdentityType.SamAccountName, samAccountName);
            if (user == null)
                throw new Exception($"User '{samAccountName}' not found.");

            var groups = new List<string>();

            // Use DirectoryEntry to get memberOf attribute (much faster than GetGroups())
            if (user.GetUnderlyingObject() is DirectoryEntry userEntry)
            {
                try
                {
                    // Get the memberOf attribute which contains all direct group memberships
                    userEntry.RefreshCache(new[] { "memberOf" });
                    var memberOfValues = userEntry.Properties["memberOf"];

                    // Parse each DN to extract the group name from CN
                    // DN format: CN=GroupName,OU=Groups,DC=domain,DC=com
                    foreach (string groupDn in memberOfValues)
                    {
                        try
                        {
                            var match = Regex.Match(groupDn, @"^CN=([^,]+)", RegexOptions.IgnoreCase);
                            if (match.Success)
                            {
                                // CN value is the group's sAMAccountName
                                groups.Add(match.Groups[1].Value);
                            }
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"Error parsing group DN: {ex.Message}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error retrieving memberOf attribute: {ex.Message}");
                }
            }

            user.Dispose();
            return groups.OrderBy(g => g).ToList();
        }
        catch (Exception ex)
        {
            throw new Exception($"Failed to get group memberships: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Add a user to a security group
    /// </summary>
    public void AddUserToGroup(PrincipalContext context, string samAccountName, string groupSamAccountName)
    {
        try
        {
            var user = UserPrincipal.FindByIdentity(context, IdentityType.SamAccountName, samAccountName);
            if (user == null)
                throw new Exception($"User '{samAccountName}' not found.");

            var group = GroupPrincipal.FindByIdentity(context, IdentityType.SamAccountName, groupSamAccountName);
            if (group == null)
                throw new Exception($"Group '{groupSamAccountName}' not found.");

            // Check if user is already a member
            var members = group.GetMembers(recursive: false);
            if (members.Any(m => m.SamAccountName == samAccountName))
            {
                throw new Exception($"User '{samAccountName}' is already a member of group '{groupSamAccountName}'.");
            }

            group.Members.Add(user);
            group.Save();

            user.Dispose();
            group.Dispose();
        }
        catch (Exception ex)
        {
            throw new Exception($"Failed to add user to group: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Remove a user from a security group
    /// </summary>
    public void RemoveUserFromGroup(PrincipalContext context, string samAccountName, string groupSamAccountName)
    {
        try
        {
            var user = UserPrincipal.FindByIdentity(context, IdentityType.SamAccountName, samAccountName);
            if (user == null)
                throw new Exception($"User '{samAccountName}' not found.");

            var group = GroupPrincipal.FindByIdentity(context, IdentityType.SamAccountName, groupSamAccountName);
            if (group == null)
                throw new Exception($"Group '{groupSamAccountName}' not found.");

            group.Members.Remove(user);
            group.Save();

            user.Dispose();
            group.Dispose();
        }
        catch (Exception ex)
        {
            throw new Exception($"Failed to remove user from group: {ex.Message}", ex);
        }
    }
}
