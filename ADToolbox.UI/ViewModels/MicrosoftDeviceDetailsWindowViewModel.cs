using System;
using System.Threading.Tasks;
using ADToolbox.Core.Models;
using ADToolbox.Core.Services;

namespace ADToolbox.UI.ViewModels;

public class MicrosoftDeviceDetailsWindowViewModel : ViewModelBase
{
    private readonly MicrosoftGraphSessionContext _graphSession;
    private readonly MicrosoftEntraDeviceInfo _device;
    private readonly MicrosoftEntraDeviceDetailsService _deviceDetailsService;

    private string _statusMessage = "Loading device details...";
    private MicrosoftEntraDeviceDetails _details = new();

    public MicrosoftDeviceDetailsWindowViewModel(
        MicrosoftGraphSessionContext graphSession,
        MicrosoftEntraDeviceInfo device,
        MicrosoftEntraDeviceDetailsService? deviceDetailsService = null)
    {
        _graphSession = graphSession;
        _device = device;
        _deviceDetailsService = deviceDetailsService ?? new MicrosoftEntraDeviceDetailsService();

        Details = new MicrosoftEntraDeviceDetails
        {
            Id = device.Id,
            DisplayName = device.DisplayName,
            DeviceId = device.DeviceId,
            OperatingSystem = device.OperatingSystem,
            OperatingSystemVersion = device.OperatingSystemVersion,
            AccountEnabled = device.AccountEnabled,
            TrustType = device.TrustType,
            ApproximateLastSignInDateTime = device.ApproximateLastSignInDateTime
        };

        _ = LoadAsync();
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public string TenantName => string.IsNullOrWhiteSpace(_graphSession.TenantProfile.FriendlyName)
        ? _graphSession.TenantProfile.TenantId
        : _graphSession.TenantProfile.FriendlyName;

    public string ConnectedUser => string.IsNullOrWhiteSpace(_graphSession.AccountUsername)
        ? "Not available"
        : _graphSession.AccountUsername!;

    public string CloudObjectType => "Cloud Device Object";

    public MicrosoftEntraDeviceDetails Details
    {
        get => _details;
        private set
        {
            if (SetProperty(ref _details, value))
            {
                OnPropertyChanged(nameof(DisplayNameText));
                OnPropertyChanged(nameof(DeviceIdText));
                OnPropertyChanged(nameof(OperatingSystemText));
                OnPropertyChanged(nameof(OperatingSystemVersionText));
                OnPropertyChanged(nameof(TrustTypeText));
                OnPropertyChanged(nameof(JoinTypeText));
                OnPropertyChanged(nameof(DeviceStatusText));
                OnPropertyChanged(nameof(LastSignInText));
                OnPropertyChanged(nameof(ManufacturerText));
                OnPropertyChanged(nameof(ModelText));
                OnPropertyChanged(nameof(ProfileTypeText));
                OnPropertyChanged(nameof(RegistrationProfileText));
                OnPropertyChanged(nameof(EnrollmentTypeText));
                OnPropertyChanged(nameof(IdText));
            }
        }
    }

    public string DisplayNameText => GetDisplayValue(Details.DisplayName);
    public string DeviceIdText => GetDisplayValue(Details.DeviceId);
    public string OperatingSystemText => GetDisplayValue(Details.OperatingSystem);
    public string OperatingSystemVersionText => GetDisplayValue(Details.OperatingSystemVersion);
    public string TrustTypeText => GetDisplayValue(Details.TrustType);
    public string JoinTypeText => ToFriendlyJoinType(Details.TrustType);
    public string DeviceStatusText => ToFriendlyDeviceStatus(Details.AccountEnabled);
    public string LastSignInText => GetDisplayValue(Details.ApproximateLastSignInDateTime);
    public string ManufacturerText => GetDisplayValue(Details.Manufacturer);
    public string ModelText => GetDisplayValue(Details.Model);
    public string ProfileTypeText => GetDisplayValue(Details.ProfileType);
    public string RegistrationProfileText => ToFriendlyProfileType(Details.ProfileType);
    public string EnrollmentTypeText => GetDisplayValue(Details.EnrollmentType);
    public string IdText => GetDisplayValue(Details.Id);

    private async Task LoadAsync()
    {
        try
        {
            var loaded = await _deviceDetailsService.GetDeviceDetailsAsync(_graphSession, _device.Id);

            if (string.IsNullOrWhiteSpace(loaded.DisplayName))
                loaded.DisplayName = _device.DisplayName;

            if (string.IsNullOrWhiteSpace(loaded.DeviceId))
                loaded.DeviceId = _device.DeviceId;

            if (string.IsNullOrWhiteSpace(loaded.OperatingSystem))
                loaded.OperatingSystem = _device.OperatingSystem;

            if (string.IsNullOrWhiteSpace(loaded.OperatingSystemVersion))
                loaded.OperatingSystemVersion = _device.OperatingSystemVersion;

            if (!loaded.AccountEnabled.HasValue)
                loaded.AccountEnabled = _device.AccountEnabled;

            if (string.IsNullOrWhiteSpace(loaded.TrustType))
                loaded.TrustType = _device.TrustType;

            if (string.IsNullOrWhiteSpace(loaded.ApproximateLastSignInDateTime))
                loaded.ApproximateLastSignInDateTime = _device.ApproximateLastSignInDateTime;

            Details = loaded;
            StatusMessage = "Ready.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to load device details: {ex.Message}";
        }
    }

    private static string GetDisplayValue(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? "Not Set" : value;
    }

    private static string ToFriendlyDeviceStatus(bool? isEnabled)
    {
        if (!isEnabled.HasValue)
            return "Not available";

        return isEnabled.Value ? "Enabled" : "Disabled";
    }

    private static string ToFriendlyJoinType(string? trustType)
    {
        if (string.IsNullOrWhiteSpace(trustType))
            return "Not Set";

        return trustType.Trim().ToLowerInvariant() switch
        {
            "azuread" => "Azure AD joined",
            "serverad" => "Hybrid Azure AD joined",
            "workplace" => "Azure AD registered",
            _ => trustType
        };
    }

    private static string ToFriendlyProfileType(string? profileType)
    {
        if (string.IsNullOrWhiteSpace(profileType))
            return "Not Set";

        return profileType.Trim().ToLowerInvariant() switch
        {
            "registereddevice" => "Registered device",
            "securevm" => "Secure VM",
            _ => profileType
        };
    }
}
