using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using ADToolbox.Core.Models;
using ADToolbox.Core.Services;
using CommunityToolkit.Mvvm.Input;

namespace ADToolbox.UI.ViewModels;

public class MicrosoftUserSearchWindowViewModel : ViewModelBase
{
    private readonly MicrosoftGraphSessionContext _graphSession;
    private readonly MicrosoftEntraUserSearchService _userSearchService;
    private readonly MicrosoftEntraGroupSearchService _groupSearchService;
    private readonly MicrosoftEntraDeviceSearchService _deviceSearchService;

    private readonly List<MicrosoftEntraUserInfo> _loadedUsers = [];
    private readonly List<MicrosoftEntraGroupInfo> _loadedGroups = [];
    private readonly List<MicrosoftEntraDeviceInfo> _loadedDevices = [];

    private string _tenantName = string.Empty;
    private string _searchQuery = string.Empty;
    private string _statusMessage = "Ready.";
    private bool _isLoading;
    private bool _isLoadingMore;
    private string _loadingMoreMessage = string.Empty;
    private MicrosoftEntraUserInfo? _selectedUser;
    private MicrosoftEntraGroupInfo? _selectedGroup;
    private MicrosoftEntraDeviceInfo? _selectedDevice;
    private string _selectedSearchType = "Users";

    private string? _usersNextLink;
    private string? _groupsNextLink;
    private string? _devicesNextLink;

    private string _usersFilterQuery = string.Empty;
    private string _groupsFilterQuery = string.Empty;
    private string _devicesFilterQuery = string.Empty;

    public ObservableCollection<string> SearchTypes { get; } = ["Users", "Groups", "Devices"];

    public ObservableCollection<MicrosoftEntraUserInfo> Users { get; } = new();
    public ObservableCollection<MicrosoftEntraGroupInfo> Groups { get; } = new();
    public ObservableCollection<MicrosoftEntraDeviceInfo> Devices { get; } = new();

    public IAsyncRelayCommand SearchCommand { get; }
    public IAsyncRelayCommand LoadMoreCommand { get; }

    public string TenantName
    {
        get => _tenantName;
        private set => SetProperty(ref _tenantName, value);
    }

    public string ConnectedUser => string.IsNullOrWhiteSpace(_graphSession.AccountUsername)
        ? "Not available"
        : _graphSession.AccountUsername!;

    public string LicenseText => "Microsoft Entra ID Free";

    public string SearchCardTitle => "Browse Microsoft Entra Objects";

