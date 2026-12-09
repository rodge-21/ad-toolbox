using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.DirectoryServices.AccountManagement;
using System.Linq;
using System.Threading.Tasks;
using ADToolbox.Core.Models;
using ADToolbox.Core.Services;
using CommunityToolkit.Mvvm.Input;

namespace ADToolbox.UI.ViewModels;

public partial class CloneUserWindowViewModel : ViewModelBase
{
    private readonly CloneUserService _cloneUserService = new();
    private ConnectionSession? _session;

    private string _sourceUsername = "";
    public string SourceUsername
    {
        get => _sourceUsername;
        set => SetProperty(ref _sourceUsername, value);
    }

    private string _targetSamAccountName = "";
    public string TargetSamAccountName
    {
        get => _targetSamAccountName;
        set => SetProperty(ref _targetSamAccountName, value);
    }

    private string _targetDisplayName = "";
    public string TargetDisplayName
    {
        get => _targetDisplayName;
        set => SetProperty(ref _targetDisplayName, value);
    }

    private string _targetUserPrincipalName = "";
    public string TargetUserPrincipalName
    {
        get => _targetUserPrincipalName;
        set => SetProperty(ref _targetUserPrincipalName, value);
    }

    private string _targetEmail = "";
    public string TargetEmail
    {
        get => _targetEmail;
        set => SetProperty(ref _targetEmail, value);
    }

    private string _targetFirstName = "";
    public string TargetFirstName
    {
        get => _targetFirstName;
        set => SetProperty(ref _targetFirstName, value);
    }

    private string _targetLastName = "";
    public string TargetLastName
    {
        get => _targetLastName;
        set => SetProperty(ref _targetLastName, value);
    }

    private string _psCommandOutput = "";
    public string PSCommandOutput
    {
        get => _psCommandOutput;
        set => SetProperty(ref _psCommandOutput, value);
    }

    private bool _isExecuting = false;
    public bool IsExecuting
    {
        get => _isExecuting;
        set => SetProperty(ref _isExecuting, value);
    }

    private bool _cloneCompletedSuccessfully = false;
    public bool CloneCompletedSuccessfully
    {
        get => _cloneCompletedSuccessfully;
        set
        {
            if (SetProperty(ref _cloneCompletedSuccessfully, value))
            {
                OnPropertyChanged(nameof(CanCopyClonedPassword));
            }
        }
    }

    private bool _requirePasswordChangeAtLogon = true;
    public bool RequirePasswordChangeAtLogon
    {
        get => _requirePasswordChangeAtLogon;
        set => SetProperty(ref _requirePasswordChangeAtLogon, value);
    }

    private string _clonedUserPassword = "";
    public string ClonedUserPassword
    {
        get => _clonedUserPassword;
        set
        {
            if (SetProperty(ref _clonedUserPassword, value))
            {
                OnPropertyChanged(nameof(CanCopyClonedPassword));
            }
        }
    }

    public bool CanCopyClonedPassword =>
        CloneCompletedSuccessfully && !string.IsNullOrWhiteSpace(ClonedUserPassword);

    private bool _isGroupMembershipsSelected = true;
    public bool IsGroupMembershipsSelected
    {
        get => _isGroupMembershipsSelected;
        set => SetProperty(ref _isGroupMembershipsSelected, value);
    }

    private bool _isManagerSelected = true;
    public bool IsManagerSelected
    {
        get => _isManagerSelected;
        set => SetProperty(ref _isManagerSelected, value);
    }

    private bool _isJobDescriptionSelected = true;
    public bool IsJobDescriptionSelected
    {
        get => _isJobDescriptionSelected;
        set => SetProperty(ref _isJobDescriptionSelected, value);
    }

    private bool _isDepartmentSelected = false;
    public bool IsDepartmentSelected
    {
        get => _isDepartmentSelected;
        set => SetProperty(ref _isDepartmentSelected, value);
    }

    public CloneUserWindowViewModel(string sourceUsername, ConnectionSession? session = null)
    {
        SourceUsername = sourceUsername;
        _session = session;

        if (_session is not null)
        {
            var domainSettings = new SettingsService().GetDomainSettings(_session.Domain);
            RequirePasswordChangeAtLogon = domainSettings.ChangePasswordAtLogonDefault;
        }
    }

    public void SetSession(ConnectionSession session)
    {
        _session = session;

        var domainSettings = new SettingsService().GetDomainSettings(_session.Domain);
        RequirePasswordChangeAtLogon = domainSettings.ChangePasswordAtLogonDefault;
    }

