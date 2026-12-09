using System;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.DirectoryServices;
using System.Linq;
using System.Threading.Tasks;
using System.Text;
using System.DirectoryServices.AccountManagement;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Media;
using ADToolbox.Core.Models;
using ADToolbox.Core.Services;

namespace ADToolbox.UI.ViewModels;

public partial class GroupManagementWindowViewModel : ObservableObject
{
    private readonly ConnectionSession _session;
    private readonly AdUserSearchService _userSearchService;
    private readonly AccountStatusService _accountStatusService;

    private readonly List<GroupMemberListItem> _allMembers = [];

    [ObservableProperty]
    private GroupInfo group = null!;

    [ObservableProperty]
    private string statusMessage = "";

    [ObservableProperty]
    private IBrush statusColor = Brushes.Transparent;

    [ObservableProperty]
    private bool isLoading = false;

    private static readonly IBrush LoadingStatusBrush = new SolidColorBrush(Color.FromRgb(58, 133, 255));

    [ObservableProperty]
    private string? selectedMemberDn;

    [ObservableProperty]
    private string memberSearchQuery = string.Empty;

    public ObservableCollection<GroupMemberListItem> FilteredMembers { get; } = new();

    public ObservableCollection<GroupMemberListItem> SelectedMembers { get; } = new();

    public int TotalMemberCount => _allMembers.Count;

    public int FilteredMemberCount => FilteredMembers.Count;

    public bool IsFilterActive => !string.IsNullOrWhiteSpace(MemberSearchQuery);

    public string FilterStatusText => IsFilterActive
        ? $"Showing {FilteredMemberCount} of {TotalMemberCount} members"
        : $"{TotalMemberCount} members loaded.";

    public string SelectionCountText => SelectedMembers.Count == 0
        ? "No members selected"
        : $"{SelectedMembers.Count} selected";

    public string RemoveSelectedButtonText => SelectedMembers.Count > 0
        ? $"🗑️ Remove Selected ({SelectedMembers.Count})"
        : "🗑️ Remove Selected";

    public bool CanAddMembers => !IsLoading || TotalMemberCount > 0;

    public bool CanRemoveSelected => SelectedMembers.Count > 0;

    public ConnectionSession Session => _session;

    public GroupManagementWindowViewModel(
        GroupInfo group,
        ConnectionSession session)
    {
        _session = session;
        _userSearchService = new AdUserSearchService();
        _accountStatusService = new AccountStatusService();

        Group = group;

        _ = AutoLoadGroupDetails();
    }

    partial void OnMemberSearchQueryChanged(string value)
    {
        ApplyFilter();
    }

    partial void OnIsLoadingChanged(bool value)
    {
        OnPropertyChanged(nameof(CanAddMembers));
        OnPropertyChanged(nameof(CanRemoveSelected));
    }

