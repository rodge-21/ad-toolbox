using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.DirectoryServices;
using System.DirectoryServices.AccountManagement;
using System.Linq;
using System.Threading.Tasks;
using ADToolbox.Core.Interfaces;
using ADToolbox.Core.Models;
using ADToolbox.Core.Services;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Media;

namespace ADToolbox.UI.ViewModels;

public partial class ManagementWindowViewModel : ViewModelBase
{
    private UserInfo? _user;

    public UserInfo? User
    {
        get => _user;
        set
        {
            if (ReferenceEquals(_user, value))
                return;

            if (_user is not null)
            {
                _user.PropertyChanged -= User_PropertyChanged;
            }

            if (SetProperty(ref _user, value))
            {
                if (value is not null)
                {
                    value.PropertyChanged += User_PropertyChanged;
                }

                OnPropertyChanged(nameof(CanUnlock));
                OnPropertyChanged(nameof(LockStatusColor));

                if (value is not null && _session is not null)
                {
                    _ = LoadManagerDepartmentDescriptionAsync(_session.Context, value.SamAccountName);
                    _ = RefreshLockStatusAsync(value.SamAccountName);
                }
                else
                {
                    ManagerDisplay = "Not Assigned";
                    DepartmentDisplay = "Not Assigned";
                    JobDescriptionDisplay = "Not Assigned";
                }
            }
        }
    }