    [RelayCommand]
    private async Task ExecuteClone()
    {
        CloneCompletedSuccessfully = false;

        if (string.IsNullOrWhiteSpace(TargetSamAccountName))
        {
            PSCommandOutput = "❌ Error: Target SAM account name cannot be empty\n";
            return;
        }

        if (string.IsNullOrWhiteSpace(TargetDisplayName))
        {
            PSCommandOutput = "❌ Error: Target display name cannot be empty\n";
            return;
        }

        if (string.IsNullOrWhiteSpace(TargetFirstName) || string.IsNullOrWhiteSpace(TargetLastName))
        {
            PSCommandOutput = "❌ Error: First name and last name are required\n";
            return;
        }

        IsExecuting = true;
        PSCommandOutput = "";
        ClonedUserPassword = "";

        try
        {
            if (_session == null)
            {
                PSCommandOutput += "❌ Error: No session available\n";
                return;
            }

            // Set the log callback to capture output
            _cloneUserService.SetLogCallback(msg => PSCommandOutput += msg);

            // Build selected attributes based on checkbox states
            var selectedAttrs = new List<string>();
            
            if (IsGroupMembershipsSelected)
                selectedAttrs.Add("Group Memberships");
            
            if (IsManagerSelected)
                selectedAttrs.Add("Manager");
            
            if (IsJobDescriptionSelected)
                selectedAttrs.Add("Job Description");
            
            if (IsDepartmentSelected)
                selectedAttrs.Add("Department");

            var effectiveUpn = string.IsNullOrWhiteSpace(TargetUserPrincipalName)
                ? BuildDefaultUpn(TargetSamAccountName)
                : TargetUserPrincipalName;

            var sourceGroups = await Task.Run(GetSourceUserGroupMemberships);

            PSCommandOutput += "📋 Clone Summary\n";
            PSCommandOutput += $"Source User: {SourceUsername}\n";
            PSCommandOutput += $"Target User: {TargetDisplayName} ({TargetSamAccountName})\n";
            PSCommandOutput += $"UPN: {effectiveUpn}\n";
            PSCommandOutput += $"Selected Attributes: {(selectedAttrs.Count == 0 ? "None" : string.Join(", ", selectedAttrs))}\n";
            PSCommandOutput += $"Source Group Memberships ({sourceGroups.Count}):\n";

            if (sourceGroups.Count == 0)
            {
                PSCommandOutput += "- None found or unavailable\n\n";
            }
            else
            {
                foreach (var group in sourceGroups)
                {
                    PSCommandOutput += $"- {group}\n";
                }

                PSCommandOutput += "\n";
            }

            PSCommandOutput += "🔄 Starting user clone operation...\n\n";

            // Execute clone
            bool success = await _cloneUserService.CloneUserAsync(
                _session.Context,
                SourceUsername,
                TargetSamAccountName,
                effectiveUpn,
                TargetDisplayName,
                TargetEmail,
                TargetFirstName,
                TargetLastName,
                selectedAttrs,
                RequirePasswordChangeAtLogon,
                _session.Username,
                _session.GetPassword());

            if (success)
            {
                ClonedUserPassword = _cloneUserService.LastAssignedPassword;
                PSCommandOutput += "\n✅ Clone operation completed successfully!\n";
                if (RequirePasswordChangeAtLogon)
                {
                    PSCommandOutput += "ℹ User must change password at next logon.\n";
                }
                CloneCompletedSuccessfully = true;
            }
            else
            {
                ClonedUserPassword = "";
                PSCommandOutput += "\n❌ Clone operation failed. Check the output above for details.\n";
                CloneCompletedSuccessfully = false;
            }
        }
        catch (Exception ex)
        {
            PSCommandOutput += $"\n❌ Error: {ex.Message}\n";
            PSCommandOutput += $"Details: {ex.StackTrace}\n";
            CloneCompletedSuccessfully = false;
        }
        finally
        {
            IsExecuting = false;
        }
    }

    [RelayCommand]
    private void Cancel()
    {
        // Window will close from code-behind
    }

    private string BuildDefaultUpn(string sam)
    {
        if (_session is not null && !string.IsNullOrWhiteSpace(_session.Domain))
        {
            return $"{sam}@{_session.Domain}";
        }

        return sam;
    }

    private List<string> GetSourceUserGroupMemberships()
    {
        if (_session is null || string.IsNullOrWhiteSpace(SourceUsername))
            return [];

        try
        {
            using var sourceUser = UserPrincipal.FindByIdentity(
                _session.Context,
                IdentityType.SamAccountName,
                SourceUsername);

            if (sourceUser is null)
                return [];

            return sourceUser.GetGroups()
                .Select(g => g.SamAccountName ?? g.Name ?? g.DistinguishedName ?? "[Unknown Group]")
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch
        {
            return [];
        }
    }
}