    private async Task AutoLoadGroupDetails()
    {
        IsLoading = true;
        StatusMessage = "Loading group members...";
        StatusColor = LoadingStatusBrush;

        try
        {
            var fullGroup = await Task.Run(() =>
                _userSearchService.SearchGroup(_session.Context, Group.SamAccountName));

            if (fullGroup is null)
            {
                StatusMessage = "Group not found.";
                StatusColor = new SolidColorBrush(Color.FromRgb(244, 67, 54));
                return;
            }

            Group = fullGroup;
            await BuildMemberListAsync(fullGroup.Members);

            StatusMessage = IsFilterActive
                ? $"Showing {FilteredMemberCount} of {TotalMemberCount} members."
                : $"{TotalMemberCount} members loaded.";
            StatusColor = new SolidColorBrush(Color.FromRgb(76, 175, 80));
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error loading group: {ex.Message}";
            StatusColor = new SolidColorBrush(Color.FromRgb(244, 67, 54));
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task AddMembers()
    {
        await Task.CompletedTask;
    }

    [RelayCommand]
    public async Task RemoveMember()
    {
        var selected = SelectedMembers
            .Select(m => m.DistinguishedName)
            .Where(dn => !string.IsNullOrWhiteSpace(dn))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (selected.Count == 0)
        {
            StatusMessage = "Please select one or more members to remove.";
            StatusColor = new SolidColorBrush(Color.FromRgb(244, 67, 54));
            return;
        }

        IsLoading = true;
        StatusMessage = "Removing selected members...";

        var removed = new List<string>();
        var failed = new List<string>();

        try
        {
            await Task.Run(() =>
            {
                foreach (var dn in selected)
                {
                    try
                    {
                        _accountStatusService.RemoveMemberFromGroup(
                            _session.Context,
                            Group.SamAccountName,
                            dn);
                        removed.Add(dn);
                    }
                    catch
                    {
                        failed.Add(dn);
                    }
                }
            });

            foreach (var removedDn in removed)
            {
                Group.Members.Remove(removedDn);
                var toRemove = _allMembers.FirstOrDefault(m =>
                    string.Equals(m.DistinguishedName, removedDn, StringComparison.OrdinalIgnoreCase));
                if (toRemove is not null)
                {
                    _allMembers.Remove(toRemove);
                }
            }

            Group.MemberCount = Group.Members.Count;
            ApplyFilter();
            SetSelectedMembers([]);

            if (failed.Count == 0)
            {
                StatusMessage = $"Successfully removed {removed.Count} member(s).";
                StatusColor = new SolidColorBrush(Color.FromRgb(76, 175, 80));
            }
            else
            {
                StatusMessage = $"Removed {removed.Count} member(s). Failed: {failed.Count}.";
                StatusColor = new SolidColorBrush(Color.FromRgb(244, 67, 54));
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error removing members: {ex.Message}";
            StatusColor = new SolidColorBrush(Color.FromRgb(244, 67, 54));
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task Refresh()
    {
        StatusMessage = "Refreshing members...";
        StatusColor = LoadingStatusBrush;
        await AutoLoadGroupDetails();
    }

    public async Task<ObservableCollection<UserInfo>> GetAvailableUsersAsync(string query)
    {
        var users = await Task.Run(() =>
            _userSearchService.SearchUsersMultiple(_session.Context, query));

        return users == null
            ? new ObservableCollection<UserInfo>()
            : new ObservableCollection<UserInfo>(users);
    }

    public async Task AddMembersAsync(System.Collections.Generic.List<string> memberSams)
    {
        IsLoading = true;
        StatusMessage = "Loading group members...";
        StatusColor = LoadingStatusBrush;

        try
        {
            var addResult = await Task.Run(() =>
                _accountStatusService.AddMembersToGroup(
                    _session.Context,
                    Group.SamAccountName,
                    memberSams));

            var updatedGroup = await Task.Run(() =>
                _userSearchService.SearchGroup(_session.Context, Group.SamAccountName));

            if (updatedGroup != null)
            {
                Group = updatedGroup;
                await BuildMemberListAsync(updatedGroup.Members);
            }

            StatusMessage = BuildAddMembersStatusMessage(addResult);
            StatusColor = addResult.Failed.Count > 0
                ? new SolidColorBrush(Color.FromRgb(244, 67, 54))
                : new SolidColorBrush(Color.FromRgb(76, 175, 80));
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error adding members: {ex.Message}";
            StatusColor = new SolidColorBrush(Color.FromRgb(244, 67, 54));
        }
        finally
        {
            IsLoading = false;
        }
    }

    public void SetSelectedMembers(IReadOnlyList<GroupMemberListItem> members)
    {
        SelectedMembers.Clear();
        foreach (var member in members)
        {
            SelectedMembers.Add(member);
        }

        if (SelectedMembers.Count == 1)
        {
            SelectedMemberDn = SelectedMembers[0].DistinguishedName;
        }
        else
        {
            SelectedMemberDn = null;
        }

        OnPropertyChanged(nameof(SelectionCountText));
        OnPropertyChanged(nameof(RemoveSelectedButtonText));
        OnPropertyChanged(nameof(CanRemoveSelected));
    }

    public IReadOnlyList<GroupMemberListItem> GetSelectedMembersForConfirmation()
    {
        return SelectedMembers.ToList();
    }

    public UserInfo CreatePreloadedUser(GroupMemberListItem member)
    {
        return new UserInfo
        {
            DisplayName = string.IsNullOrWhiteSpace(member.DisplayName) ? ExtractCn(member.DistinguishedName) : member.DisplayName,
            SamAccountName = member.SamAccountName,
            UserPrincipalName = member.UserPrincipalName,
            DistinguishedName = member.DistinguishedName,
            Email = string.Empty,
            Enabled = false,
            IsAccountLocked = false,
            IsPasswordExpired = false
        };
    }

    public async Task<GroupMemberNavigationResult> ResolveMemberForNavigationAsync(
        GroupMemberListItem member,
        MicrosoftGraphSessionContext? graphSession)
    {
        if (member is null)
        {
            return new GroupMemberNavigationResult(null, "Member resolution failed: no member selected.", false);
        }

        var currentDomainResolved = await Task.Run(() => ResolveFromCurrentDomain(member));
        if (currentDomainResolved is not null)
        {
            return new GroupMemberNavigationResult(
                currentDomainResolved,
                $"Resolved from current domain ({_session.Domain}).",
                true);
        }

        var gcResolved = await Task.Run(() => ResolveFromGlobalCatalog(member));
        if (gcResolved is not null)
        {
            var sourceDomain = ExtractDomainFromDistinguishedName(gcResolved.DistinguishedName);
            var sourceText = string.IsNullOrWhiteSpace(sourceDomain) ? "Global Catalog" : $"Global Catalog ({sourceDomain})";
            return new GroupMemberNavigationResult(
                gcResolved,
                $"Resolved from {sourceText}.",
                true);
        }

        if (graphSession is not null && !graphSession.IsDisposed)
        {
            var entraResolved = await ResolveFromEntraAsync(member, graphSession);
            if (entraResolved is not null)
            {
                return new GroupMemberNavigationResult(
                    entraResolved,
                    "Resolved via active Microsoft Graph tenant session.",
                    false);
            }
        }

        var knownDomain = ExtractDomainFromDistinguishedName(member.DistinguishedName);
        var knownDomainText = string.IsNullOrWhiteSpace(knownDomain) ? "unknown" : knownDomain;

        return new GroupMemberNavigationResult(
            null,
            $"Member unresolved. Attempted current domain, Global Catalog, and {(graphSession is not null && !graphSession.IsDisposed ? "Microsoft Graph" : "Microsoft Graph (not active)")}. Source domain: {knownDomainText}.",
            false);
    }

    private async Task BuildMemberListAsync(IEnumerable<string> memberDns)
    {
        _allMembers.Clear();
        FilteredMembers.Clear();
        SetSelectedMembers([]);

        OnPropertyChanged(nameof(TotalMemberCount));
        OnPropertyChanged(nameof(FilteredMemberCount));
        OnPropertyChanged(nameof(FilterStatusText));
        OnPropertyChanged(nameof(CanAddMembers));
        OnPropertyChanged(nameof(CanRemoveSelected));

        var allDns = memberDns
            .Where(dn => !string.IsNullOrWhiteSpace(dn))
            .ToList();

        var total = allDns.Count;
        var loaded = 0;

        await Task.Run(async () =>
        {
            foreach (var dn in allDns)
            {
                var resolved = ResolveMember(dn);
                loaded++;

                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    _allMembers.Add(resolved);

                    if (MatchesFilter(resolved, MemberSearchQuery))
                    {
                        FilteredMembers.Add(resolved);
                    }

                    OnPropertyChanged(nameof(TotalMemberCount));
                    OnPropertyChanged(nameof(FilteredMemberCount));
                    OnPropertyChanged(nameof(FilterStatusText));
                    OnPropertyChanged(nameof(CanAddMembers));
                    OnPropertyChanged(nameof(CanRemoveSelected));

                    StatusMessage = loaded < total
                        ? $"Loading group members... ({loaded}/{total})"
                        : $"{loaded} loaded.";
                    StatusColor = LoadingStatusBrush;
                });
            }
        });

        if (loaded == 0)
        {
            StatusMessage = "0 loaded.";
        }
    }

    private static bool MatchesFilter(GroupMemberListItem member, string? rawQuery)
    {
        var query = rawQuery?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(query))
        {
            return true;
        }

        return member.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
            || member.SamAccountName.Contains(query, StringComparison.OrdinalIgnoreCase)
            || member.UserPrincipalName.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    private GroupMemberListItem ResolveMember(string distinguishedName)
    {
        var displayName = ExtractCn(distinguishedName);
        var samAccountName = string.Empty;
        var userPrincipalName = string.Empty;

        try
        {
            using var principal = Principal.FindByIdentity(
                _session.Context,
                IdentityType.DistinguishedName,
                distinguishedName);

            if (principal is UserPrincipal user)
            {
                displayName = string.IsNullOrWhiteSpace(user.DisplayName) ? displayName : user.DisplayName;
                samAccountName = user.SamAccountName ?? string.Empty;
                userPrincipalName = user.UserPrincipalName ?? string.Empty;
            }
            else if (principal is not null)
            {
                displayName = string.IsNullOrWhiteSpace(principal.DisplayName) ? displayName : principal.DisplayName;
                samAccountName = principal.SamAccountName ?? string.Empty;
            }
        }
        catch
        {
            // Best effort for display/filter metadata.
        }

        var sourceDomain = ExtractDomainFromDistinguishedName(distinguishedName);
        var isCrossDomain =
            !string.IsNullOrWhiteSpace(sourceDomain)
            && !string.Equals(sourceDomain, _session.Domain, StringComparison.OrdinalIgnoreCase);

        var isUnresolved = string.IsNullOrWhiteSpace(samAccountName) && string.IsNullOrWhiteSpace(userPrincipalName);

        var indicatorText = isUnresolved
            ? $"⚠ Unresolved member{(string.IsNullOrWhiteSpace(sourceDomain) ? string.Empty : $" • {sourceDomain}")}"
            : (isCrossDomain
                ? $"🌐 Cross-domain • {sourceDomain}"
                : string.Empty);

        return new GroupMemberListItem
        {
            DistinguishedName = distinguishedName,
            DisplayName = displayName,
            SamAccountName = samAccountName,
            UserPrincipalName = userPrincipalName,
            SourceDomain = sourceDomain,
            IsCrossDomain = isCrossDomain,
            IsUnresolved = isUnresolved,
            IndicatorText = indicatorText
        };
    }

    private UserInfo? ResolveFromCurrentDomain(GroupMemberListItem member)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(member.DistinguishedName))
            {
                using var principal = Principal.FindByIdentity(
                    _session.Context,
                    IdentityType.DistinguishedName,
                    member.DistinguishedName);

                if (principal is UserPrincipal userByDn)
                {
                    return MapUserPrincipalToUserInfo(userByDn);
                }
            }

            if (!string.IsNullOrWhiteSpace(member.SamAccountName))
            {
                var bySam = _userSearchService.SearchUser(_session.Context, member.SamAccountName, SearchProperty.SamAccountName);
                if (bySam is not null)
                {
                    return bySam;
                }
            }

            if (!string.IsNullOrWhiteSpace(member.UserPrincipalName))
            {
                var byAny = _userSearchService.SearchUser(_session.Context, member.UserPrincipalName, SearchProperty.Any);
                if (byAny is not null)
                {
                    return byAny;
                }
            }
        }
        catch
        {
            // best effort
        }

        return null;
    }

