using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using ADToolbox.Core.Models;
using ADToolbox.Core.Services;
using CommunityToolkit.Mvvm.Input;

namespace ADToolbox.UI.ViewModels;

public class MicrosoftCreateUserWindowViewModel : ViewModelBase
{
    private readonly MicrosoftGraphSessionContext _graphSession;
    private readonly MicrosoftEntraCreateUserService _createUserService;

    private readonly List<MicrosoftEntraGroupInfo> _allGroups = [];

    private int _currentStep = 0;
    private bool _isLoadingDomains;
    private bool _isSubmitting;
    private string _statusMessage = "Ready.";

    private bool _isMemberUserType = true;

    private string _firstName = string.Empty;
    private string _lastName = string.Empty;
    private string _displayName = string.Empty;
    private string _username = string.Empty;
    private MicrosoftEntraVerifiedDomainInfo? _selectedDomain;
    private bool _deriveMailNicknameFromUsername = true;
    private string _mailNickname = string.Empty;

    private string _password = string.Empty;
    private string _confirmPassword = string.Empty;
    private bool _showPasswords;
    private bool _requirePasswordChangeAtNextSignIn = true;
    private bool _accountEnabled = true;

    private string _jobTitle = string.Empty;
    private string _department = string.Empty;
    private string _companyName = string.Empty;
    private string _officeLocation = string.Empty;
    private string _employeeId = string.Empty;
    private string _employeeType = string.Empty;
    private string _businessPhone = string.Empty;
    private string _mobilePhone = string.Empty;
    private string _streetAddress = string.Empty;
    private string _city = string.Empty;
    private string _state = string.Empty;
    private string _postalCode = string.Empty;
    private string _country = string.Empty;

    private string _groupSearchQuery = string.Empty;
    private MicrosoftEntraGroupInfo? _selectedGroupSearchResult;
    private MicrosoftEntraGroupInfo? _selectedAssignedGroup;

    private string _resultTitle = string.Empty;
    private string _resultDetails = string.Empty;
    private bool _resultVisible;
    private bool _isCompleted;

    public ObservableCollection<MicrosoftEntraVerifiedDomainInfo> VerifiedDomains { get; } = new();
    public ObservableCollection<MicrosoftEntraGroupInfo> FilteredGroups { get; } = new();
    public ObservableCollection<MicrosoftEntraGroupInfo> SelectedGroups { get; } = new();

    public IAsyncRelayCommand NextCommand { get; }
    public RelayCommand BackCommand { get; }
    public IAsyncRelayCommand CreateUserCommand { get; }
    public RelayCommand CancelCommand { get; }
    public RelayCommand DoneCommand { get; }
    public RelayCommand GeneratePasswordCommand { get; }
    public RelayCommand CopyPasswordCommand { get; }
    public IAsyncRelayCommand SearchGroupsCommand { get; }
    public RelayCommand AddSelectedGroupCommand { get; }
    public RelayCommand RemoveSelectedGroupCommand { get; }

    public MicrosoftCreateUserWindowViewModel(
        MicrosoftGraphSessionContext graphSession,
        MicrosoftEntraCreateUserService? createUserService = null)
    {
        _graphSession = graphSession;
        _createUserService = createUserService ?? new MicrosoftEntraCreateUserService();

        NextCommand = new AsyncRelayCommand(NextAsync);
        BackCommand = new RelayCommand(Back);
        CreateUserCommand = new AsyncRelayCommand(CreateUserAsync);
        CancelCommand = new RelayCommand(() => RequestClose?.Invoke());
        DoneCommand = new RelayCommand(() => RequestClose?.Invoke());
        GeneratePasswordCommand = new RelayCommand(GeneratePassword);
        CopyPasswordCommand = new RelayCommand(CopyPassword);
        SearchGroupsCommand = new AsyncRelayCommand(SearchGroupsAsync);
        AddSelectedGroupCommand = new RelayCommand(AddSelectedGroup);
        RemoveSelectedGroupCommand = new RelayCommand(RemoveSelectedGroup);

        _ = LoadDomainsAsync();
    }

    public event Action? RequestClose;
    public event Action<string>? RequestCopyToClipboard;

    public string WindowTitle => "Create Microsoft Entra User";

