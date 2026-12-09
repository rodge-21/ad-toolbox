using System;
using System.ComponentModel;
using ADToolbox.Core.Models;
using ADToolbox.Core.Services;
using CommunityToolkit.Mvvm.Input;

namespace ADToolbox.UI.ViewModels;

public partial class SettingsWindowViewModel : ViewModelBase
{
    private readonly SettingsService _settingsService;
    private readonly DomainPasswordPolicyService _domainPasswordPolicyService;
    private readonly string? _currentDomain;
    private readonly ConnectionSession? _session;
    private string _currentDomainName = "";
    private DomainSettings _currentSettings = new();
    private DomainPasswordPolicyInfo _domainPolicy = new();
    private string _policyValidationMessage = "";

    public string CurrentDomainName
    {
        get => _currentDomainName;
        set => SetProperty(ref _currentDomainName, value);
    }

    public DomainSettings CurrentSettings
    {
        get => _currentSettings;
        set
        {
            if (_currentSettings is not null)
            {
                _currentSettings.PropertyChanged -= CurrentSettings_PropertyChanged;
            }

            if (SetProperty(ref _currentSettings, value))
            {
                if (_currentSettings is not null)
                {
                    _currentSettings.PropertyChanged += CurrentSettings_PropertyChanged;
                }

                OnPropertyChanged(nameof(GeneratedPasswordLength));
                OnPropertyChanged(nameof(IncludeSpecialCharacters));
                RefreshPolicyCompliance();
            }
        }
    }

    public int GeneratedPasswordLength
    {
        get => CurrentSettings.GeneratedPasswordLength;
        set
        {
            if (CurrentSettings.GeneratedPasswordLength == value)
                return;

            CurrentSettings.GeneratedPasswordLength = value;
            OnPropertyChanged(nameof(GeneratedPasswordLength));
            RefreshPolicyCompliance();
        }
    }

    public bool IncludeSpecialCharacters
    {
        get => CurrentSettings.IncludeSpecialCharacters;
        set
        {
            if (CurrentSettings.IncludeSpecialCharacters == value)
                return;

            CurrentSettings.IncludeSpecialCharacters = value;
            OnPropertyChanged(nameof(IncludeSpecialCharacters));
            RefreshPolicyCompliance();
        }
    }

    public DomainPasswordPolicyInfo DomainPolicy
    {
        get => _domainPolicy;
        private set
        {
            if (SetProperty(ref _domainPolicy, value))
            {
                OnPropertyChanged(nameof(DomainPolicyMinimumLengthText));
                OnPropertyChanged(nameof(DomainPolicyComplexityText));
                OnPropertyChanged(nameof(IsDomainPolicyVisible));
                OnPropertyChanged(nameof(PasswordLengthSliderMaximum));
                RefreshPolicyCompliance();
            }
        }
    }

    public bool IsDomainPolicyVisible =>
        _currentDomain != "[Default]";

    public string DomainPolicyMinimumLengthText =>
        DomainPolicy.IsAvailable
            ? $"Minimum Length: {DomainPolicy.MinimumPasswordLength}"
            : "Minimum Length: (unavailable)";

    public string DomainPolicyComplexityText =>
        DomainPolicy.IsAvailable
            ? $"Complexity: {(DomainPolicy.ComplexityEnabled ? "Enabled" : "Disabled")}"
            : "Complexity: (unavailable)";

    public int PasswordLengthSliderMaximum =>
        DomainPolicy.IsAvailable
            ? Math.Max(32, DomainPolicy.MinimumPasswordLength)
            : 32;

    public bool IsPolicyCompliant =>
        !DomainPolicy.IsAvailable || CurrentSettings.GeneratedPasswordLength >= DomainPolicy.MinimumPasswordLength;

    public bool CanSaveSettings => IsPolicyCompliant;

    public string PolicyValidationMessage
    {
        get => _policyValidationMessage;
        private set => SetProperty(ref _policyValidationMessage, value);
    }

    public bool HasPolicyValidationMessage =>
        !string.IsNullOrWhiteSpace(PolicyValidationMessage);

    public string PolicyStatusIcon => IsPolicyCompliant ? "✅" : "❌";

    public SettingsWindowViewModel(string? currentDomain = null, ConnectionSession? session = null)
    {
        _settingsService = new SettingsService();
        _domainPasswordPolicyService = new DomainPasswordPolicyService();
        _currentDomain = currentDomain ?? "[Default]";
        _session = session;

        // Set the display name
        CurrentDomainName = _currentDomain == "[Default]" 
            ? "Global Default Settings" 
            : _currentDomain;

        // Load settings for the current domain
        LoadDomainSettings();
        LoadDomainPolicy();
    }

    private void LoadDomainSettings()
    {
        if (_currentDomain == "[Default]")
        {
            CurrentSettings = _settingsService.GetSettings().DefaultSettings;
        }
        else
        {
            CurrentSettings = _settingsService.GetDomainSettings(_currentDomain ?? "");
        }
    }

    private void LoadDomainPolicy()
    {
        if (_currentDomain == "[Default]" || _session is null)
        {
            DomainPolicy = new DomainPasswordPolicyInfo
            {
                Domain = _currentDomain ?? string.Empty,
                IsAvailable = false,
                Message = _currentDomain == "[Default]"
                    ? "Domain policy is not applicable to global defaults."
                    : "No active authenticated session available to read domain policy."
            };
            return;
        }

        DomainPolicy = _domainPasswordPolicyService.GetDefaultDomainPasswordPolicy(_session);
    }

    private void CurrentSettings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DomainSettings.GeneratedPasswordLength))
        {
            OnPropertyChanged(nameof(GeneratedPasswordLength));
            RefreshPolicyCompliance();
        }

        if (e.PropertyName == nameof(DomainSettings.IncludeSpecialCharacters))
        {
            OnPropertyChanged(nameof(IncludeSpecialCharacters));
            RefreshPolicyCompliance();
        }
    }

    private void RefreshPolicyCompliance()
    {
        if (DomainPolicy.IsAvailable && CurrentSettings.GeneratedPasswordLength < DomainPolicy.MinimumPasswordLength)
        {
            PolicyValidationMessage =
                $"Below domain minimum length ({DomainPolicy.MinimumPasswordLength}).";
        }
        else if (DomainPolicy.IsAvailable)
        {
            PolicyValidationMessage = "✅ Current settings satisfy domain policy requirements.";
        }
        else
        {
            PolicyValidationMessage = DomainPolicy.Message;
        }

        OnPropertyChanged(nameof(IsPolicyCompliant));
        OnPropertyChanged(nameof(CanSaveSettings));
        OnPropertyChanged(nameof(HasPolicyValidationMessage));
        OnPropertyChanged(nameof(PolicyStatusIcon));
    }

    [RelayCommand]
    private void SaveSettings()
    {
        if (!CanSaveSettings)
            return;

        if (_currentDomain == "[Default]")
        {
            _settingsService.SaveDefaultSettings(CurrentSettings);
        }
        else if (!string.IsNullOrEmpty(_currentDomain))
        {
            _settingsService.SaveDomainSettings(_currentDomain, CurrentSettings);
        }

    }
}
