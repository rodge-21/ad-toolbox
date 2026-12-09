using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.DirectoryServices.AccountManagement;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using ADToolbox.Core.Models;
using ADToolbox.Core.Services;

namespace ADToolbox.UI.ViewModels;

public partial class UserDetailsWindowViewModel : ObservableObject
{
    [ObservableProperty]
    private string displayName = "";

    [ObservableProperty]
    private string samAccountName = "";

    [ObservableProperty]
    private ObservableCollection<UserAttribute> attributes = new();

    [ObservableProperty]
    private ObservableCollection<string> groupMemberships = new();

    [ObservableProperty]
    private string groupsLoadingStatus = "";

    public UserDetailsWindowViewModel()
    {
    }

    public void SetUserAttributes(UserInfo user, Dictionary<string, object?> allAttributes)
    {
        DisplayName = user.DisplayName;
        SamAccountName = user.SamAccountName;
        
        Attributes.Clear();
        
        // Group attributes by category
        var groups = new Dictionary<string, List<UserAttribute>>
        {
            { "Identity", new() },
            { "Contact", new() },
            { "Organization", new() },
            { "Account", new() },
            { "Other", new() }
        };

        foreach (var kvp in allAttributes)
        {
            // Skip group membership attributes - they're now in dedicated section
            if (kvp.Key.Equals("memberOf", StringComparison.OrdinalIgnoreCase))
                continue;

            var attr = new UserAttribute
            {
                Name = kvp.Key,
                Value = kvp.Value?.ToString() ?? "(empty)"
            };

            // Categorize
            string category = kvp.Key switch
            {
                "sAMAccountName" or "userPrincipalName" or "objectSid" or "distinguishedName" 
                    or "cn" or "name" or "displayName" => "Identity",
                "mail" or "telephoneNumber" or "mobile" or "homePhone" or "facsimileTelephoneNumber" 
                    or "streetAddress" or "city" or "state" or "postalCode" or "country" => "Contact",
                "department" or "manager" or "title" or "company" or "office" or "description" 
                    or "givenName" or "sn" => "Organization",
                "userAccountControl" or "accountExpires" or "pwdLastSet" or "lastLogon" 
                    or "lastLogonTimestamp" or "lockoutTime" or "whenCreated" or "whenChanged" 
                    or "passwordNotRequired" or "passwordNeverExpires" => "Account",
                _ => "Other"
            };

            groups[category].Add(attr);
        }

        // Add grouped attributes to collection
        foreach (var group in groups)
        {
            if (group.Value.Count > 0)
            {
                // Add category header
                Attributes.Add(new UserAttribute 
                { 
                    Name = $"--- {group.Key} ---",
                    Value = "",
                    IsHeader = true
                });

                // Add attributes in this category
                foreach (var attr in group.Value.OrderBy(a => a.Name))
                {
                    Attributes.Add(attr);
                }
            }
        }
    }

    /// <summary>
    /// Fetch and load group memberships for the user
    /// </summary>
    public async Task LoadGroupMemberships(PrincipalContext context, string samAccountName)
    {
        try
        {
            GroupsLoadingStatus = "Loading groups...";
            var groupService = new GroupManagementService();
            
            var groups = await Task.Run(() => 
                groupService.GetUserGroupMemberships(context, samAccountName));

            GroupMemberships.Clear();
            foreach (var group in groups)
            {
                GroupMemberships.Add(group);
            }

            if (groups.Count == 0)
                GroupsLoadingStatus = "No group memberships";
            else
                GroupsLoadingStatus = $"{groups.Count} group(s)";
        }
        catch (Exception ex)
        {
            GroupsLoadingStatus = $"Error loading groups: {ex.Message}";
        }
    }
}

public class UserAttribute
{
    public string Name { get; set; } = "";
    public string Value { get; set; } = "";
    public bool IsHeader { get; set; }
}
