using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using ADToolbox.Core.Models;
using ADToolbox.Core.Services;

namespace ADToolbox.UI.ViewModels;

public class MicrosoftGroupDetailsWindowViewModel : ViewModelBase
{
    private readonly MicrosoftGraphSessionContext _graphSession;
    private readonly MicrosoftEntraUserGroupMembershipInfo _group;
    private readonly MicrosoftEntraGroupDetailsService _groupDetailsService;
    private readonly MicrosoftEntraGroupMembersService _groupMembersService;

    private readonly List<MicrosoftEntraUserInfo> _allMembers = [];

    private string _statusMessage = "Loading group details...";
    private MicrosoftEntraGroupDetails _details = new();
    private string _memberSearchQuery = string.Empty;
    private MicrosoftEntraUserInfo? _selectedMember;

    public ObservableCollection<MicrosoftEntraUserInfo> FilteredMembers { get; } = new();

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public string MemberSearchQuery
    {
        get => _memberSearchQuery;
        set
        {
            if (SetProperty(ref _memberSearchQuery, value))
            {
                ApplyMemberFilter();
            }
        }
    }

    public MicrosoftEntraUserInfo? SelectedMember
    {
        get => _selectedMember;
        set => SetProperty(ref _selectedMember, value);
    }

    public int TotalMemberCount => _allMembers.Count;

    public int FilteredMemberCount => FilteredMembers.Count;

    public bool IsMemberFilterActive => !string.IsNullOrWhiteSpace(MemberSearchQuery);

    public string MemberSummaryText => $"Showing {FilteredMemberCount} of {TotalMemberCount}";

    public string MembersHeaderText => $"👥 Group Members [{TotalMemberCount}]";

    public MicrosoftEntraGroupDetails Details
    {
        get => _details;
        private set
        {
            if (SetProperty(ref _details, value))
            {
                OnPropertyChanged(nameof(GroupNameText));
                OnPropertyChanged(nameof(GroupTypeText));
                OnPropertyChanged(nameof(DescriptionText));
            }
        }
    }

    public string GroupNameText => GetDisplayValue(Details.GroupName);
    public string GroupTypeText => GetDisplayValue(Details.GroupType);
    public string DescriptionText => GetDisplayValue(Details.Description);

    public MicrosoftGraphSessionContext GraphSessionContext => _graphSession;

    public string TenantName => string.IsNullOrWhiteSpace(_graphSession.TenantProfile.FriendlyName)
        ? _graphSession.TenantProfile.TenantId
        : _graphSession.TenantProfile.FriendlyName;

    public string ConnectedUser => string.IsNullOrWhiteSpace(_graphSession.AccountUsername)
        ? "Not available"
        : _graphSession.AccountUsername!;

    public string CloudObjectType => "Cloud Group Object";

    public MicrosoftGroupDetailsWindowViewModel(
        MicrosoftGraphSessionContext graphSession,
        MicrosoftEntraUserGroupMembershipInfo group,
        MicrosoftEntraGroupDetailsService? groupDetailsService = null,
        MicrosoftEntraGroupMembersService? groupMembersService = null)
    {
        _graphSession = graphSession;
        _group = group;
        _groupDetailsService = groupDetailsService ?? new MicrosoftEntraGroupDetailsService();
        _groupMembersService = groupMembersService ?? new MicrosoftEntraGroupMembersService();

        Details = new MicrosoftEntraGroupDetails
        {
            GroupId = group.GroupId,
            GroupName = group.GroupName,
            GroupType = group.GroupType
        };

        _ = LoadAsync();
    }

    public void OnMemberDoubleClick(MicrosoftEntraUserInfo member)
    {
        SelectedMember = member;
        StatusMessage = $"Opening user details: {member.DisplayName}";
    }

    private async Task LoadAsync()
    {
        try
        {
            var loaded = await _groupDetailsService.GetGroupDetailsAsync(_graphSession, _group.GroupId);

            if (string.IsNullOrWhiteSpace(loaded.GroupName))
                loaded.GroupName = _group.GroupName;

            if (string.IsNullOrWhiteSpace(loaded.GroupType))
                loaded.GroupType = _group.GroupType;

            Details = loaded;

            var members = await _groupMembersService.GetGroupMembersAsync(_graphSession, _group.GroupId);
            _allMembers.Clear();
            _allMembers.AddRange(members);
            ApplyMemberFilter();

            StatusMessage = "Ready.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to load group details: {ex.Message}";
        }
    }

    private void ApplyMemberFilter()
    {
        var query = MemberSearchQuery?.Trim() ?? string.Empty;

        IEnumerable<MicrosoftEntraUserInfo> members = _allMembers;
        if (!string.IsNullOrWhiteSpace(query))
        {
            members = members.Where(m =>
                (!string.IsNullOrWhiteSpace(m.DisplayName) && m.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(m.UserPrincipalName) && m.UserPrincipalName.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(m.Mail) && m.Mail.Contains(query, StringComparison.OrdinalIgnoreCase)));
        }

        FilteredMembers.Clear();
        foreach (var member in members)
        {
            FilteredMembers.Add(member);
        }

        OnPropertyChanged(nameof(TotalMemberCount));
        OnPropertyChanged(nameof(FilteredMemberCount));
        OnPropertyChanged(nameof(IsMemberFilterActive));
        OnPropertyChanged(nameof(MemberSummaryText));
        OnPropertyChanged(nameof(MembersHeaderText));
    }

    private static string GetDisplayValue(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? "Not Set" : value;
    }
}