    public int CurrentStep
    {
        get => _currentStep;
        private set
        {
            if (SetProperty(ref _currentStep, value))
            {
                OnPropertyChanged(nameof(IsStepIdentity));
                OnPropertyChanged(nameof(IsStepJobAndGroups));
                OnPropertyChanged(nameof(IsStepReview));
                OnPropertyChanged(nameof(StepTitle));
                OnPropertyChanged(nameof(CanGoBack));
                OnPropertyChanged(nameof(CanGoNext));
                OnPropertyChanged(nameof(CanCreate));
            }
        }
    }

    public bool IsStepIdentity => CurrentStep == 0;
    public bool IsStepJobAndGroups => CurrentStep == 1;
    public bool IsStepReview => CurrentStep == 2;

    public string StepTitle => IsCompleted
        ? "Completed"
        : CurrentStep switch
        {
            0 => "1. Identity & Password",
            1 => "2. Job Information & Groups",
            _ => "3. Review & Create"
        };

    public bool IsLoadingDomains
    {
        get => _isLoadingDomains;
        private set => SetProperty(ref _isLoadingDomains, value);
    }

    public bool IsSubmitting
    {
        get => _isSubmitting;
        private set
        {
            if (SetProperty(ref _isSubmitting, value))
            {
                OnPropertyChanged(nameof(CanEdit));
                OnPropertyChanged(nameof(CanGoBack));
                OnPropertyChanged(nameof(CanGoNext));
                OnPropertyChanged(nameof(CanCreate));
                OnPropertyChanged(nameof(CanEditMailNickname));
            }
        }
    }

    public bool CanEdit => !IsSubmitting;

    public bool CanGoBack => CurrentStep > 0 && !IsSubmitting && !IsCompleted;

    public bool CanGoNext => CurrentStep < 2 && !IsSubmitting && !IsCompleted;

    public bool CanCreate => CurrentStep == 2 && !IsSubmitting && !IsCompleted;

    public bool IsCompleted
    {
        get => _isCompleted;
        private set
        {
            if (SetProperty(ref _isCompleted, value))
            {
                OnPropertyChanged(nameof(StepTitle));
                OnPropertyChanged(nameof(CanGoBack));
                OnPropertyChanged(nameof(CanGoNext));
                OnPropertyChanged(nameof(CanCreate));
                OnPropertyChanged(nameof(ShowWizardActions));
                OnPropertyChanged(nameof(ShowDoneAction));
            }
        }
    }

    public bool ShowWizardActions => !IsCompleted;

    public bool ShowDoneAction => IsCompleted;

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public bool IsMemberUserType
    {
        get => _isMemberUserType;
        set
        {
            if (SetProperty(ref _isMemberUserType, value))
            {
                OnPropertyChanged(nameof(IsGuestUserType));
                OnPropertyChanged(nameof(GuestPreviewMessage));
                RefreshReview();
            }
        }
    }

    public bool IsGuestUserType
    {
        get => !IsMemberUserType;
        set
        {
            if (value)
            {
                IsMemberUserType = false;
                return;
            }

            if (!IsMemberUserType)
            {
                IsMemberUserType = true;
            }
        }
    }

    public string GuestPreviewMessage => "Guest invitation workflow is upcoming. Member workflow is fully supported now.";

    public string FirstName
    {
        get => _firstName;
        set => SetProperty(ref _firstName, value);
    }

    public string LastName
    {
        get => _lastName;
        set => SetProperty(ref _lastName, value);
    }

    public string DisplayName
    {
        get => _displayName;
        set => SetProperty(ref _displayName, value);
    }

    public string Username
    {
        get => _username;
        set
        {
            if (SetProperty(ref _username, value))
            {
                if (DeriveMailNicknameFromUsername)
                {
                    MailNickname = BuildDerivedMailNickname(value);
                }

                OnPropertyChanged(nameof(ConstructedUserPrincipalName));
            }
        }
    }

    public MicrosoftEntraVerifiedDomainInfo? SelectedDomain
    {
        get => _selectedDomain;
        set
        {
            if (SetProperty(ref _selectedDomain, value))
            {
                OnPropertyChanged(nameof(ConstructedUserPrincipalName));
            }
        }
    }

    public bool DeriveMailNicknameFromUsername
    {
        get => _deriveMailNicknameFromUsername;
        set
        {
            if (SetProperty(ref _deriveMailNicknameFromUsername, value))
            {
                OnPropertyChanged(nameof(CanEditMailNickname));
                if (value)
                {
                    MailNickname = BuildDerivedMailNickname(Username);
                }
            }
        }
    }