    private UserInfo? ResolveFromGlobalCatalog(GroupMemberListItem member)
    {
        try
        {
            using var gcRoot = new DirectoryEntry("GC://", _session.Username, _session.GetPassword());
            using var searcher = new DirectorySearcher(gcRoot)
            {
                SearchScope = SearchScope.Subtree,
                SizeLimit = 1,
                PageSize = 1,
                Filter = BuildGlobalCatalogFilter(member)
            };

            searcher.PropertiesToLoad.Add("displayName");
            searcher.PropertiesToLoad.Add("sAMAccountName");
            searcher.PropertiesToLoad.Add("userPrincipalName");
            searcher.PropertiesToLoad.Add("distinguishedName");
            searcher.PropertiesToLoad.Add("mail");

            var result = searcher.FindOne();
            if (result is null)
            {
                return null;
            }

            return new UserInfo
            {
                DisplayName = ReadProperty(result, "displayName") ?? member.DisplayName,
                SamAccountName = ReadProperty(result, "sAMAccountName") ?? member.SamAccountName,
                UserPrincipalName = ReadProperty(result, "userPrincipalName") ?? member.UserPrincipalName,
                DistinguishedName = ReadProperty(result, "distinguishedName") ?? member.DistinguishedName,
                Email = ReadProperty(result, "mail") ?? string.Empty,
                Enabled = true,
                IsAccountLocked = false,
                IsPasswordExpired = false
            };
        }
        catch
        {
            return null;
        }
    }