    public string ResultsCardTitle => SelectedSearchType switch
    {
        "Groups" => "Group Results",
        "Devices" => "Device Results",
        _ => "User Results"
    };

    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            if (SetProperty(ref _searchQuery, value))
            {
                SaveFilterForSelectedType(value);
                ApplyFilterForSelectedType();
                RaiseFooterChanged();
            }
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (SetProperty(ref _isLoading, value))
            {
                OnPropertyChanged(nameof(CanLoadMore));
            }
        }
    }

    public bool CanLoadMore => !IsLoading && HasNextPageForSelectedType;

    public bool HasNextPageForSelectedType => SelectedSearchType switch
    {
        "Groups" => !string.IsNullOrWhiteSpace(_groupsNextLink),
        "Devices" => !string.IsNullOrWhiteSpace(_devicesNextLink),
        _ => !string.IsNullOrWhiteSpace(_usersNextLink)
    };

    public string ResultsFooterText
    {
        get
        {
            if (_isLoadingMore && !string.IsNullOrWhiteSpace(_loadingMoreMessage))
                return _loadingMoreMessage;

            var label = CurrentTypeLabel;
            var query = SearchQuery?.Trim() ?? string.Empty;
            var loadedCount = LoadedCountForSelectedType;
            var visibleCount = VisibleCountForSelectedType;
            var hasMore = HasNextPageForSelectedType;

            if (loadedCount == 0)
            {
                return string.IsNullOrWhiteSpace(query)
                    ? $"No {label} are loaded."
                    : $"No loaded {label} match \"{query}\".";
            }

            if (!string.IsNullOrWhiteSpace(query) && visibleCount == 0)
            {
                return $"No loaded {label} match \"{query}\".";
            }

            var baseText = string.IsNullOrWhiteSpace(query)
                ? $"{loadedCount} {label} loaded"
                : $"Showing {visibleCount} of {loadedCount} loaded {label}";

            if (hasMore)
                return $"{baseText} • More available";

            return $"{baseText} • All loaded";
        }
    }

    public MicrosoftGraphSessionContext GraphSessionContext => _graphSession;

    public string SelectedSearchType
    {
        get => _selectedSearchType;
        set
        {
            if (SetProperty(ref _selectedSearchType, value))
            {
                OnPropertyChanged(nameof(IsUsersSearchSelected));
                OnPropertyChanged(nameof(IsGroupsSearchSelected));
                OnPropertyChanged(nameof(IsDevicesSearchSelected));
                OnPropertyChanged(nameof(SearchPlaceholderText));
                OnPropertyChanged(nameof(ResultsCardTitle));
                OnPropertyChanged(nameof(HasNextPageForSelectedType));
                OnPropertyChanged(nameof(CanLoadMore));

                SearchQuery = GetFilterForSelectedType();
                _ = EnsureInitialLoadForSelectedTypeAsync();
            }
        }
    }

    public bool IsUsersSearchSelected => string.Equals(SelectedSearchType, "Users", StringComparison.OrdinalIgnoreCase);

    public bool IsGroupsSearchSelected => string.Equals(SelectedSearchType, "Groups", StringComparison.OrdinalIgnoreCase);

    public bool IsDevicesSearchSelected => string.Equals(SelectedSearchType, "Devices", StringComparison.OrdinalIgnoreCase);

    public string SearchPlaceholderText => SelectedSearchType switch
    {
        "Groups" => "Filter loaded groups",
        "Devices" => "Filter loaded devices",
        _ => "Filter loaded users"
    };

    public MicrosoftEntraUserInfo? SelectedUser
    {
        get => _selectedUser;
        set => SetProperty(ref _selectedUser, value);
    }

    public MicrosoftEntraGroupInfo? SelectedGroup
    {
        get => _selectedGroup;
        set => SetProperty(ref _selectedGroup, value);
    }

    public MicrosoftEntraDeviceInfo? SelectedDevice
    {
        get => _selectedDevice;
        set => SetProperty(ref _selectedDevice, value);
    }

    private string CurrentTypeLabel => IsGroupsSearchSelected ? "groups" : IsDevicesSearchSelected ? "devices" : "users";

    private int LoadedCountForSelectedType => IsGroupsSearchSelected ? _loadedGroups.Count : IsDevicesSearchSelected ? _loadedDevices.Count : _loadedUsers.Count;

    private int VisibleCountForSelectedType => IsGroupsSearchSelected ? Groups.Count : IsDevicesSearchSelected ? Devices.Count : Users.Count;

    public MicrosoftUserSearchWindowViewModel(
        MicrosoftGraphSessionContext graphSession,
        MicrosoftEntraUserSearchService? userSearchService = null,
        MicrosoftEntraGroupSearchService? groupSearchService = null,
        MicrosoftEntraDeviceSearchService? deviceSearchService = null)
    {
        _graphSession = graphSession;
        _userSearchService = userSearchService ?? new MicrosoftEntraUserSearchService();
        _groupSearchService = groupSearchService ?? new MicrosoftEntraGroupSearchService();
        _deviceSearchService = deviceSearchService ?? new MicrosoftEntraDeviceSearchService();

        SearchCommand = new AsyncRelayCommand(ApplyFilterCommandAsync);
        LoadMoreCommand = new AsyncRelayCommand(LoadMoreAsync, () => CanLoadMore);

        TenantName = string.IsNullOrWhiteSpace(graphSession.TenantProfile.FriendlyName)
            ? graphSession.TenantProfile.TenantId
            : graphSession.TenantProfile.FriendlyName;

        _ = EnsureInitialLoadForSelectedTypeAsync();
    }

    public void ClearForDisconnect()
    {
        Users.Clear();
        Groups.Clear();
        Devices.Clear();
        _loadedUsers.Clear();
        _loadedGroups.Clear();
        _loadedDevices.Clear();
        _usersNextLink = null;
        _groupsNextLink = null;
        _devicesNextLink = null;
        _usersFilterQuery = string.Empty;
        _groupsFilterQuery = string.Empty;
        _devicesFilterQuery = string.Empty;
        SelectedUser = null;
        SelectedGroup = null;
        SelectedDevice = null;
        SearchQuery = string.Empty;
        StatusMessage = "Disconnected.";
        RaiseFooterChanged();
    }

    public async Task RefreshSelectedTypeAsync()
    {
        if (IsLoading)
            return;

        if (IsUsersSearchSelected)
        {
            _loadedUsers.Clear();
            Users.Clear();
            _usersNextLink = null;
            await LoadUsersPageAsync(null);
            return;
        }

        if (IsGroupsSearchSelected)
        {
            _loadedGroups.Clear();
            Groups.Clear();
            _groupsNextLink = null;
            await LoadGroupsPageAsync(null);
            return;
        }

        _loadedDevices.Clear();
        Devices.Clear();
        _devicesNextLink = null;
        await LoadDevicesPageAsync(null);
    }

    private Task ApplyFilterCommandAsync()
    {
        ApplyFilterForSelectedType();
        RaiseFooterChanged();
        return Task.CompletedTask;
    }

    private async Task EnsureInitialLoadForSelectedTypeAsync()
    {
        if (IsLoading)
            return;

        if (IsUsersSearchSelected && _loadedUsers.Count == 0)
        {
            await LoadInitialUsersAsync();
            return;
        }

        if (IsGroupsSearchSelected && _loadedGroups.Count == 0)
        {
            await LoadInitialGroupsAsync();
            return;
        }

        if (IsDevicesSearchSelected && _loadedDevices.Count == 0)
        {
            await LoadInitialDevicesAsync();
            return;
        }

        ApplyFilterForSelectedType();
        RaiseFooterChanged();
    }

    private async Task LoadMoreAsync()
    {
        if (IsLoading)
            return;

        if (!HasNextPageForSelectedType)
        {
            StatusMessage = $"No more {CurrentTypeLabel} are available.";
            return;
        }

        if (IsUsersSearchSelected)
        {
            await LoadUsersPageAsync(_usersNextLink);
            return;
        }

        if (IsGroupsSearchSelected)
        {
            await LoadGroupsPageAsync(_groupsNextLink);
            return;
        }

        await LoadDevicesPageAsync(_devicesNextLink);
    }

    private async Task LoadInitialUsersAsync() => await LoadUsersPageAsync(null);

    private async Task LoadInitialGroupsAsync() => await LoadGroupsPageAsync(null);

    private async Task LoadInitialDevicesAsync() => await LoadDevicesPageAsync(null);

    private async Task LoadUsersPageAsync(string? nextLink)
    {
        IsLoading = true;
        _isLoadingMore = !string.IsNullOrWhiteSpace(nextLink);
        _loadingMoreMessage = _isLoadingMore ? "Loading more users..." : "Loading users...";
        RaiseFooterChanged();

        try
        {
            var page = await _userSearchService.GetUsersPageAsync(_graphSession, nextLink, 100);
            _usersNextLink = page.NextLink;

            AppendDistinctById(_loadedUsers, page.Items, u => u.Id);
            ApplyUsersFilter();
            StatusMessage = "Ready.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"User browse failed: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
            _isLoadingMore = false;
            _loadingMoreMessage = string.Empty;
            OnPropertyChanged(nameof(HasNextPageForSelectedType));
            OnPropertyChanged(nameof(CanLoadMore));
            LoadMoreCommand.NotifyCanExecuteChanged();
            RaiseFooterChanged();
        }
    }

    private async Task LoadGroupsPageAsync(string? nextLink)
    {
        IsLoading = true;
        _isLoadingMore = !string.IsNullOrWhiteSpace(nextLink);
        _loadingMoreMessage = _isLoadingMore ? "Loading more groups..." : "Loading groups...";
        RaiseFooterChanged();

        try
        {
            var page = await _groupSearchService.GetGroupsPageAsync(_graphSession, nextLink, 100);
            _groupsNextLink = page.NextLink;

            AppendDistinctById(_loadedGroups, page.Items, g => g.GroupId);
            ApplyGroupsFilter();
            StatusMessage = "Ready.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Group browse failed: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
            _isLoadingMore = false;
            _loadingMoreMessage = string.Empty;
            OnPropertyChanged(nameof(HasNextPageForSelectedType));
            OnPropertyChanged(nameof(CanLoadMore));
            LoadMoreCommand.NotifyCanExecuteChanged();
            RaiseFooterChanged();
        }
    }

    private async Task LoadDevicesPageAsync(string? nextLink)
    {
        IsLoading = true;
        _isLoadingMore = !string.IsNullOrWhiteSpace(nextLink);
        _loadingMoreMessage = _isLoadingMore ? "Loading more devices..." : "Loading devices...";
        RaiseFooterChanged();

        try
        {
            var page = await _deviceSearchService.GetDevicesPageAsync(_graphSession, nextLink, 100);
            _devicesNextLink = page.NextLink;

            AppendDistinctById(_loadedDevices, page.Items, d => d.Id);
            ApplyDevicesFilter();
            StatusMessage = "Ready.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Device browse failed: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
            _isLoadingMore = false;
            _loadingMoreMessage = string.Empty;
            OnPropertyChanged(nameof(HasNextPageForSelectedType));
            OnPropertyChanged(nameof(CanLoadMore));
            LoadMoreCommand.NotifyCanExecuteChanged();
            RaiseFooterChanged();
        }
    }

    private void ApplyFilterForSelectedType()
    {
        if (IsGroupsSearchSelected)
        {
            ApplyGroupsFilter();
            return;
        }

        if (IsDevicesSearchSelected)
        {
            ApplyDevicesFilter();
            return;
        }

        ApplyUsersFilter();
    }

    private void ApplyUsersFilter()
    {
        var query = SearchQuery?.Trim();
        IEnumerable<MicrosoftEntraUserInfo> items = _loadedUsers;

        if (!string.IsNullOrWhiteSpace(query))
        {
            items = items.Where(u =>
                (!string.IsNullOrWhiteSpace(u.DisplayName) && u.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(u.UserPrincipalName) && u.UserPrincipalName.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(u.Mail) && u.Mail.Contains(query, StringComparison.OrdinalIgnoreCase)));
        }

        ReplaceCollection(Users, items.OrderBy(u => u.DisplayName, StringComparer.OrdinalIgnoreCase));
    }

    private void ApplyGroupsFilter()
    {
        var query = SearchQuery?.Trim();
        IEnumerable<MicrosoftEntraGroupInfo> items = _loadedGroups;

        if (!string.IsNullOrWhiteSpace(query))
        {
            items = items.Where(g =>
                (!string.IsNullOrWhiteSpace(g.GroupName) && g.GroupName.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(g.GroupType) && g.GroupType.Contains(query, StringComparison.OrdinalIgnoreCase)));
        }

        ReplaceCollection(Groups, items.OrderBy(g => g.GroupName, StringComparer.OrdinalIgnoreCase));
    }

    private void ApplyDevicesFilter()
    {
        var query = SearchQuery?.Trim();
        IEnumerable<MicrosoftEntraDeviceInfo> items = _loadedDevices;

        if (!string.IsNullOrWhiteSpace(query))
        {
            items = items.Where(d =>
                (!string.IsNullOrWhiteSpace(d.DisplayName) && d.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(d.DeviceId) && d.DeviceId.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(d.OperatingSystem) && d.OperatingSystem.Contains(query, StringComparison.OrdinalIgnoreCase)));
        }

        ReplaceCollection(Devices, items.OrderBy(d => d.DisplayName, StringComparer.OrdinalIgnoreCase));
    }

    private void SaveFilterForSelectedType(string value)
    {
        if (IsGroupsSearchSelected)
        {
            _groupsFilterQuery = value;
            return;
        }

        if (IsDevicesSearchSelected)
        {
            _devicesFilterQuery = value;
            return;
        }

        _usersFilterQuery = value;
    }

    private string GetFilterForSelectedType()
    {
        if (IsGroupsSearchSelected)
            return _groupsFilterQuery;

        if (IsDevicesSearchSelected)
            return _devicesFilterQuery;

        return _usersFilterQuery;
    }

    private void RaiseFooterChanged()
    {
        OnPropertyChanged(nameof(ResultsFooterText));
        OnPropertyChanged(nameof(HasNextPageForSelectedType));
        OnPropertyChanged(nameof(CanLoadMore));
    }

    private static void AppendDistinctById<T>(List<T> target, IEnumerable<T> incoming, Func<T, string> idSelector)
    {
        var seen = new HashSet<string>(target
            .Select(idSelector)
            .Where(id => !string.IsNullOrWhiteSpace(id)), StringComparer.OrdinalIgnoreCase);

        foreach (var item in incoming)
        {
            var id = idSelector(item);
            if (string.IsNullOrWhiteSpace(id))
            {
                target.Add(item);
                continue;
            }

            if (seen.Add(id))
            {
                target.Add(item);
            }
        }
    }

    private static void ReplaceCollection<T>(ObservableCollection<T> target, IEnumerable<T> source)
    {
        target.Clear();
        foreach (var item in source)
        {
            target.Add(item);
        }
    }
}
