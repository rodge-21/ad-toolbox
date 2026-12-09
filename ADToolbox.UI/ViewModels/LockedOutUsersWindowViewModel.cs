using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ADToolbox.Core.Models;
using ADToolbox.Core.Services;

namespace ADToolbox.UI.ViewModels;

public partial class LockedOutUsersWindowViewModel : ViewModelBase
{
    private readonly ConnectionSession _session;
    private readonly AccountStatusService _accountStatusService = new();

    [ObservableProperty]
    private ObservableCollection<LockedOutUserInfo> lockedUsers = new();

    [ObservableProperty]
    private LockedOutUserInfo? selectedLockedUser;

    [ObservableProperty]
    private ObservableCollection<LockedOutUserInfo> selectedLockedUsers = new();

    [ObservableProperty]
    private bool isLoading;

    [ObservableProperty]
    private string statusMessage = "Ready.";

    [ObservableProperty]
    private IBrush statusColor = Brushes.Transparent;

    public string LockedUsersCountText => $"Locked users: {LockedUsers.Count}";

    public bool CanUnlockSelected => SelectedLockedUsers.Count > 0 && !IsLoading;

    public bool CanUnlockAny => LockedUsers.Count > 0 && !IsLoading;

    public LockedOutUsersWindowViewModel(ConnectionSession session)
    {
        _session = session;
        LockedUsers.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(LockedUsersCountText));
            OnPropertyChanged(nameof(CanUnlockAny));
        };

        _ = RefreshLockedUsers();

        SelectedLockedUsers.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(CanUnlockSelected));
            OnPropertyChanged(nameof(SelectedCountText));
        };
    }

    partial void OnSelectedLockedUserChanged(LockedOutUserInfo? value)
    {
        OnPropertyChanged(nameof(CanUnlockSelected));
    }

    public string SelectedCountText => SelectedLockedUsers.Count == 0
        ? "No accounts selected"
        : $"Selected: {SelectedLockedUsers.Count}";

    public void SetSelectedUsers(IEnumerable<LockedOutUserInfo> selectedUsers)
    {
        SelectedLockedUsers = new ObservableCollection<LockedOutUserInfo>(selectedUsers);
        OnPropertyChanged(nameof(CanUnlockSelected));
        OnPropertyChanged(nameof(SelectedCountText));
    }

    [RelayCommand]
    public async Task RefreshLockedUsers()
    {
        IsLoading = true;
        try
        {
            var users = await Task.Run(() => _accountStatusService.GetLockedOutUsers(_session));
            LockedUsers = new ObservableCollection<LockedOutUserInfo>(users);
            StatusMessage = users.Count == 0
                ? "No locked accounts found."
                : $"Found {users.Count} locked account(s).";
            StatusColor = new SolidColorBrush(Color.FromRgb(76, 175, 80));
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to load locked users: {ex.Message}";
            StatusColor = new SolidColorBrush(Color.FromRgb(244, 67, 54));
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(CanUnlockSelected));
            OnPropertyChanged(nameof(CanUnlockAny));
            OnPropertyChanged(nameof(LockedUsersCountText));
        }
    }

    public async Task<bool> UnlockSelectedAsync()
    {
        if (SelectedLockedUsers.Count == 0)
            return false;

        IsLoading = true;
        try
        {
            var selected = SelectedLockedUsers.ToList();
            var unlockedCount = 0;
            var failedUsers = new List<string>();

            foreach (var target in selected)
            {
                try
                {
                    bool unlocked = await Task.Run(() =>
                        _accountStatusService.UnlockUserAccount(_session.Context, target.SamAccountName));

                    if (unlocked)
                        unlockedCount++;
                    else
                        failedUsers.Add(target.SamAccountName);
                }
                catch
                {
                    failedUsers.Add(target.SamAccountName);
                }
            }

            if (failedUsers.Count == 0)
            {
                StatusMessage = $"Unlocked {unlockedCount} selected account(s).";
                StatusColor = new SolidColorBrush(Color.FromRgb(76, 175, 80));
            }
            else
            {
                StatusMessage = $"Unlocked {unlockedCount} selected account(s). Failed: {string.Join(", ", failedUsers)}";
                StatusColor = new SolidColorBrush(Color.FromRgb(255, 152, 0));
            }

            await RefreshLockedUsers();
            return failedUsers.Count == 0;
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to unlock selected accounts: {ex.Message}";
            StatusColor = new SolidColorBrush(Color.FromRgb(244, 67, 54));
            return false;
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(CanUnlockSelected));
            OnPropertyChanged(nameof(CanUnlockAny));
        }
    }
}