    public bool CanEditMailNickname => !DeriveMailNicknameFromUsername && CanEdit;

    public string MailNickname
    {
        get => _mailNickname;
        set => SetProperty(ref _mailNickname, value);
    }

    public string ConstructedUserPrincipalName
        => string.IsNullOrWhiteSpace(Username) || string.IsNullOrWhiteSpace(SelectedDomain?.Name)
            ? string.Empty
            : $"{Username.Trim()}@{SelectedDomain.Name.Trim()}";

    public string Password
    {
        get => _password;
        set => SetProperty(ref _password, value);
    }

    public string ConfirmPassword
    {
        get => _confirmPassword;
        set => SetProperty(ref _confirmPassword, value);
    }

    public bool ShowPasswords
    {
        get => _showPasswords;
        set
        {
            if (SetProperty(ref _showPasswords, value))
            {
                OnPropertyChanged(nameof(PasswordChar));
            }
        }
    }

    public char PasswordChar => ShowPasswords ? '\0' : '●';

    public bool RequirePasswordChangeAtNextSignIn
    {
        get => _requirePasswordChangeAtNextSignIn;
        set => SetProperty(ref _requirePasswordChangeAtNextSignIn, value);
    }

    public bool AccountEnabled
    {
        get => _accountEnabled;
        set => SetProperty(ref _accountEnabled, value);
    }

    public string JobTitle
    {
        get => _jobTitle;
        set => SetProperty(ref _jobTitle, value);
    }

    public string Department
    {
        get => _department;
        set => SetProperty(ref _department, value);
    }

    public string CompanyName
    {
        get => _companyName;
        set => SetProperty(ref _companyName, value);
    }

    public string OfficeLocation
    {
        get => _officeLocation;
        set => SetProperty(ref _officeLocation, value);
    }

    public string EmployeeId
    {
        get => _employeeId;
        set => SetProperty(ref _employeeId, value);
    }

    public string EmployeeType
    {
        get => _employeeType;
        set => SetProperty(ref _employeeType, value);
    }

    public string BusinessPhone
    {
        get => _businessPhone;
        set => SetProperty(ref _businessPhone, value);
    }

    public string MobilePhone
    {
        get => _mobilePhone;
        set => SetProperty(ref _mobilePhone, value);
    }

    public string StreetAddress
    {
        get => _streetAddress;
        set => SetProperty(ref _streetAddress, value);
    }

    public string City
    {
        get => _city;
        set => SetProperty(ref _city, value);
    }

    public string State
    {
        get => _state;
        set => SetProperty(ref _state, value);
    }

    public string PostalCode
    {
        get => _postalCode;
        set => SetProperty(ref _postalCode, value);
    }

    public string Country
    {
        get => _country;
        set => SetProperty(ref _country, value);
    }

    public string GroupSearchQuery
    {
        get => _groupSearchQuery;
        set => SetProperty(ref _groupSearchQuery, value);
    }

    public MicrosoftEntraGroupInfo? SelectedGroupSearchResult
    {
        get => _selectedGroupSearchResult;
        set => SetProperty(ref _selectedGroupSearchResult, value);
    }

    public MicrosoftEntraGroupInfo? SelectedAssignedGroup
    {
        get => _selectedAssignedGroup;
        set => SetProperty(ref _selectedAssignedGroup, value);
    }

    public int SelectedGroupCount => SelectedGroups.Count;

    public string SelectedGroupsHeader => $"Selected Groups ({SelectedGroupCount})";

    public string ResultTitle
    {
        get => _resultTitle;
        private set => SetProperty(ref _resultTitle, value);
    }

    public string ResultDetails
    {
        get => _resultDetails;
        private set => SetProperty(ref _resultDetails, value);
    }

    public bool ResultVisible
    {
        get => _resultVisible;
        private set => SetProperty(ref _resultVisible, value);
    }

    public string ReviewType => IsMemberUserType ? "Member" : "Guest (Upcoming)";
    public string ReviewDisplayName => DisplayName;
    public string ReviewUpn => ConstructedUserPrincipalName;
    public string ReviewMailNickname => MailNickname;
    public string ReviewAccountEnabled => AccountEnabled ? "Yes" : "No";
    public string ReviewPasswordChangeRequired => RequirePasswordChangeAtNextSignIn ? "Yes" : "No";
    public string ReviewJobInfo => BuildReviewJobInfo();
    public string ReviewGroups => SelectedGroups.Count == 0
        ? "(None)"
        : string.Join(Environment.NewLine, SelectedGroups.Select(g => g.GroupName));

