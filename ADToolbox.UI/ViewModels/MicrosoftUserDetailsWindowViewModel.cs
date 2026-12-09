using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using ADToolbox.Core.Models;
using ADToolbox.Core.Services;

namespace ADToolbox.UI.ViewModels;

public class MicrosoftUserDetailsWindowViewModel : ViewModelBase
{
    private readonly MicrosoftGraphSessionContext _graphSession;
    private readonly MicrosoftEntraUserInfo _user;
    private readonly MicrosoftEntraUserDetailsService _detailsService;
    private readonly MicrosoftEntraUserGroupMembershipService _groupMembershipService;
    private readonly MicrosoftEntraUserAssignedDevicesService _assignedDevicesService;

    private readonly List<MicrosoftEntraUserGroupMembershipInfo> _allGroups = [];

    private string _statusMessage = "Loading user details...";
    private MicrosoftEntraUserDetails _details = new();
    private string _groupSearchQuery = string.Empty;
    private MicrosoftEntraUserGroupMembershipInfo? _selectedGroup;
    private MicrosoftEntraUserAssignedDeviceInfo? _selectedAssignedDevice;
    private string _selectedTab = "AccountDetails";

    public ObservableCollection<MicrosoftEntraUserGroupMembershipInfo> FilteredGroups { get; } = new();
    public ObservableCollection<MicrosoftEntraUserAssignedDeviceInfo> AssignedDevices { get; } = new();

    public MicrosoftGraphSessionContext GraphSessionContext => _graphSession;

    public string TenantName => string.IsNullOrWhiteSpace(_graphSession.TenantProfile.FriendlyName)
        ? _graphSession.TenantProfile.TenantId
        : _graphSession.TenantProfile.FriendlyName;

    public string ConnectedUser => string.IsNullOrWhiteSpace(_graphSession.AccountUsername)
        ? "Not available"
        : _graphSession.AccountUsername!;

    public string CloudObjectType => "Cloud User Object";

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public string GroupSearchQuery
    {
        get => _groupSearchQuery;
        set
        {
            if (SetProperty(ref _groupSearchQuery, value))
            {
                ApplyGroupFilter();
            }
        }
    }

    public MicrosoftEntraUserGroupMembershipInfo? SelectedGroup
    {
        get => _selectedGroup;
        set => SetProperty(ref _selectedGroup, value);
    }

    public MicrosoftEntraUserAssignedDeviceInfo? SelectedAssignedDevice
    {
        get => _selectedAssignedDevice;
        set => SetProperty(ref _selectedAssignedDevice, value);
    }

    public int TotalGroupCount => _allGroups.Count;

    public int FilteredGroupCount => FilteredGroups.Count;

    public bool IsGroupFilterActive => !string.IsNullOrWhiteSpace(GroupSearchQuery);

    public string GroupSummaryText => IsGroupFilterActive
        ? $"Showing {FilteredGroupCount} of {TotalGroupCount} groups"
        : $"{TotalGroupCount} group(s)";

    public bool HasAssignedDevices => AssignedDevices.Count > 0;
    public bool HasNoAssignedDevices => !HasAssignedDevices;

    public string AssignedDevicesSummaryText => AssignedDevices.Count == 0
        ? "No Entra devices are currently registered to this user."
        : $"{AssignedDevices.Count} assigned device(s).";

    public string DisplayNameText => GetDisplayValue(Details.DisplayName);
    public string UserPrincipalNameText => GetDisplayValue(Details.UserPrincipalName);
    public string MailText => GetDisplayValue(Details.Mail);
    public string IdText => GetDisplayValue(Details.Id);
    public string CreatedDateText => GetDisplayValue(Details.CreatedDateTime);
    public string AssignedLicensesText => FormatListForDisplay(Details.AssignedLicenseSkuIds);
    public string AssignedApplicationsText => FormatListForDisplay(Details.AssignedApplications);
    public string GivenNameText => GetDisplayValue(Details.GivenName);
    public string SurnameText => GetDisplayValue(Details.Surname);
    public string CompanyNameText => GetDisplayValue(Details.CompanyName);
    public string DepartmentText => GetDisplayValue(Details.Department);
    public string JobTitleText => GetDisplayValue(Details.JobTitle);
    public string OfficeLocationText => GetDisplayValue(Details.OfficeLocation);
    public string MobilePhoneText => GetDisplayValue(Details.MobilePhone);

    public string SelectedTab
    {
        get => _selectedTab;
        set
        {
            if (SetProperty(ref _selectedTab, value))
            {
                OnPropertyChanged(nameof(IsAccountDetailsTabSelected));
                OnPropertyChanged(nameof(IsGroupMembershipsTabSelected));
                OnPropertyChanged(nameof(IsAssignedDevicesTabSelected));
                OnPropertyChanged(nameof(IsAccountDetailsTabNotSelected));
                OnPropertyChanged(nameof(IsGroupMembershipsTabNotSelected));
                OnPropertyChanged(nameof(IsAssignedDevicesTabNotSelected));
                OnPropertyChanged(nameof(AccountDetailsTabClasses));
                OnPropertyChanged(nameof(GroupMembershipsTabClasses));
                OnPropertyChanged(nameof(AssignedDevicesTabClasses));
            }
        }
    }

    public bool IsAccountDetailsTabSelected =>
        string.Equals(SelectedTab, "AccountDetails", StringComparison.OrdinalIgnoreCase);

    public bool IsGroupMembershipsTabSelected =>
        string.Equals(SelectedTab, "GroupMemberships", StringComparison.OrdinalIgnoreCase);

