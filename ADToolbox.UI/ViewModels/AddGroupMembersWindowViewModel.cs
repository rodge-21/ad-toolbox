using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ADToolbox.Core.Models;

namespace ADToolbox.UI.ViewModels;

public partial class AddGroupMembersWindowViewModel : ObservableObject
{
    private readonly GroupManagementWindowViewModel _parentViewModel;
    private readonly Dictionary<string, SelectedUserInfo> _selectedUsersBySam =
        new(StringComparer.OrdinalIgnoreCase);

    [ObservableProperty]
    private string searchQuery = string.Empty;

    [ObservableProperty]
    private string searchStatus = "";

    [ObservableProperty]
    private bool isSearching = false;

    [ObservableProperty]
    private ObservableCollection<UserSelectionItem> availableUsers = new();

    [ObservableProperty]
    private bool lastAddOperationSucceeded;

    public int SelectedUsersCount => _selectedUsersBySam.Count;

    public string SelectedUsersCountText => $"Selected: {SelectedUsersCount} user{(SelectedUsersCount == 1 ? "" : "s")}";

    public string TargetGroupName =>
        string.IsNullOrWhiteSpace(_parentViewModel.Group.DisplayName)
            ? _parentViewModel.Group.SamAccountName
            : _parentViewModel.Group.DisplayName;

    public AddGroupMembersWindowViewModel(GroupManagementWindowViewModel parentViewModel)
    {
        _parentViewModel = parentViewModel;
    }

    [RelayCommand]
    public async Task Search()
    {
        if (string.IsNullOrWhiteSpace(SearchQuery))
        {
            SearchStatus = "Please enter a search term.";
            return;
        }

        IsSearching = true;
        try
        {
            var users = await _parentViewModel.GetAvailableUsersAsync(SearchQuery);

            foreach (var existing in AvailableUsers)
            {
                existing.PropertyChanged -= UserItem_PropertyChanged;
            }

            AvailableUsers.Clear();
            if (users.Count == 0)
            {
                SearchStatus = "No users found.";
                return;
            }

            foreach (var user in users)
            {
                var isSelected = _selectedUsersBySam.ContainsKey(user.SamAccountName);

                if (isSelected)
                {
                    _selectedUsersBySam[user.SamAccountName] = new SelectedUserInfo
                    {
                        DisplayName = user.DisplayName,
                        SamAccountName = user.SamAccountName,
                        UserPrincipalName = user.UserPrincipalName
                    };
                }

                var item = new UserSelectionItem
                {
                    DisplayName = user.DisplayName,
                    SamAccountName = user.SamAccountName,
                    UserPrincipalName = user.UserPrincipalName,
                    IsSelected = isSelected
                };

                item.PropertyChanged += UserItem_PropertyChanged;
                AvailableUsers.Add(item);
            }

            SearchStatus = $"Found {users.Count} user(s).";
        }
        catch (Exception ex)
        {
            SearchStatus = $"Error searching: {ex.Message}";
        }
        finally
        {
            IsSearching = false;
        }
    }

    [RelayCommand]
    public async Task AddSelectedUsers()
    {
        LastAddOperationSucceeded = false;

        var selectedSams = _selectedUsersBySam
            .Keys
            .ToList();

        if (selectedSams.Count == 0)
        {
            SearchStatus = "Please select at least one user to add.";
            return;
        }

        try
        {
            await _parentViewModel.AddMembersAsync(selectedSams);
            LastAddOperationSucceeded = true;
            // Dialog will be closed by the parent window
        }
        catch (Exception ex)
        {
            SearchStatus = $"Error adding members: {ex.Message}";
            LastAddOperationSucceeded = false;
        }
    }

    public void SelectAll()
    {
        foreach (var user in AvailableUsers)
        {
            user.IsSelected = true;
        }
    }

    public void DeselectAll()
    {
        foreach (var user in AvailableUsers)
        {
            user.IsSelected = false;
        }
    }

    public IReadOnlyList<SelectedUserInfo> GetSelectedUsers()
    {
        return _selectedUsersBySam.Values
            .OrderBy(u => u.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private void UserItem_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(UserSelectionItem.IsSelected) || sender is not UserSelectionItem item)
            return;

        if (string.IsNullOrWhiteSpace(item.SamAccountName))
            return;

        if (item.IsSelected)
        {
            _selectedUsersBySam[item.SamAccountName] = new SelectedUserInfo
            {
                DisplayName = item.DisplayName,
                SamAccountName = item.SamAccountName,
                UserPrincipalName = item.UserPrincipalName
            };
        }
        else
        {
            _selectedUsersBySam.Remove(item.SamAccountName);
        }

        OnPropertyChanged(nameof(SelectedUsersCount));
        OnPropertyChanged(nameof(SelectedUsersCountText));
    }
}

public class SelectedUserInfo
{
    public string DisplayName { get; set; } = string.Empty;
    public string SamAccountName { get; set; } = string.Empty;
    public string UserPrincipalName { get; set; } = string.Empty;
}

public partial class UserSelectionItem : ObservableObject
{
    [ObservableProperty]
    private string displayName = string.Empty;

    [ObservableProperty]
    private string samAccountName = string.Empty;

    [ObservableProperty]
    private string userPrincipalName = string.Empty;

    [ObservableProperty]
    private bool isSelected = false;
}