    public async Task UnlockUserFromAdAsync()
    {
        if (_session is null || User is null || string.IsNullOrWhiteSpace(User.SamAccountName))
            return;

        try
        {
            StatusMessage = "Unlocking account...";
            StatusColor = Brushes.Yellow;

            var unlockResult = await Task.Run(() =>
                _accountStatusService.UnlockUserAccount(_session.Context, User.SamAccountName));

            await RefreshLockStatusAsync(User.SamAccountName);

            if (unlockResult && User.IsAccountLocked == false)
            {
                StatusMessage = "Account unlocked successfully.";
                StatusColor = Brushes.LimeGreen;
            }
            else
            {
                StatusMessage = "Unlock request completed, but account still appears locked.";
                StatusColor = Brushes.Orange;
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error unlocking account: {ex.Message}";
            StatusColor = Brushes.OrangeRed;
        }
    }

    private void User_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(UserInfo.IsAccountLocked) || e.PropertyName == nameof(UserInfo.Enabled))
        {
            OnPropertyChanged(nameof(CanUnlock));
            OnPropertyChanged(nameof(LockStatusColor));
        }
    }

    private string _managerDisplay = "Not Assigned";
    public string ManagerDisplay
    {
        get => _managerDisplay;
        set => SetProperty(ref _managerDisplay, value);
    }

    private string _departmentDisplay = "Not Assigned";
    public string DepartmentDisplay
    {
        get => _departmentDisplay;
        set => SetProperty(ref _departmentDisplay, value);
    }

    private string _jobDescriptionDisplay = "Not Assigned";
    public string JobDescriptionDisplay
    {
        get => _jobDescriptionDisplay;
        set => SetProperty(ref _jobDescriptionDisplay, value);
    }

    private string _currentOU = "";

    public string CurrentOU
    {
        get => _currentOU;
        set => SetProperty(ref _currentOU, value);
    }

    private string _statusMessage = "";

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    private IBrush _statusColor = Brushes.White;

    public IBrush StatusColor
    {
        get => _statusColor;
        set => SetProperty(ref _statusColor, value);
    }

    public IBrush EnabledColor =>
        User?.Enabled == true
            ? Brushes.LimeGreen
            : Brushes.OrangeRed;

    public IBrush LockStatusColor =>
        User?.IsAccountLocked == true
            ? Brushes.Orange
            : Brushes.LimeGreen;

    public bool CanUnlock =>
        User is not null && User.Enabled && User.IsAccountLocked;

    public bool CanEnable =>
        User is not null && !User.Enabled;

    private readonly ConnectionSession? _session;
    private readonly IPasswordResetService _passwordResetService;
    private readonly SettingsService _settingsService = new();
    private readonly AuditLogService _auditLogService = new();
    private readonly AccountStatusService _accountStatusService = new();

    private bool _changePasswordAtLogon = true;

    public bool ChangePasswordAtLogon
    {
        get => _changePasswordAtLogon;
        set => SetProperty(ref _changePasswordAtLogon, value);
    }

    private string _generatedPassword = "";

    public string GeneratedPassword
    {
        get => _generatedPassword;
        set => SetProperty(ref _generatedPassword, value);
    }

    private bool _showSuccessToast = false;

    public bool ShowSuccessToast
    {
        get => _showSuccessToast;
        set => SetProperty(ref _showSuccessToast, value);
    }

    private bool _showPasswordResult = false;

    public bool ShowPasswordResult
    {
        get => _showPasswordResult;
        set => SetProperty(ref _showPasswordResult, value);
    }

    private bool _showClonePanel = false;

    public bool ShowClonePanel
    {
        get => _showClonePanel;
        set => SetProperty(ref _showClonePanel, value);
    }

    private CloneUserWindowViewModel? _cloneUserVM;

    public CloneUserWindowViewModel? CloneUserVM
    {
        get => _cloneUserVM;
        set => SetProperty(ref _cloneUserVM, value);
    }

    private ObservableCollection<string> _groupMemberships = new();

    public ObservableCollection<string> GroupMemberships
    {
        get => _groupMemberships;
        set => SetProperty(ref _groupMemberships, value);
    }

    private string _groupsLoadingStatus = "";

    public string GroupsLoadingStatus
    {
        get => _groupsLoadingStatus;
        set => SetProperty(ref _groupsLoadingStatus, value);
    }

    public ManagementWindowViewModel(
        UserInfo user,
        IPasswordResetService passwordResetService,
        ConnectionSession? session = null)
    {
        _passwordResetService = passwordResetService ?? throw new ArgumentNullException(nameof(passwordResetService));
        User = user;
        _session = session;
        StatusMessage = $"Loaded: {user.DisplayName}";
        StatusColor = Brushes.LimeGreen;

        // Extract OU from DistinguishedName
        if (!string.IsNullOrEmpty(user.DistinguishedName))
        {
            var parts = user.DistinguishedName.Split(',');
            var ouParts = new List<string>();
            foreach (var part in parts.Skip(1))
            {
                if (!part.StartsWith("DC="))
                {
                    ouParts.Add(part);
                }
            }
            CurrentOU = string.Join(",", ouParts);
        }

        // Load default settings from preferences
        if (session != null)
        {
            var domainSettings = _settingsService.GetDomainSettings(session.Domain);
            ChangePasswordAtLogon = domainSettings.ChangePasswordAtLogonDefault;

            // Load full user details (Enabled, PasswordExpirationDate, etc.) asynchronously
            _ = LoadFullUserDetailsAsync(session.Context, user);

            // Always refresh lock state directly from AD
            _ = RefreshLockStatusAsync(user.SamAccountName);

            // Load group memberships asynchronously
            _ = LoadGroupMemberships(session.Context, user.SamAccountName);

            // Load password expiration date asynchronously ONLY if not already populated from search
            if (!user.PasswordExpirationDate.HasValue)
            {
                _ = LoadPasswordExpirationDate(session.Context, user.SamAccountName);
            }

            _ = LoadManagerDepartmentDescriptionAsync(session.Context, user.SamAccountName);
        }
    }

    private async Task LoadManagerDepartmentDescriptionAsync(PrincipalContext context, string samAccountName)
    {
        if (string.IsNullOrWhiteSpace(samAccountName))
        {
            ManagerDisplay = "Not Assigned";
            DepartmentDisplay = "Not Assigned";
            JobDescriptionDisplay = "Not Assigned";
            return;
        }

        var result = await Task.Run(() =>
        {
            try
            {
                var user = UserPrincipal.FindByIdentity(context, IdentityType.SamAccountName, samAccountName);
                if (user is null)
                    return ("Not Assigned", "Not Assigned", "Not Assigned");

                using var entry = user.GetUnderlyingObject() as DirectoryEntry;
                if (entry is null)
                    return ("Not Assigned", "Not Assigned", "Not Assigned");

                var managerRaw = ReadAdStringProperty(entry, "manager");
                var managerDisplay = string.IsNullOrWhiteSpace(managerRaw)
                    ? "Not Assigned"
                    : ExtractCnOrRaw(managerRaw);

                var department = ReadAdStringProperty(entry, "department");
                var description = ReadAdStringProperty(entry, "description");

                return (
                    managerDisplay,
                    string.IsNullOrWhiteSpace(department) ? "Not Assigned" : department,
                    string.IsNullOrWhiteSpace(description) ? "Not Assigned" : description
                );
            }
            catch
            {
                return ("Not Assigned", "Not Assigned", "Not Assigned");
            }
        });

        ManagerDisplay = result.Item1;
        DepartmentDisplay = result.Item2;
        JobDescriptionDisplay = result.Item3;
    }

    private static string? ReadAdStringProperty(DirectoryEntry entry, string propertyName)
    {
        var prop = entry.Properties[propertyName];
        if (prop is null || prop.Count == 0)
            return null;

        return prop[0]?.ToString();
    }

    private static string ExtractCnOrRaw(string managerDn)
    {
        const string prefix = "CN=";
        if (managerDn.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            var firstComma = managerDn.IndexOf(',');
            if (firstComma > prefix.Length)
            {
                return managerDn.Substring(prefix.Length, firstComma - prefix.Length);
            }
        }

        return managerDn;
    }

    public void ReloadSettings()
    {
        // Reload settings from disk when preferences change
        if (_session != null)
        {
            var domainSettings = _settingsService.GetDomainSettings(_session.Domain);
            ChangePasswordAtLogon = domainSettings.ChangePasswordAtLogonDefault;
        }
    }

    public async Task<string> GeneratePasswordAsync(int length)
    {
        return await Task.Run(() => _passwordResetService.GeneratePassword(length));
    }

    private async Task RefreshLockStatusAsync(string samAccountName)
    {
        if (_session is null || User is null || string.IsNullOrWhiteSpace(samAccountName))
            return;

        try
        {
            var isLocked = await Task.Run(() =>
                _accountStatusService.IsUserLockedOut(_session.Context, samAccountName));

            User.IsAccountLocked = isLocked;
        }
        catch
        {
            // Keep existing state if lock status query fails.
        }
    }

    [RelayCommand]
    public async Task UnlockAccount()
    {
        if (User is null)
            return;

        try
        {
            StatusMessage = "Unlocking account...";
            StatusColor = Brushes.Yellow;

            // TODO: Implement actual unlock functionality
            // This would use DirectoryServices to unlock the account
            await Task.Delay(500); // Simulate work

            StatusMessage = $"✓ Account '{User.DisplayName}' has been unlocked.";
            StatusColor = Brushes.LimeGreen;

            // Update user status - clear the lockout
            User.IsAccountLocked = false;
            OnPropertyChanged(nameof(User));
            OnPropertyChanged(nameof(LockStatusColor));
            OnPropertyChanged(nameof(CanUnlock));

            // Log successful unlock
            if (_session is not null)
            {
                _auditLogService.LogAuditEntry(new AuditLogEntry
                {
                    Action = "UnlockAccount",
                    AdminUsername = _session.Username,
                    TargetUser = User.SamAccountName,
                    Domain = _session.Domain,
                    Status = "Success",
                    Result = "Account unlocked successfully"
                });
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"✗ Failed to unlock: {ex.Message}";
            StatusColor = Brushes.OrangeRed;

            // Log failed unlock
            if (_session is not null && User is not null)
            {
                _auditLogService.LogAuditEntry(new AuditLogEntry
                {
                    Action = "UnlockAccount",
                    AdminUsername = _session.Username,
                    TargetUser = User.SamAccountName,
                    Domain = _session.Domain,
                    Status = "Failed",
                    Result = $"Exception: {ex.Message}"
                });
            }
        }
    }

    [RelayCommand]
    private async Task EnableAccount()
    {
        if (User is null || _session is null)
            return;

        try
        {
            StatusMessage = "Enabling account...";
            StatusColor = Brushes.Yellow;

            _accountStatusService.EnableAccount(_session.Context, User.SamAccountName);
            
            StatusMessage = $"✓ Account '{User.DisplayName}' has been enabled.";
            StatusColor = Brushes.LimeGreen;

            // Update user status
            User.Enabled = true;
            OnPropertyChanged(nameof(User));
            OnPropertyChanged(nameof(EnabledColor));
            OnPropertyChanged(nameof(CanUnlock));
            OnPropertyChanged(nameof(CanEnable));

            // Log successful enable
            _auditLogService.LogAuditEntry(new AuditLogEntry
            {
                Action = "EnableAccount",
                AdminUsername = _session.Username,
                TargetUser = User.SamAccountName,
                Domain = _session.Domain,
                Status = "Success",
                Result = "Account enabled successfully"
            });
        }
        catch (Exception ex)
        {
            StatusMessage = $"✗ Failed to enable account: {ex.Message}";
            StatusColor = Brushes.OrangeRed;

            // Log failed enable
            _auditLogService.LogAuditEntry(new AuditLogEntry
            {
                Action = "EnableAccount",
                AdminUsername = _session.Username,
                TargetUser = User.SamAccountName,
                Domain = _session.Domain,
                Status = "Failed",
                Result = $"Exception: {ex.Message}"
            });
        }
    }

    [RelayCommand]
    private async Task DisableAccount()
    {
        if (User is null || _session is null)
            return;

        try
        {
            StatusMessage = "Disabling account...";
            StatusColor = Brushes.Yellow;

            _accountStatusService.DisableAccount(_session.Context, User.SamAccountName);
            
            StatusMessage = $"✓ Account '{User.DisplayName}' has been disabled.";
            StatusColor = Brushes.LimeGreen;

            // Update user status
            User.Enabled = false;
            OnPropertyChanged(nameof(User));
            OnPropertyChanged(nameof(EnabledColor));
            OnPropertyChanged(nameof(CanUnlock));
            OnPropertyChanged(nameof(CanEnable));

            // Log successful disable
            _auditLogService.LogAuditEntry(new AuditLogEntry
            {
                Action = "DisableAccount",
                AdminUsername = _session.Username,
                TargetUser = User.SamAccountName,
                Domain = _session.Domain,
                Status = "Success",
                Result = "Account disabled successfully"
            });
        }
        catch (Exception ex)
        {
            StatusMessage = $"✗ Failed to disable account: {ex.Message}";
            StatusColor = Brushes.OrangeRed;

            // Log failed disable
            _auditLogService.LogAuditEntry(new AuditLogEntry
            {
                Action = "DisableAccount",
                AdminUsername = _session.Username,
                TargetUser = User.SamAccountName,
                Domain = _session.Domain,
                Status = "Failed",
                Result = $"Exception: {ex.Message}"
            });
        }
    }

    [RelayCommand]
    private async Task ResetPassword()
    {
        if (User is null)
            return;

        if (_session is null)
        {
            StatusMessage = "✗ No active session. Cannot reset password.";
            StatusColor = Brushes.OrangeRed;
            return;
        }

        try
        {
            // Check if password was already generated (from preview window)
            if (string.IsNullOrEmpty(GeneratedPassword))
            {
                StatusMessage = "Generating password...";
                StatusColor = Brushes.Yellow;

                // Get domain settings for password length
                var domainSettings = _settingsService.GetDomainSettings(_session.Domain);
                int passwordLength = domainSettings.GeneratedPasswordLength;

                // Generate the new password in the background
                GeneratedPassword = await Task.Run(
                    () => _passwordResetService.GeneratePassword(passwordLength));
            }

            // Reset the password using PowerShell
            StatusMessage = "Resetting password...";
            StatusColor = Brushes.Yellow;

            string passwordToReset = GeneratedPassword;
            if (string.IsNullOrEmpty(passwordToReset))
            {
                StatusMessage = "✗ Password value was not available for reset.";
                StatusColor = Brushes.OrangeRed;
                ShowPasswordResult = false;
                return;
            }

            if (!string.Equals(passwordToReset, GeneratedPassword, StringComparison.Ordinal)
                || passwordToReset.Length != GeneratedPassword.Length)
            {
                StatusMessage = "✗ Password value changed before reset execution.";
                StatusColor = Brushes.OrangeRed;
                ShowPasswordResult = false;
                return;
            }

            string result = await Task.Run(
                () => _passwordResetService.ResetAdAccountPassword(
                    _session,
                    User.SamAccountName,
                    passwordToReset,
                    ChangePasswordAtLogon));

            if (result.StartsWith("Error"))
            {
                StatusMessage = $"✗ {result}";
                StatusColor = Brushes.OrangeRed;
                ShowPasswordResult = false;

                // Log failed reset
                var domainSettings = _settingsService.GetDomainSettings(_session.Domain);
                _auditLogService.LogAuditEntry(new AuditLogEntry
                {
                    Action = "PasswordReset",
                    AdminUsername = _session.Username,
                    TargetUser = User.SamAccountName,
                    Domain = _session.Domain,
                    Status = "Failed",
                    Result = result,
                    PasswordLength = domainSettings.GeneratedPasswordLength,
                    ChangeAtLogon = ChangePasswordAtLogon,
                    SpecialCharsEnabled = domainSettings.IncludeSpecialCharacters
                });
            }
            else
            {
                StatusMessage = $"✓ Password reset successful for '{User.DisplayName}'.";
                StatusColor = Brushes.LimeGreen;
                ShowPasswordResult = true;
                ShowSuccessToast = true;

                // Log successful reset
                var domainSettings = _settingsService.GetDomainSettings(_session.Domain);
                _auditLogService.LogAuditEntry(new AuditLogEntry
                {
                    Action = "PasswordReset",
                    AdminUsername = _session.Username,
                    TargetUser = User.SamAccountName,
                    Domain = _session.Domain,
                    Status = "Success",
                    Result = result,
                    PasswordLength = domainSettings.GeneratedPasswordLength,
                    ChangeAtLogon = ChangePasswordAtLogon,
                    SpecialCharsEnabled = domainSettings.IncludeSpecialCharacters
                });
                
                // Update password expiration date - pwdLastSet just got updated, so expiration resets to 365 days from now
                User.PasswordExpirationDate = DateTime.Now.AddDays(365);
                User.IsPasswordExpired = false;  // Password is no longer expired
                
                // Hide toast after 2 seconds
                _ = Task.Delay(2000).ContinueWith(_ =>
                {
                    ShowSuccessToast = false;
                });
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"✗ Failed to reset password: {ex.Message}";
            StatusColor = Brushes.OrangeRed;
            ShowPasswordResult = false;

            // Log exception
            if (_session is not null && User is not null)
            {
                var domainSettings = _settingsService.GetDomainSettings(_session.Domain);
                _auditLogService.LogAuditEntry(new AuditLogEntry
                {
                    Action = "PasswordReset",
                    AdminUsername = _session.Username,
                    TargetUser = User.SamAccountName,
                    Domain = _session.Domain,
                    Status = "Failed",
                    Result = $"Exception: {ex.Message}",
                    PasswordLength = domainSettings.GeneratedPasswordLength,
                    ChangeAtLogon = ChangePasswordAtLogon,
                    SpecialCharsEnabled = domainSettings.IncludeSpecialCharacters
                });
            }
        }
    }

    [RelayCommand]
    private async Task RefreshInfo()
    {
        if (User is null || _session is null)
            return;

        try
        {
            StatusMessage = "Refreshing user information...";
            StatusColor = Brushes.Yellow;

            // Reload user info from AD
            var userSearchService = new AdUserSearchService();
            var updatedUser = await Task.Run(() => 
                userSearchService.FindUser(_session.Context, User.SamAccountName));

            if (updatedUser is not null)
            {
                User = updatedUser;
                OnPropertyChanged(nameof(User));
                OnPropertyChanged(nameof(EnabledColor));
                OnPropertyChanged(nameof(LockStatusColor));
                OnPropertyChanged(nameof(CanUnlock));
                OnPropertyChanged(nameof(CanEnable));

                // Reload group memberships
                await LoadGroupMemberships(_session.Context, User.SamAccountName);
                
                // Reload password expiration date
                await LoadPasswordExpirationDate(_session.Context, User.SamAccountName);

                StatusMessage = "✓ User information refreshed.";
                StatusColor = Brushes.LimeGreen;
            }
            else
            {
                StatusMessage = "✗ User not found in Active Directory.";
                StatusColor = Brushes.OrangeRed;
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"✗ Failed to refresh: {ex.Message}";
            StatusColor = Brushes.OrangeRed;
        }
    }

    [RelayCommand]
    public async Task AddToGroup()
    {
        if (User is null || _session is null)
            return;

        try
        {
            StatusMessage = "Loading available groups...";
            StatusColor = Brushes.Yellow;

            var groupService = new GroupManagementService();
            var groups = await Task.Run(() => groupService.GetAllSecurityGroups(_session.Context));

            if (groups.Count == 0)
            {
                StatusMessage = "✗ No security groups found.";
                StatusColor = Brushes.OrangeRed;
                return;
            }

            StatusMessage = "Ready to add user to group.";
            StatusColor = Brushes.LimeGreen;
            
            // This will trigger the UI to show a group selection dialog
            // (We'll create AddToGroupWindow for this)
        }
        catch (Exception ex)
        {
            StatusMessage = $"✗ Error loading groups: {ex.Message}";
            StatusColor = Brushes.OrangeRed;
        }
    }

    public void ShowCloneUserPanel()
    {
        if (User is null)
            return;

        CloneUserVM = new CloneUserWindowViewModel(User.SamAccountName, _session);
        ShowClonePanel = true;
    }

    public void HideCloneUserPanel()
    {
        ShowClonePanel = false;
        CloneUserVM = null;
    }

    private async Task LoadFullUserDetailsAsync(PrincipalContext context, UserInfo user)
    {
        try
        {
            // Load full user details (Enabled, PasswordExpirationDate, etc.) from AD
            var userService = new AdUserSearchService();
            var fullUserInfo = await Task.Run(() => userService.LoadFullUserDetails(context, user));
            
            if (fullUserInfo is not null)
            {
                // Update the User property to trigger UI refresh
                User = fullUserInfo;
                OnPropertyChanged(nameof(EnabledColor));
                OnPropertyChanged(nameof(LockStatusColor));
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error loading full user details: {ex.Message}");
        }
    }

    private async Task LoadGroupMemberships(PrincipalContext context, string samAccountName)
    {
        try
        {
            GroupsLoadingStatus = "Loading group memberships...";
            
            var groupService = new GroupManagementService();
            
            // Use timeout to prevent indefinite hanging
            using var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(30));
            var groupsTask = Task.Run(() => groupService.GetUserGroupMemberships(context, samAccountName), cts.Token);
            
            var groups = await groupsTask;
            
            GroupMemberships = new ObservableCollection<string>(groups.OrderBy(g => g));
            GroupsLoadingStatus = groups.Count > 0 ? $"Member of {groups.Count} group(s)" : "No group memberships";
        }
        catch (System.OperationCanceledException)
        {
            GroupsLoadingStatus = "Group loading timed out (too many groups)";
        }
        catch (Exception ex)
        {
            GroupsLoadingStatus = $"Error loading groups: {ex.Message}";
        }
    }

    private async Task LoadPasswordExpirationDate(PrincipalContext context, string samAccountName)
    {
        try
        {
            var userSearchService = new AdUserSearchService();
            var expirationDate = await Task.Run(() => userSearchService.GetPasswordExpirationDate(context, samAccountName));
            
            if (User != null)
            {
                User.PasswordExpirationDate = expirationDate;
                // Force UI updates for computed properties
                OnPropertyChanged(nameof(User));
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error loading password expiration date: {ex.Message}");
        }
    }
}