    private async Task LoadDomainsAsync()
    {
        IsLoadingDomains = true;
        try
        {
            StatusMessage = "Loading verified domains...";
            var domains = await _createUserService.GetVerifiedDomainsAsync(_graphSession);

            VerifiedDomains.Clear();
            foreach (var domain in domains)
            {
                VerifiedDomains.Add(domain);
            }

            SelectedDomain = domains.FirstOrDefault(d => d.IsDefault)
                ?? domains.FirstOrDefault();

            StatusMessage = "Ready.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to load domains: {ex.Message}";
        }
        finally
        {
            IsLoadingDomains = false;
        }
    }

    private async Task NextAsync()
    {
        if (CurrentStep == 0)
        {
            var validationMessage = await ValidateIdentityStepAsync();
            if (!string.IsNullOrWhiteSpace(validationMessage))
            {
                StatusMessage = validationMessage;
                return;
            }
        }

        if (CurrentStep < 2)
        {
            CurrentStep++;
            RefreshReview();
            StatusMessage = "Ready.";
        }
    }

    private void Back()
    {
        if (CurrentStep > 0)
        {
            CurrentStep--;
            StatusMessage = "Ready.";
        }
    }

    private async Task CreateUserAsync()
    {
        if (CurrentStep != 2 || IsSubmitting)
            return;

        var validationMessage = await ValidateIdentityStepAsync();
        if (!string.IsNullOrWhiteSpace(validationMessage))
        {
            StatusMessage = validationMessage;
            CurrentStep = 0;
            return;
        }

        if (!IsMemberUserType)
        {
            StatusMessage = "Guest invitation workflow is not in this milestone yet.";
            return;
        }

        IsSubmitting = true;
        try
        {
            ResultVisible = false;
            StatusMessage = "Creating Microsoft Entra user...";

            var request = BuildRequest();
            var result = await _createUserService.CreateMemberUserAsync(
                _graphSession,
                request,
                SelectedGroups.ToList());

            BuildResultSummary(result);
            IsCompleted = true;
            StatusMessage = "Completed. No further actions are required.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Create user failed: {ex.Message}";
        }
        finally
        {
            IsSubmitting = false;
        }
    }

    private async Task<string?> ValidateIdentityStepAsync()
    {
        if (_graphSession.IsDisposed || string.IsNullOrWhiteSpace(_graphSession.AccessToken))
        {
            return "Active Microsoft Graph session is required.";
        }

        var scopeValidationError = ValidateRequiredScopes();
        if (!string.IsNullOrWhiteSpace(scopeValidationError))
        {
            return scopeValidationError;
        }

        if (!IsMemberUserType)
        {
            return "Guest invitation workflow is upcoming. Select Member for now.";
        }

        var missingRequired = new List<string>();
        if (string.IsNullOrWhiteSpace(FirstName)) missingRequired.Add("First Name");
        if (string.IsNullOrWhiteSpace(LastName)) missingRequired.Add("Last Name");
        if (string.IsNullOrWhiteSpace(DisplayName)) missingRequired.Add("Display Name");
        if (string.IsNullOrWhiteSpace(Username)) missingRequired.Add("Username");
        if (SelectedDomain is null || string.IsNullOrWhiteSpace(SelectedDomain.Name)) missingRequired.Add("Domain");
        if (string.IsNullOrWhiteSpace(Password)) missingRequired.Add("Password");
        if (string.IsNullOrWhiteSpace(ConfirmPassword)) missingRequired.Add("Confirm Password");

        if (missingRequired.Count > 0)
        {
            return "Required fields missing:" + Environment.NewLine +
                   string.Join(Environment.NewLine, missingRequired.Select(field => $"• {field}"));
        }

        if (!IsValidUsername(Username))
            return "Username format is invalid.";

        if (string.IsNullOrWhiteSpace(ConstructedUserPrincipalName))
            return "Constructed UPN is invalid.";

        if (string.IsNullOrWhiteSpace(MailNickname))
            return "Mail nickname is required.";

        if (!IsValidMailNickname(MailNickname))
            return "Mail nickname format is invalid.";

        if (Password != ConfirmPassword)
            return "Password and confirmation do not match.";

        StatusMessage = "Validating uniqueness of UPN...";
        var upnExists = await _createUserService.UserPrincipalNameExistsAsync(_graphSession, ConstructedUserPrincipalName);
        if (upnExists)
            return "That User Principal Name already exists.";

        return null;
    }

