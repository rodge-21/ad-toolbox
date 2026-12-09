using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace ADToolbox.Core.Models;

public class ComputerInfo : INotifyPropertyChanged
{
    private string _displayName = string.Empty;
    private string _samAccountName = string.Empty;
    private string _distinguishedName = string.Empty;
    private string _operatingSystem = string.Empty;
    private bool _enabled;
    private DateTime? _lastLogonDate;
    private string _ipAddress = string.Empty;
    private string _bitLockerStatus = string.Empty;
    private string _lapsPassword = string.Empty;
    private DateTime? _created;
    private string _dnsHostName = string.Empty;
    private DateTime? _lastBadPasswordAttempt;
    private DateTime? _lastLogon;
    private string _memberOf = string.Empty;
    private string _lapsPasswordExpiration = string.Empty;
    private string _primaryGroup = string.Empty;

    public string DisplayName
    {
        get => _displayName;
        set => SetProperty(ref _displayName, value);
    }

    public string SamAccountName
    {
        get => _samAccountName;
        set => SetProperty(ref _samAccountName, value);
    }

    public string DistinguishedName
    {
        get => _distinguishedName;
        set => SetProperty(ref _distinguishedName, value);
    }

    public string OperatingSystem
    {
        get => _operatingSystem;
        set => SetProperty(ref _operatingSystem, value);
    }

    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (SetProperty(ref _enabled, value))
            {
                OnPropertyChanged(nameof(EnabledBackground));
                OnPropertyChanged(nameof(EnabledStatusText));
            }
        }
    }

    public DateTime? LastLogonDate
    {
        get => _lastLogonDate;
        set => SetProperty(ref _lastLogonDate, value);
    }

    public string IPAddress
    {
        get => _ipAddress;
        set => SetProperty(ref _ipAddress, value);
    }

    public string BitLockerStatus
    {
        get => _bitLockerStatus;
        set => SetProperty(ref _bitLockerStatus, value);
    }

    public string LapsPassword
    {
        get => _lapsPassword;
        set => SetProperty(ref _lapsPassword, value);
    }

    public DateTime? Created
    {
        get => _created;
        set => SetProperty(ref _created, value);
    }

    public string DNSHostName
    {
        get => _dnsHostName;
        set => SetProperty(ref _dnsHostName, value);
    }

    public DateTime? LastBadPasswordAttempt
    {
        get => _lastBadPasswordAttempt;
        set => SetProperty(ref _lastBadPasswordAttempt, value);
    }

    public DateTime? LastLogon
    {
        get => _lastLogon;
        set => SetProperty(ref _lastLogon, value);
    }

    public string MemberOf
    {
        get => _memberOf;
        set => SetProperty(ref _memberOf, value);
    }

    public string LapsPasswordExpiration
    {
        get => _lapsPasswordExpiration;
        set => SetProperty(ref _lapsPasswordExpiration, value);
    }

    public string PrimaryGroup
    {
        get => _primaryGroup;
        set => SetProperty(ref _primaryGroup, value);
    }

    public string EnabledStatusText =>
        Enabled ? "✓ Enabled" : "✗ Disabled";

    public string EnabledBackground =>
        Enabled ? "#4CAF50" : "#F44336";

    public string LastLogonText =>
        LastLogonDate.HasValue 
            ? LastLogonDate.Value.ToString("g") 
            : "Never";

    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool SetProperty<T>(
        ref T field,
        T value,
        [CallerMemberName] string propertyName = "")
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    protected void OnPropertyChanged([CallerMemberName] string propertyName = "")
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