    private async Task<UserInfo?> ResolveFromEntraAsync(
        GroupMemberListItem member,
        MicrosoftGraphSessionContext graphSession)
    {
        var query = !string.IsNullOrWhiteSpace(member.UserPrincipalName)
            ? member.UserPrincipalName
            : (!string.IsNullOrWhiteSpace(member.SamAccountName) ? member.SamAccountName : member.DisplayName);

        if (string.IsNullOrWhiteSpace(query))
        {
            return null;
        }

        try
        {
            var searchService = new MicrosoftEntraUserSearchService();
            var results = await searchService.SearchUsersAsync(graphSession, query);
            var hit = results.FirstOrDefault(u =>
                (!string.IsNullOrWhiteSpace(member.UserPrincipalName) && string.Equals(u.UserPrincipalName, member.UserPrincipalName, StringComparison.OrdinalIgnoreCase))
                || (!string.IsNullOrWhiteSpace(member.SamAccountName) && string.Equals(u.UserPrincipalName?.Split('@').FirstOrDefault(), member.SamAccountName, StringComparison.OrdinalIgnoreCase))
                || string.Equals(u.DisplayName, member.DisplayName, StringComparison.OrdinalIgnoreCase));

            if (hit is null)
            {
                return null;
            }

            return new UserInfo
            {
                DisplayName = hit.DisplayName,
                SamAccountName = hit.UserPrincipalName?.Split('@').FirstOrDefault() ?? member.SamAccountName,
                UserPrincipalName = hit.UserPrincipalName,
                DistinguishedName = member.DistinguishedName,
                Email = hit.Mail,
                Enabled = hit.AccountEnabled ?? false,
                IsAccountLocked = false,
                IsPasswordExpired = false
            };
        }
        catch
        {
            return null;
        }
    }

