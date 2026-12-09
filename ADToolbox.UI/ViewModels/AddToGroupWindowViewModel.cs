using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.DirectoryServices.AccountManagement;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using ADToolbox.Core.Services;

namespace ADToolbox.UI.ViewModels;

public partial class AddToGroupWindowViewModel : ViewModelBase
{
    private readonly string _userSamAccountName;
    private readonly string _userDisplayName;
    private readonly PrincipalContext _context;
    private ObservableCollection<GroupSelectionItem> _allGroups = new();

    public string UserSamAccountName => _userSamAccountName;
    public string UserDisplayName => _userDisplayName;
    public string UserDisplay => $"{_userDisplayName} ({_userSamAccountName})";

    private ObservableCollection<GroupSelectionItem> _filteredGroups = new();
    public ObservableCollection<GroupSelectionItem> FilteredGroups
    {
        get => _filteredGroups;
        set => SetProperty(ref _filteredGroups, value);
    }

    private string _searchText = "";
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                FilterGroups();
            }
        }
    }

    private string _statusMessage = "";
    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    private bool _isLoading = false;
    public bool IsLoading
    {
        get => _isLoading;
        set => SetProperty(ref _isLoading, value);
    }

    private bool _isAddCompleted;
    public bool IsAddCompleted
    {
        get => _isAddCompleted;
        set => SetProperty(ref _isAddCompleted, value);
    }

    public int SelectedGroupCount => _allGroups.Count(g => g.IsSelected);

    public string SelectedGroupCountText => $"Selected: {SelectedGroupCount} group{(SelectedGroupCount == 1 ? "" : "s")}";

    public AddToGroupWindowViewModel(string userSamAccountName, PrincipalContext context)
    {
        _userSamAccountName = userSamAccountName;
        _context = context;
        _userDisplayName = ResolveDisplayName(context, userSamAccountName);
    }

    private static string ResolveDisplayName(PrincipalContext context, string samAccountName)
    {
        try
        {
            var user = UserPrincipal.FindByIdentity(context, IdentityType.SamAccountName, samAccountName);
            if (user is null)
                return samAccountName;

            if (!string.IsNullOrWhiteSpace(user.DisplayName))
                return user.DisplayName;

            if (!string.IsNullOrWhiteSpace(user.Name))
                return user.Name;
        }
        catch
        {
            // Fallback to SAM account name if lookup fails.
        }

        return samAccountName;
    }

    [RelayCommand]
    public async Task LoadGroups()
    {
        try
        {
            IsLoading = true;
            StatusMessage = "Loading security groups...";

            var groupService = new GroupManagementService();
            var groups = await Task.Run(() => groupService.GetAllSecurityGroups(_context));

            _allGroups = new ObservableCollection<GroupSelectionItem>(
                groups.Select(g =>
                {
                    var item = new GroupSelectionItem { Name = g, IsSelected = false };
                    item.PropertyChanged += GroupItem_PropertyChanged;
                    return item;
                }));

            FilterGroups();

            StatusMessage = $"Found {groups.Count} group(s)";
            OnPropertyChanged(nameof(SelectedGroupCount));
            OnPropertyChanged(nameof(SelectedGroupCountText));
            IsLoading = false;
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error loading groups: {ex.Message}";
            IsLoading = false;
        }
    }

    private void FilterGroups()
    {
        if (string.IsNullOrWhiteSpace(SearchText))
        {
            FilteredGroups = new ObservableCollection<GroupSelectionItem>(_allGroups);
        }
        else
        {
            var filtered = _allGroups
                .Where(g => g.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase))
                .ToList();

            FilteredGroups = new ObservableCollection<GroupSelectionItem>(filtered);
        }
    }

    public string BuildConfirmationMessage()
    {
        var selected = GetSelectedGroups();
        var sb = new StringBuilder();
        sb.AppendLine("Add user to selected groups?");
        sb.AppendLine();
        sb.AppendLine("User:");
        sb.AppendLine(UserDisplay);
        sb.AppendLine();
        sb.AppendLine("Groups:");

        foreach (var group in selected)
        {
            sb.AppendLine($"- {group}");
        }

        sb.AppendLine();
        sb.Append("Proceed?");
        return sb.ToString();
    }

    public string[] GetSelectedGroups()
    {
        return _allGroups
            .Where(g => g.IsSelected)
            .Select(g => g.Name)
            .ToArray();
    }

    public async Task AddSelectedGroupsAsync()
    {
        var selectedGroups = GetSelectedGroups();
        if (selectedGroups.Length == 0)
        {
            StatusMessage = "Please select at least one group.";
            return;
        }

        try
        {
            IsAddCompleted = false;
            IsLoading = true;
            StatusMessage = "Processing selected groups...";

            var groupService = new GroupManagementService();
            var lines = new System.Collections.Generic.List<string>();
            var hadFailure = false;

            foreach (var group in selectedGroups)
            {
                try
                {
                    await Task.Run(() => groupService.AddUserToGroup(_context, _userSamAccountName, group));
                    lines.Add($"✓ Added to group: {group}");
                }
                catch (Exception ex)
                {
                    if (ex.Message.Contains("already a member", StringComparison.OrdinalIgnoreCase)
                        || ex.Message.Contains("already exists", StringComparison.OrdinalIgnoreCase))
                    {
                        lines.Add($"ℹ Already a member of: {group}");
                    }
                    else
                    {
                        hadFailure = true;
                        lines.Add($"✗ Failed to add to group: {group} - {ex.Message}");
                    }
                }
            }

            StatusMessage = string.Join(Environment.NewLine, lines);
            IsAddCompleted = !hadFailure;
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void GroupItem_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GroupSelectionItem.IsSelected))
        {
            OnPropertyChanged(nameof(SelectedGroupCount));
            OnPropertyChanged(nameof(SelectedGroupCountText));
        }
    }

    [RelayCommand]
    private void Cancel()
    {
        // Window will close from code-behind
    }
}

public partial class GroupSelectionItem : ViewModelBase
{
    private string _name = string.Empty;
    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}
