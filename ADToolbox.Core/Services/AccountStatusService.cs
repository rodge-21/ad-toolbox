using System;
using System.Collections.Generic;
using System.DirectoryServices;
using System.DirectoryServices.AccountManagement;
using System.Globalization;
using System.Linq;
using ADToolbox.Core.Models;

namespace ADToolbox.Core.Services;

public class AccountStatusService
{
    /// <summary>
    /// Returns currently locked-out AD users.
    /// </summary>
    public List<LockedOutUserInfo> GetLockedOutUsers(ConnectionSession session)
    {
        if (session is null)
            throw new InvalidOperationException("No authenticated session is available.");

        var context = session.Context;
        var server = string.IsNullOrWhiteSpace(context.ConnectedServer)
            ? session.Domain
            : context.ConnectedServer;

        using var rootDse = new DirectoryEntry(
            $"LDAP://{server}/RootDSE",
            session.Username,
            session.GetPassword(),
            AuthenticationTypes.Secure);

        var defaultNamingContext = rootDse.Properties["defaultNamingContext"]?[0]?.ToString();
        if (string.IsNullOrWhiteSpace(defaultNamingContext))
            throw new InvalidOperationException("Unable to read default naming context for locked user discovery.");

        using var domainEntry = new DirectoryEntry(
            $"LDAP://{server}/{defaultNamingContext}",
            session.Username,
            session.GetPassword(),
            AuthenticationTypes.Secure);

        using var searcher = new DirectorySearcher(domainEntry)
        {
            Filter = "(&(objectCategory=person)(objectClass=user)(lockoutTime>=1))",
            PageSize = 500,
            SearchScope = SearchScope.Subtree
        };

        searcher.PropertiesToLoad.Add("displayName");
        searcher.PropertiesToLoad.Add("sAMAccountName");
        searcher.PropertiesToLoad.Add("lockoutTime");
        searcher.PropertiesToLoad.Add("distinguishedName");

        var users = new List<LockedOutUserInfo>();
        foreach (SearchResult result in searcher.FindAll())
        {
            var sam = GetProperty(result, "sAMAccountName");
            if (string.IsNullOrWhiteSpace(sam))
                continue;

            DateTime? lockedSince = null;
            var lockoutTimeRaw = result.Properties["lockoutTime"]?.Count > 0
                ? result.Properties["lockoutTime"][0]
                : null;

            if (lockoutTimeRaw is not null)
            {
                try
                {
                    var fileTime = Convert.ToInt64(lockoutTimeRaw, CultureInfo.InvariantCulture);
                    if (fileTime > 0)
                    {
                        lockedSince = DateTime.FromFileTimeUtc(fileTime).ToLocalTime();
                    }
                }
                catch
                {
                    lockedSince = null;
                }
            }

            users.Add(new LockedOutUserInfo
            {
                DisplayName = GetProperty(result, "displayName") ?? sam,
                SamAccountName = sam,
                IsLocked = true,
                LockedSince = lockedSince
            });
        }

        return users
            .OrderBy(u => u.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string? GetProperty(SearchResult result, string property)
    {
        if (!result.Properties.Contains(property) || result.Properties[property].Count == 0)
            return null;

        return result.Properties[property][0]?.ToString();
    }

    /// <summary>
    /// Enables an AD user account
    /// </summary>
    public bool EnableAccount(PrincipalContext context, string samAccountName)
    {
        try
        {
            using var userFilter = new UserPrincipal(context) { SamAccountName = samAccountName };
            using var searcher = new PrincipalSearcher(userFilter);
            var user = searcher.FindOne() as UserPrincipal;
            if (user == null)
                throw new InvalidOperationException($"User '{samAccountName}' not found");

            if (user.Enabled == true)
                return true;

            user.Enabled = true;
            user.Save();
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error enabling account: {ex.Message}");
            throw;
        }
    }

    /// <summary>
    /// Disables an AD user account
    /// </summary>
    public bool DisableAccount(PrincipalContext context, string samAccountName)
    {
        try
        {
            using var userFilter = new UserPrincipal(context) { SamAccountName = samAccountName };
            using var searcher = new PrincipalSearcher(userFilter);
            var user = searcher.FindOne() as UserPrincipal;
            if (user == null)
                throw new InvalidOperationException($"User '{samAccountName}' not found");

            if (user.Enabled == false)
                return true;

            user.Enabled = false;
            user.Save();
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error disabling account: {ex.Message}");
            throw;
        }
    }

    /// <summary>
    /// Unlocks an AD user account.
    /// </summary>
    public bool UnlockUserAccount(PrincipalContext context, string samAccountName)
    {
        try
        {
            using var userFilter = new UserPrincipal(context) { SamAccountName = samAccountName };
            using var searcher = new PrincipalSearcher(userFilter);
            var user = searcher.FindOne() as UserPrincipal;
            if (user == null)
                throw new InvalidOperationException($"User '{samAccountName}' not found");

            if (!user.IsAccountLockedOut())
                return true;

            user.UnlockAccount();
            user.Save();

            return !user.IsAccountLockedOut();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error unlocking account: {ex.Message}");
            throw;
        }
    }

    /// <summary>
    /// Backward-compatible alias.
    /// </summary>
    public bool UnlockAccount(PrincipalContext context, string samAccountName)
        => UnlockUserAccount(context, samAccountName);

    /// <summary>
    /// Returns true when AD reports the user account is currently locked out.
    /// </summary>
    public bool IsUserLockedOut(PrincipalContext context, string samAccountName)
    {
        try
        {
            using var userFilter = new UserPrincipal(context) { SamAccountName = samAccountName };
            using var searcher = new PrincipalSearcher(userFilter);
            var user = searcher.FindOne() as UserPrincipal;
            if (user == null)
                throw new InvalidOperationException($"User '{samAccountName}' not found");

            return user.IsAccountLockedOut();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error checking lock status: {ex.Message}");
            throw;
        }
    }

    /// <summary>
    /// Enables an AD computer account
    /// </summary>
    public bool EnableComputer(PrincipalContext context, string samAccountName)
    {
        try
        {
            using var computerFilter = new ComputerPrincipal(context) { SamAccountName = samAccountName };
            using var searcher = new PrincipalSearcher(computerFilter);
            var computer = searcher.FindOne() as ComputerPrincipal;
            if (computer == null)
                throw new InvalidOperationException($"Computer '{samAccountName}' not found");

            if (computer.Enabled == true)
                return true;

            computer.Enabled = true;
            computer.Save();
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error enabling computer: {ex.Message}");
            throw;
        }
    }

    /// <summary>
    /// Disables an AD computer account
    /// </summary>
    public bool DisableComputer(PrincipalContext context, string samAccountName)
    {
        try
        {
            using var computerFilter = new ComputerPrincipal(context) { SamAccountName = samAccountName };
            using var searcher = new PrincipalSearcher(computerFilter);
            var computer = searcher.FindOne() as ComputerPrincipal;
            if (computer == null)
                throw new InvalidOperationException($"Computer '{samAccountName}' not found");

            if (computer.Enabled == false)
                return true;

            computer.Enabled = false;
            computer.Save();
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error disabling computer: {ex.Message}");
            throw;
        }
    }

    /// <summary>
    /// Add members to a group
    /// </summary>
    public GroupMembershipAddResult AddMembersToGroup(PrincipalContext context, string groupSamAccountName, List<string> memberSamAccountNames)
    {
        var result = new GroupMembershipAddResult();

        try
        {
            using var groupFilter = new GroupPrincipal(context) { SamAccountName = groupSamAccountName };
            using var groupSearcher = new PrincipalSearcher(groupFilter);
            var group = groupSearcher.FindOne() as GroupPrincipal;
            if (group == null)
                throw new InvalidOperationException($"Group '{groupSamAccountName}' not found");

            foreach (var memberSam in memberSamAccountNames)
            {
                try
                {
                    using var userFilter = new UserPrincipal(context) { SamAccountName = memberSam };
                    using var userSearcher = new PrincipalSearcher(userFilter);
                    var user = userSearcher.FindOne() as UserPrincipal;
                    if (user != null)
                    {
                        if (!group.Members.Contains(user))
                        {
                            group.Members.Add(user);
                            result.Added.Add(memberSam);
                        }
                        else
                        {
                            result.AlreadyMembers.Add(memberSam);
                        }
                        continue;
                    }

                    using var computerFilter = new ComputerPrincipal(context) { SamAccountName = memberSam };
                    using var computerSearcher = new PrincipalSearcher(computerFilter);
                    var computer = computerSearcher.FindOne() as ComputerPrincipal;
                    if (computer != null)
                    {
                        if (!group.Members.Contains(computer))
                        {
                            group.Members.Add(computer);
                            result.Added.Add(memberSam);
                        }
                        else
                        {
                            result.AlreadyMembers.Add(memberSam);
                        }
                        continue;
                    }

                    Console.WriteLine($"Warning: Member '{memberSam}' not found");
                    result.Failed.Add(memberSam);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error adding member '{memberSam}': {ex.Message}");
                    result.Failed.Add(memberSam);
                }
            }

            group.Save();
            return result;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error adding members to group: {ex.Message}");
            throw;
        }
    }

    /// <summary>
    /// Remove a member from a group by distinguished name.
    /// </summary>
    public bool RemoveMemberFromGroup(PrincipalContext context, string groupSamAccountName, string memberDistinguishedName)
    {
        try
        {
            using var groupFilter = new GroupPrincipal(context) { SamAccountName = groupSamAccountName };
            using var groupSearcher = new PrincipalSearcher(groupFilter);
            var group = groupSearcher.FindOne() as GroupPrincipal;
            if (group == null)
                throw new InvalidOperationException($"Group '{groupSamAccountName}' not found");

            Principal? member = Principal.FindByIdentity(
    context,
    IdentityType.DistinguishedName,
    memberDistinguishedName);

            if (member == null)
                throw new InvalidOperationException($"Member '{memberDistinguishedName}' not found");

            if (group.Members.Contains(member))
            {
                group.Members.Remove(member);
                group.Save();
            }

            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error removing member from group: {ex.Message}");
            throw;
        }
    }
}