    private static UserInfo MapUserPrincipalToUserInfo(UserPrincipal user)
    {
        return new UserInfo
        {
            DisplayName = user.DisplayName ?? string.Empty,
            SamAccountName = user.SamAccountName ?? string.Empty,
            UserPrincipalName = user.UserPrincipalName ?? string.Empty,
            DistinguishedName = user.DistinguishedName ?? string.Empty,
            Email = user.EmailAddress ?? string.Empty,
            Enabled = user.Enabled ?? false,
            IsAccountLocked = user.AccountLockoutTime.HasValue && user.AccountLockoutTime.Value > DateTime.Now,
            IsPasswordExpired = false
        };
    }

    private static string BuildGlobalCatalogFilter(GroupMemberListItem member)
    {
        var clauses = new List<string>();

        if (!string.IsNullOrWhiteSpace(member.DistinguishedName))
        {
            clauses.Add($"(distinguishedName={EscapeLdapFilter(member.DistinguishedName)})");
        }

        if (!string.IsNullOrWhiteSpace(member.SamAccountName))
        {
            clauses.Add($"(sAMAccountName={EscapeLdapFilter(member.SamAccountName)})");
        }

        if (!string.IsNullOrWhiteSpace(member.UserPrincipalName))
        {
            clauses.Add($"(userPrincipalName={EscapeLdapFilter(member.UserPrincipalName)})");
        }

        if (clauses.Count == 0)
        {
            return "(&(objectCategory=person)(objectClass=user)(cn=__never_match__))";
        }

        return $"(&(objectCategory=person)(objectClass=user)(|{string.Join(string.Empty, clauses)}))";
    }

    private static string EscapeLdapFilter(string value)
    {
        return value
            .Replace("\\", "\\5c", StringComparison.Ordinal)
            .Replace("*", "\\2a", StringComparison.Ordinal)
            .Replace("(", "\\28", StringComparison.Ordinal)
            .Replace(")", "\\29", StringComparison.Ordinal)
            .Replace("\0", "\\00", StringComparison.Ordinal);
    }