    public bool IsAssignedDevicesTabSelected =>
        string.Equals(SelectedTab, "AssignedDevices", StringComparison.OrdinalIgnoreCase);

    public bool IsAccountDetailsTabNotSelected => !IsAccountDetailsTabSelected;
    public bool IsGroupMembershipsTabNotSelected => !IsGroupMembershipsTabSelected;
    public bool IsAssignedDevicesTabNotSelected => !IsAssignedDevicesTabSelected;

    public string AccountDetailsTabClasses => IsAccountDetailsTabSelected ? "adt-pill-tab adt-pill-tab-selected" : "adt-pill-tab";
    public string GroupMembershipsTabClasses => IsGroupMembershipsTabSelected ? "adt-pill-tab adt-pill-tab-selected" : "adt-pill-tab";
    public string AssignedDevicesTabClasses => IsAssignedDevicesTabSelected ? "adt-pill-tab adt-pill-tab-selected" : "adt-pill-tab";

    public MicrosoftEntraUserDetails Details
    {
        get => _details;
        private set
        {
            if (SetProperty(ref _details, value))
            {
                OnPropertyChanged(nameof(DisplayNameText));
                OnPropertyChanged(nameof(UserPrincipalNameText));
                OnPropertyChanged(nameof(MailText));
                OnPropertyChanged(nameof(IdText));
                OnPropertyChanged(nameof(CreatedDateText));
                OnPropertyChanged(nameof(AssignedLicensesText));
                OnPropertyChanged(nameof(AssignedApplicationsText));
                OnPropertyChanged(nameof(GivenNameText));
                OnPropertyChanged(nameof(SurnameText));
                OnPropertyChanged(nameof(CompanyNameText));
                OnPropertyChanged(nameof(DepartmentText));
                OnPropertyChanged(nameof(JobTitleText));
                OnPropertyChanged(nameof(OfficeLocationText));
                OnPropertyChanged(nameof(MobilePhoneText));
            }
        }
    }

    public MicrosoftUserDetailsWindowViewModel(
        MicrosoftGraphSessionContext graphSession,
        MicrosoftEntraUserInfo user,
        MicrosoftEntraUserDetailsService? detailsService = null,
        MicrosoftEntraUserGroupMembershipService? groupMembershipService = null,
        MicrosoftEntraUserAssignedDevicesService? assignedDevicesService = null)
    {
        _graphSession = graphSession;
        _user = user;
        _detailsService = detailsService ?? new MicrosoftEntraUserDetailsService();
        _groupMembershipService = groupMembershipService ?? new MicrosoftEntraUserGroupMembershipService();
        _assignedDevicesService = assignedDevicesService ?? new MicrosoftEntraUserAssignedDevicesService();

        _ = LoadAsync();
    }

    public void OnGroupDoubleClick(MicrosoftEntraUserGroupMembershipInfo group)
    {
        SelectedGroup = group;
        StatusMessage = $"Opening group details: {group.GroupName}";
    }

    public void SelectAccountDetailsTab() => SelectedTab = "AccountDetails";

    public void SelectGroupMembershipsTab() => SelectedTab = "GroupMemberships";

    public void SelectAssignedDevicesTab() => SelectedTab = "AssignedDevices";

    private async Task LoadAsync()
    {
        try
        {
            Details = await _detailsService.GetUserDetailsAsync(_graphSession, _user.Id);
            var groups = await _groupMembershipService.GetUserGroupMembershipsAsync(_graphSession, _user.Id);
            var devices = await _assignedDevicesService.GetAssignedDevicesAsync(_graphSession, _user.Id);

            _allGroups.Clear();
            _allGroups.AddRange(groups.OrderBy(g => g.GroupName, StringComparer.OrdinalIgnoreCase));
            ApplyGroupFilter();

            AssignedDevices.Clear();
            foreach (var device in devices)
            {
                AssignedDevices.Add(device);
            }

            SelectedAssignedDevice = null;

            OnPropertyChanged(nameof(HasAssignedDevices));
            OnPropertyChanged(nameof(HasNoAssignedDevices));
            OnPropertyChanged(nameof(AssignedDevicesSummaryText));

            StatusMessage = "Ready.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to load details: {ex.Message}";
        }
    }

    private void ApplyGroupFilter()
    {
        var query = GroupSearchQuery?.Trim() ?? string.Empty;

        IEnumerable<MicrosoftEntraUserGroupMembershipInfo> groups = _allGroups;
        if (!string.IsNullOrWhiteSpace(query))
        {
            groups = groups.Where(g =>
                (!string.IsNullOrWhiteSpace(g.GroupName) && g.GroupName.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(g.GroupType) && g.GroupType.Contains(query, StringComparison.OrdinalIgnoreCase)));
        }

        FilteredGroups.Clear();
        foreach (var group in groups)
        {
            FilteredGroups.Add(group);
        }

        OnPropertyChanged(nameof(TotalGroupCount));
        OnPropertyChanged(nameof(FilteredGroupCount));
        OnPropertyChanged(nameof(IsGroupFilterActive));
        OnPropertyChanged(nameof(GroupSummaryText));
    }

    private static string GetDisplayValue(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? "Not Set" : value;
    }

    private static string FormatListForDisplay(IReadOnlyCollection<string>? values)
    {
        if (values is null || values.Count == 0)
            return "Not Set";

        return string.Join(Environment.NewLine, values.Where(v => !string.IsNullOrWhiteSpace(v)));
    }
}
