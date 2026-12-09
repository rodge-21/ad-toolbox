using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using ADToolbox.Core.Models;
using ADToolbox.Core.Services;
using ADToolbox.UI.Models;
using CommunityToolkit.Mvvm.Input;

namespace ADToolbox.UI.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    private string _searchStatus = "";

    public string SearchStatus
    {
        get => _searchStatus;
        set => SetProperty(ref _searchStatus, value);
    }

    private readonly AdUserSearchService _userSearchService = new();
    private readonly ConnectionStorageService _storage = new();
    private readonly MicrosoftTenantProfileStorageService _microsoftTenantStorage = new();

    private List<string> _savedDisplayOrderKeys = [];

    [RelayCommand]
    private async Task SearchUser()
    {
        if (CurrentSession is null)
            return;

        FoundUser = null;
        SearchStatus = "Searching...";

        try
        {
            string username = SearchUsername.Trim();

            FoundUser = await Task.Run(() =>
                _userSearchService.FindUser(CurrentSession.Context, username));

            SearchStatus = FoundUser is null
                ? "User not found."
                : "User found.";
        }
        catch (Exception ex)
        {
            FoundUser = null;
            SearchStatus = $"Search failed: {ex.Message}";
            System.Diagnostics.Debug.WriteLine(ex.ToString());
        }
    }

    public async Task UpdateSelectedConnectionAsync(string connectionName, string domainName)
    {
        if (SelectedConnection?.ActiveDirectoryProfile is null)
            return;

        int index = Connections.IndexOf(SelectedConnection.ActiveDirectoryProfile);
        if (index < 0)
            return;

        var updatedConnection = new ConnectionProfile
        {
            Name = connectionName.Trim(),
            Domain = domainName.Trim()
        };

        Connections[index] = updatedConnection;

        BuildConnectionItems();
        SelectedConnection = ConnectionItems.FirstOrDefault(i => i.ActiveDirectoryProfile == updatedConnection);

        await SaveConnections();
    }

    [RelayCommand]
    private void Connect()
    {
    }

    [RelayCommand]
    private void QuickConnect(ConnectionProfile? connection)
    {
        if (connection is null)
            return;

        SelectedConnection = ConnectionItems.FirstOrDefault(i => i.ActiveDirectoryProfile == connection);
        Connect();
    }

    [RelayCommand]
    private async Task MoveSelectedConnectionUp()
    {
        if (!CanMoveUp || SelectedConnection is null)
            return;

        var currentIndex = ConnectionItems.IndexOf(SelectedConnection);
        if (currentIndex <= 0)
            return;

        ConnectionItems.Move(currentIndex, currentIndex - 1);
        SelectedConnection = ConnectionItems[currentIndex - 1];

        SyncCollectionsFromConnectionItems();
        _savedDisplayOrderKeys = ConnectionItems.Select(i => i.OrderKey).ToList();

        await SaveConnections();
    }

    [RelayCommand]
    private async Task MoveSelectedConnectionDown()
    {
        if (!CanMoveDown || SelectedConnection is null)
            return;

        var currentIndex = ConnectionItems.IndexOf(SelectedConnection);
        if (currentIndex < 0 || currentIndex >= ConnectionItems.Count - 1)
            return;

        ConnectionItems.Move(currentIndex, currentIndex + 1);
        SelectedConnection = ConnectionItems[currentIndex + 1];

        SyncCollectionsFromConnectionItems();
        _savedDisplayOrderKeys = ConnectionItems.Select(i => i.OrderKey).ToList();

        await SaveConnections();
    }

    private async Task LoadConnections()
    {
        var profiles = await _storage.LoadAsync();
        var tenantProfiles = await _microsoftTenantStorage.LoadAsync();

        if (tenantProfiles.Count == 0)
        {
            var legacyTenants = await _storage.LoadLegacyMicrosoftTenantProfilesAsync();
            if (legacyTenants.Count > 0)
            {
                await _microsoftTenantStorage.SaveAsync(legacyTenants);
                await _storage.RemoveLegacyMicrosoftTenantProfilesAsync();
                tenantProfiles = legacyTenants;
            }
        }

        _savedDisplayOrderKeys = await _storage.LoadDisplayOrderAsync();

        Connections.Clear();
        MicrosoftTenantProfiles.Clear();

        foreach (var profile in profiles)
        {
            Connections.Add(profile);
        }

        foreach (var profile in tenantProfiles)
        {
            MicrosoftTenantProfiles.Add(profile);
        }

        BuildConnectionItems();
    }

    public async Task SaveConnections()
    {
        BuildConnectionItems();
        _savedDisplayOrderKeys = ConnectionItems.Select(i => i.OrderKey).ToList();

        SyncCollectionsFromConnectionItems();

        await _storage.SaveAsync(Connections.ToList());
        await _storage.SaveDisplayOrderAsync(_savedDisplayOrderKeys);
        await _microsoftTenantStorage.SaveAsync(MicrosoftTenantProfiles.ToList());

        BuildConnectionItems();
    }

    [RelayCommand]
    private async Task DeleteConnection()
    {
        if (SelectedConnection is null)
            return;

        if (SelectedConnection.ActiveDirectoryProfile is not null)
        {
            Connections.Remove(SelectedConnection.ActiveDirectoryProfile);
        }
        else if (SelectedConnection.MicrosoftTenantProfile is not null)
        {
            MicrosoftTenantProfiles.Remove(SelectedConnection.MicrosoftTenantProfile);
        }

        SelectedConnection = null;
        await SaveConnections();
    }

    public bool CanDeleteConnection => SelectedConnection is not null;

    public bool CanMoveUp =>
        SelectedConnection is not null &&
        ConnectionItems.IndexOf(SelectedConnection) > 0;

    public bool CanMoveDown =>
        SelectedConnection is not null &&
        ConnectionItems.IndexOf(SelectedConnection) >= 0 &&
        ConnectionItems.IndexOf(SelectedConnection) < ConnectionItems.Count - 1;

    private ConnectionListItem? _selectedConnection;

    public ConnectionListItem? SelectedConnection
    {
        get => _selectedConnection;
        set
        {
            if (SetProperty(ref _selectedConnection, value))
            {
                OnPropertyChanged(nameof(CanDeleteConnection));
                OnPropertyChanged(nameof(CanConnect));
                OnPropertyChanged(nameof(CanMoveUp));
                OnPropertyChanged(nameof(CanMoveDown));
            }
        }
    }

    public bool CanConnect => SelectedConnection is not null;

    public bool CanAddConnection =>
        !string.IsNullOrWhiteSpace(NewConnectionName) &&
        !string.IsNullOrWhiteSpace(NewConnectionDomain);

    [RelayCommand]
    private async Task AddConnection()
    {
        if (string.IsNullOrWhiteSpace(NewConnectionName))
            return;

        if (string.IsNullOrWhiteSpace(NewConnectionDomain))
            return;

        Connections.Add(new ConnectionProfile
        {
            Name = NewConnectionName,
            Domain = NewConnectionDomain
        });

        await SaveConnections();

        NewConnectionName = "";
        NewConnectionDomain = "";
    }

    public ObservableCollection<ConnectionProfile> Connections { get; } = new();

    public ObservableCollection<MicrosoftTenantProfile> MicrosoftTenantProfiles { get; } = new();

    public ObservableCollection<ConnectionListItem> ConnectionItems { get; } = new();

    private string _newConnectionName = "";

    public string NewConnectionName
    {
        get => _newConnectionName;
        set
        {
            if (SetProperty(ref _newConnectionName, value))
            {
                OnPropertyChanged(nameof(CanAddConnection));
            }
        }
    }

    private string _searchUsername = "";

    public string SearchUsername
    {
        get => _searchUsername;
        set
        {
            if (SetProperty(ref _searchUsername, value))
            {
                OnPropertyChanged(nameof(CanSearchUser));
            }
        }
    }

    public bool CanSearchUser =>
        IsConnected &&
        !string.IsNullOrWhiteSpace(SearchUsername);

    private UserInfo? _foundUser;

    public UserInfo? FoundUser
    {
        get => _foundUser;
        set
        {
            if (SetProperty(ref _foundUser, value))
            {
                OnPropertyChanged(nameof(FoundDisplayName));
                OnPropertyChanged(nameof(FoundSamAccountName));
                OnPropertyChanged(nameof(FoundUpn));
                OnPropertyChanged(nameof(FoundEnabled));
            }
        }
    }

    public string FoundDisplayName => FoundUser?.DisplayName ?? "";

    public string FoundSamAccountName => FoundUser?.SamAccountName ?? "";

    public string FoundUpn => FoundUser?.UserPrincipalName ?? "";

    public string FoundEnabled =>
        FoundUser is null
            ? ""
            : FoundUser.Enabled.ToString();

    private string _newConnectionDomain = "";

    public string NewConnectionDomain
    {
        get => _newConnectionDomain;
        set
        {
            if (SetProperty(ref _newConnectionDomain, value))
            {
                OnPropertyChanged(nameof(CanAddConnection));
            }
        }
    }

    private ConnectionSession? _currentSession;

    public ConnectionSession? CurrentSession
    {
        get => _currentSession;
        private set
        {
            if (SetProperty(ref _currentSession, value))
            {
                OnPropertyChanged(nameof(IsConnected));
                OnPropertyChanged(nameof(ConnectionStatus));
                OnPropertyChanged(nameof(ConnectedDomain));
                OnPropertyChanged(nameof(ConnectedUsername));
            }
        }
    }

    public bool IsConnected => CurrentSession?.IsConnected == true;

    public string ConnectionStatus =>
        IsConnected
            ? "Connected"
            : "Not connected";

    public string ConnectedDomain => CurrentSession?.Domain ?? "None";

    public string ConnectedUsername => CurrentSession?.Username ?? "None";

    public void SetCurrentSession(ConnectionSession session)
    {
        CurrentSession = session;
    }

    public MainWindowViewModel()
    {
        _ = LoadConnections();
    }

    public ConnectionProfile? SelectedAdConnection => SelectedConnection?.ActiveDirectoryProfile;

    public MicrosoftTenantProfile? SelectedMicrosoftTenantProfile => SelectedConnection?.MicrosoftTenantProfile;

    private void BuildConnectionItems()
    {
        var selectedKey = SelectedConnection?.OrderKey;

        var allItems = new List<ConnectionListItem>();
        allItems.AddRange(Connections.Select(ConnectionListItem.FromAd));
        allItems.AddRange(MicrosoftTenantProfiles.Select(ConnectionListItem.FromMicrosoftTenant));

        var orderedItems = ApplySavedDisplayOrder(allItems, _savedDisplayOrderKeys);

        ConnectionItems.Clear();
        foreach (var item in orderedItems)
        {
            ConnectionItems.Add(item);
        }

        if (!string.IsNullOrWhiteSpace(selectedKey))
        {
            SelectedConnection = ConnectionItems.FirstOrDefault(i =>
                string.Equals(i.OrderKey, selectedKey, StringComparison.Ordinal));
        }

        OnPropertyChanged(nameof(CanConnect));
        OnPropertyChanged(nameof(CanDeleteConnection));
        OnPropertyChanged(nameof(CanMoveUp));
        OnPropertyChanged(nameof(CanMoveDown));
    }

    private static List<ConnectionListItem> ApplySavedDisplayOrder(List<ConnectionListItem> items, List<string> savedKeys)
    {
        if (savedKeys.Count == 0)
            return items;

        var remaining = new List<ConnectionListItem>(items);
        var ordered = new List<ConnectionListItem>();

        foreach (var key in savedKeys)
        {
            var index = remaining.FindIndex(i => string.Equals(i.OrderKey, key, StringComparison.Ordinal));
            if (index < 0)
                continue;

            ordered.Add(remaining[index]);
            remaining.RemoveAt(index);
        }

        ordered.AddRange(remaining);
        return ordered;
    }

    private void SyncCollectionsFromConnectionItems()
    {
        var orderedAd = ConnectionItems
            .Where(i => i.ActiveDirectoryProfile is not null)
            .Select(i => i.ActiveDirectoryProfile!)
            .ToList();

        var orderedTenants = ConnectionItems
            .Where(i => i.MicrosoftTenantProfile is not null)
            .Select(i => i.MicrosoftTenantProfile!)
            .ToList();

        Connections.Clear();
        foreach (var ad in orderedAd)
        {
            Connections.Add(ad);
        }

        MicrosoftTenantProfiles.Clear();
        foreach (var tenant in orderedTenants)
        {
            MicrosoftTenantProfiles.Add(tenant);
        }
    }

    public void SelectFirstMicrosoftTenant(string tenantId)
    {
        SelectedConnection = ConnectionItems.FirstOrDefault(i =>
            i.MicrosoftTenantProfile is not null &&
            string.Equals(i.MicrosoftTenantProfile.TenantId, tenantId, StringComparison.OrdinalIgnoreCase));
    }
}