    private string? ValidateRequiredScopes()
    {
        try
        {
            var scopes = GetTokenScopes(_graphSession.AccessToken);
            if (scopes.Count == 0)
            {
                return "Unable to validate Graph delegated scopes from token.";
            }

            if (!scopes.Contains("User.ReadWrite.All"))
            {
                return "Missing required delegated scope: User.ReadWrite.All.";
            }

            if (!scopes.Contains("Group.Read.All"))
            {
                return "Missing required delegated scope: Group.Read.All.";
            }

            if (!scopes.Contains("Domain.Read.All"))
            {
                return "Missing required delegated scope: Domain.Read.All.";
            }

            if (SelectedGroups.Count > 0 && !scopes.Contains("GroupMember.ReadWrite.All"))
            {
                return "Missing required delegated scope for group assignment: GroupMember.ReadWrite.All.";
            }

            return null;
        }
        catch
        {
            return "Unable to validate Graph delegated scopes from token.";
        }
    }

    private static HashSet<string> GetTokenScopes(string accessToken)
    {
        var parts = accessToken.Split('.');
        if (parts.Length < 2)
            return [];

        var payloadBytes = Base64UrlDecode(parts[1]);
        using var json = JsonDocument.Parse(payloadBytes);

        if (!json.RootElement.TryGetProperty("scp", out var scpElement))
            return [];

        var scp = scpElement.GetString() ?? string.Empty;
        return scp
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static byte[] Base64UrlDecode(string input)
    {
        var normalized = input.Replace('-', '+').Replace('_', '/');
        var padding = normalized.Length % 4;
        if (padding > 0)
        {
            normalized = normalized.PadRight(normalized.Length + (4 - padding), '=');
        }

        return Convert.FromBase64String(normalized);
    }

    private async Task SearchGroupsAsync()
    {
        if (IsSubmitting)
            return;

        try
        {
            StatusMessage = "Searching groups...";
            var groups = await _createUserService.SearchGroupsAsync(_graphSession, GroupSearchQuery);

            _allGroups.Clear();
            _allGroups.AddRange(groups);

            FilteredGroups.Clear();
            foreach (var group in groups)
            {
                if (SelectedGroups.All(s => s.GroupId != group.GroupId))
                {
                    FilteredGroups.Add(group);
                }
            }

            StatusMessage = $"Found {FilteredGroups.Count} group(s).";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Group search failed: {ex.Message}";
        }
    }

    private void AddSelectedGroup()
    {
        if (SelectedGroupSearchResult is null)
            return;

        if (SelectedGroups.Any(g => g.GroupId == SelectedGroupSearchResult.GroupId))
            return;

        SelectedGroups.Add(SelectedGroupSearchResult);
        FilteredGroups.Remove(SelectedGroupSearchResult);

        OnPropertyChanged(nameof(SelectedGroupCount));
        OnPropertyChanged(nameof(SelectedGroupsHeader));
        RefreshReview();
    }

    private void RemoveSelectedGroup()
    {
        if (SelectedAssignedGroup is null)
            return;

        var removed = SelectedAssignedGroup;
        SelectedGroups.Remove(removed);

        if (_allGroups.Any(g => g.GroupId == removed.GroupId))
        {
            FilteredGroups.Add(removed);
            ReorderGroups(FilteredGroups);
        }

        OnPropertyChanged(nameof(SelectedGroupCount));
        OnPropertyChanged(nameof(SelectedGroupsHeader));
        RefreshReview();
    }

    private static void ReorderGroups(ObservableCollection<MicrosoftEntraGroupInfo> groups)
    {
        var ordered = groups
            .OrderBy(g => g.GroupName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        groups.Clear();
        foreach (var item in ordered)
        {
            groups.Add(item);
        }
    }

    private void RefreshReview()
    {
        OnPropertyChanged(nameof(ReviewType));
        OnPropertyChanged(nameof(ReviewDisplayName));
        OnPropertyChanged(nameof(ReviewUpn));
        OnPropertyChanged(nameof(ReviewMailNickname));
        OnPropertyChanged(nameof(ReviewAccountEnabled));
        OnPropertyChanged(nameof(ReviewPasswordChangeRequired));
        OnPropertyChanged(nameof(ReviewJobInfo));
        OnPropertyChanged(nameof(ReviewGroups));
    }

    private MicrosoftEntraCreateMemberUserRequest BuildRequest()
    {
        return new MicrosoftEntraCreateMemberUserRequest
        {
            FirstName = FirstName.Trim(),
            LastName = LastName.Trim(),
            DisplayName = DisplayName.Trim(),
            Username = Username.Trim(),
            Domain = SelectedDomain?.Name?.Trim() ?? string.Empty,
            MailNickname = MailNickname.Trim(),
            Password = Password,
            RequirePasswordChangeAtNextSignIn = RequirePasswordChangeAtNextSignIn,
            AccountEnabled = AccountEnabled,
            JobTitle = JobTitle,
            Department = Department,
            CompanyName = CompanyName,
            OfficeLocation = OfficeLocation,
            EmployeeId = EmployeeId,
            EmployeeType = EmployeeType,
            BusinessPhone = BusinessPhone,
            MobilePhone = MobilePhone,
            StreetAddress = StreetAddress,
            City = City,
            State = State,
            PostalCode = PostalCode,
            Country = Country
        };
    }

    private static string BuildDerivedMailNickname(string username)
    {
        var candidate = username?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(candidate))
            return string.Empty;

        var normalized = new string(candidate.Where(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_').ToArray());
        return normalized;
    }

    private static bool IsValidUsername(string username)
    {
        var candidate = username.Trim();
        if (candidate.Length < 2)
            return false;

        return candidate.All(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_');
    }

    private static bool IsValidMailNickname(string nickname)
    {
        var candidate = nickname.Trim();
        if (candidate.Length < 1)
            return false;

        return candidate.All(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_');
    }

    private string BuildReviewJobInfo()
    {
        var lines = new List<string>();

        if (!string.IsNullOrWhiteSpace(JobTitle)) lines.Add($"Job Title: {JobTitle.Trim()}");
        if (!string.IsNullOrWhiteSpace(Department)) lines.Add($"Department: {Department.Trim()}");
        if (!string.IsNullOrWhiteSpace(CompanyName)) lines.Add($"Company: {CompanyName.Trim()}");
        if (!string.IsNullOrWhiteSpace(OfficeLocation)) lines.Add($"Office Location: {OfficeLocation.Trim()}");

        return lines.Count == 0 ? "(None)" : string.Join(Environment.NewLine + Environment.NewLine, lines);
    }

    private void BuildResultSummary(MicrosoftEntraCreateUserOperationResult result)
    {
        ResultTitle = "User Created";

        var sb = new StringBuilder();
        sb.AppendLine(result.CreatedDisplayName);
        sb.AppendLine(result.CreatedUserPrincipalName);
        sb.AppendLine();
        sb.AppendLine($"Object ID: {result.CreatedUserId}");
        sb.AppendLine();
        sb.AppendLine("Group Assignments");

        if (result.GroupAssignmentsFailed == 0)
        {
            sb.AppendLine($"✅ {result.GroupAssignmentsSucceeded} succeeded");
            sb.AppendLine($"❌ 0 failed");
        }
        else
        {
            sb.AppendLine($"✅ {result.GroupAssignmentsSucceeded} succeeded");
            sb.AppendLine("❌ Failed");
            foreach (var failed in result.FailedGroupNames)
            {
                sb.AppendLine(failed);
            }
        }

        ResultDetails = sb.ToString().TrimEnd();
        ResultVisible = true;
    }

    private void GeneratePassword()
    {
        var generated = PasswordGenerator.CreateSecurePassword(16);
        Password = generated;
        ConfirmPassword = generated;
        StatusMessage = "Password generated.";
    }

    private void CopyPassword()
    {
        if (string.IsNullOrWhiteSpace(Password))
        {
            StatusMessage = "No password to copy.";
            return;
        }

        RequestCopyToClipboard?.Invoke(Password);
        StatusMessage = "Password copied to clipboard.";
    }

    private static class PasswordGenerator
    {
        private const string Allowed = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789!@#$%^&*()_-+=?";

        public static string CreateSecurePassword(int length)
        {
            var chars = new char[length];
            var buffer = new byte[length];
            System.Security.Cryptography.RandomNumberGenerator.Fill(buffer);

            for (var i = 0; i < length; i++)
            {
                chars[i] = Allowed[buffer[i] % Allowed.Length];
            }

            return new string(chars);
        }
    }
}