    private static string? ReadProperty(SearchResult result, string propertyName)
    {
        if (!result.Properties.Contains(propertyName) || result.Properties[propertyName].Count == 0)
        {
            return null;
        }

        return result.Properties[propertyName][0]?.ToString();
    }

    private static string ExtractDomainFromDistinguishedName(string distinguishedName)
    {
        if (string.IsNullOrWhiteSpace(distinguishedName))
        {
            return string.Empty;
        }

        var parts = distinguishedName.Split(',');
        var domainParts = parts
            .Select(p => p.Trim())
            .Where(p => p.StartsWith("DC=", StringComparison.OrdinalIgnoreCase))
            .Select(p => p[3..])
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .ToList();

        return domainParts.Count == 0 ? string.Empty : string.Join('.', domainParts);
    }

    private void ApplyFilter()
    {
        var query = MemberSearchQuery?.Trim() ?? string.Empty;

        IEnumerable<GroupMemberListItem> items = _allMembers.Where(m => MatchesFilter(m, query));

        var filtered = items.ToList();

        FilteredMembers.Clear();
        foreach (var member in filtered)
        {
            FilteredMembers.Add(member);
        }

        OnPropertyChanged(nameof(TotalMemberCount));
        OnPropertyChanged(nameof(FilteredMemberCount));
        OnPropertyChanged(nameof(IsFilterActive));
        OnPropertyChanged(nameof(FilterStatusText));
        OnPropertyChanged(nameof(CanAddMembers));
        OnPropertyChanged(nameof(CanRemoveSelected));

        StatusMessage = IsLoading
            ? StatusMessage
            : (IsFilterActive
                ? $"Showing {FilteredMemberCount} of {TotalMemberCount} members."
                : $"{TotalMemberCount} members loaded.");
    }

    private static string ExtractCn(string distinguishedName)
    {
        if (string.IsNullOrWhiteSpace(distinguishedName))
        {
            return string.Empty;
        }

        const string cnPrefix = "CN=";
        var firstPart = distinguishedName.Split(',')[0].Trim();
        return firstPart.StartsWith(cnPrefix, StringComparison.OrdinalIgnoreCase)
            ? firstPart[cnPrefix.Length..]
            : firstPart;
    }

    private static string BuildAddMembersStatusMessage(GroupMembershipAddResult result)
    {
        var sb = new StringBuilder();

        sb.AppendLine($"Added: {result.Added.Count}");
        if (result.Added.Count > 0)
        {
            foreach (var sam in result.Added)
            {
                sb.AppendLine($"- {sam}");
            }
        }

        sb.AppendLine();

        sb.AppendLine($"Already Members: {result.AlreadyMembers.Count}");
        if (result.AlreadyMembers.Count > 0)
        {
            foreach (var sam in result.AlreadyMembers)
            {
                sb.AppendLine($"- {sam}");
            }
        }

        sb.AppendLine();

        sb.AppendLine($"Failed: {result.Failed.Count}");
        if (result.Failed.Count > 0)
        {
            foreach (var sam in result.Failed)
            {
                sb.AppendLine($"- {sam}");
            }
        }

        return sb.ToString().TrimEnd();
    }
}

public sealed class GroupMemberListItem
{
    public string DistinguishedName { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string SamAccountName { get; init; } = string.Empty;
    public string UserPrincipalName { get; init; } = string.Empty;
    public string SourceDomain { get; init; } = string.Empty;
    public bool IsCrossDomain { get; init; }
    public bool IsUnresolved { get; init; }
    public string IndicatorText { get; init; } = string.Empty;
    public bool HasIndicator => !string.IsNullOrWhiteSpace(IndicatorText);

    public string SecondaryText
    {
        get
        {
            var sam = string.IsNullOrWhiteSpace(SamAccountName) ? "sam: n/a" : $"sam: {SamAccountName}";
            var upn = string.IsNullOrWhiteSpace(UserPrincipalName) ? "UPN: n/a" : $"UPN: {UserPrincipalName}";
            return $"{sam}   •   {upn}";
        }
    }
}

public sealed record GroupMemberNavigationResult(UserInfo? User, string StatusMessage, bool IsAdResolved);
