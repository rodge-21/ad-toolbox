using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace ADToolbox.Core.Models;

public class UserInfo : INotifyPropertyChanged
{
    private string _displayName = string.Empty;
    private string _samAccountName = string.Empty;
    private string _userPrincipalName = string.Empty;
    private string _distinguishedName = string.Empty;
    private string _email = string.Empty;
    private string _firstName = string.Empty;
    private string _lastName = string.Empty;
    private bool _enabled;
    private bool _isAccountLocked;
    private bool _isPasswordExpired;
    private DateTime? _passwordExpirationDate;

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

    public string UserPrincipalName
    {
        get => _userPrincipalName;
        set => SetProperty(ref _userPrincipalName, value);
    }

    public string DistinguishedName
    {
        get => _distinguishedName;
        set => SetProperty(ref _distinguishedName, value);
    }

    public string Email
    {
        get => _email;
        set => SetProperty(ref _email, value);
    }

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

    public bool IsAccountLocked
    {
        get => _isAccountLocked;
        set
        {
            if (SetProperty(ref _isAccountLocked, value))
            {
                OnPropertyChanged(nameof(LockStatusText));
                OnPropertyChanged(nameof(LockStatusBackground));
            }
        }
    }

    public bool IsPasswordExpired
    {
        get
        {
            // Check UAC flag OR if expiration date has passed
            if (_isPasswordExpired)
                return true;
            
            // Also check if password expiration date is in the past
            if (PasswordExpirationDate.HasValue && PasswordExpirationDate.Value <= DateTime.Now)
                return true;
            
            return false;
        }
        set
        {
            if (SetProperty(ref _isPasswordExpired, value))
            {
                OnPropertyChanged(nameof(PasswordExpirationText));
                OnPropertyChanged(nameof(PasswordExpirationBackground));
                OnPropertyChanged(nameof(PasswordDaysUntilExpiration));
            }
        }
    }

    public DateTime? PasswordExpirationDate
    {
        get => _passwordExpirationDate;
        set
        {
            var logPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ADToolbox_PasswordDebug.log");
            System.IO.File.AppendAllText(logPath, $"[{System.DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] PasswordExpirationDate setter called with value: {value}\n");
            
            if (SetProperty(ref _passwordExpirationDate, value))
            {
                System.IO.File.AppendAllText(logPath, $"[{System.DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] SetProperty returned true, triggering OnPropertyChanged\n");
                OnPropertyChanged(nameof(IsPasswordExpired));  // NEW: Notify that expiration status may have changed
                OnPropertyChanged(nameof(PasswordDaysUntilExpiration));
                OnPropertyChanged(nameof(PasswordExpirationText));
                OnPropertyChanged(nameof(PasswordExpirationBackground));
            }
            else
            {
                System.IO.File.AppendAllText(logPath, $"[{System.DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] SetProperty returned false (no change)\n");
            }
        }
    }

    public string EnabledBackground => Enabled ? "#4CAF50" : "#F44336"; // Green if enabled, Red if disabled

    public string EnabledStatusText => Enabled ? "Enabled" : "Disabled";

    public string LockStatusText => IsAccountLocked ? "Locked Out" : "Not Locked";

    public string LockStatusBackground => IsAccountLocked ? "#FF9800" : "#4CAF50"; // Orange if locked, Green if not

    public string PasswordDaysUntilExpiration
    {
        get
        {
            var logPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ADToolbox_PasswordDebug.log");
            System.IO.File.AppendAllText(logPath, $"[{System.DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] PasswordDaysUntilExpiration getter called, _passwordExpirationDate={_passwordExpirationDate}\n");
            
            if (!PasswordExpirationDate.HasValue)
            {
                System.IO.File.AppendAllText(logPath, $"[{System.DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] PasswordExpirationDate is null, returning 'No policy'\n");
                return "No policy";
            }

            var daysUntil = (PasswordExpirationDate.Value - System.DateTime.Now).TotalDays;
            
            string result;
            if (daysUntil < 0)
            {
                var daysExpired = System.Math.Abs((int)daysUntil);
                result = daysExpired == 0 ? "Expired today" : $"{daysExpired} days ago";
            }
            else if (daysUntil == 0)
            {
                result = "Expires today";
            }
            else
            {
                result = $"{(int)daysUntil} days left";
            }
            
            System.IO.File.AppendAllText(logPath, $"[{System.DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] PasswordDaysUntilExpiration returning: {result}\n");
            return result;
        }
    }

    public string PasswordExpirationText
    {
        get
        {
            var logPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ADToolbox_PasswordDebug.log");
            System.IO.File.AppendAllText(logPath, $"[{System.DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] PasswordExpirationText getter called, IsPasswordExpired={IsPasswordExpired}, PasswordExpirationDate={PasswordExpirationDate}\n");
            
            var result = IsPasswordExpired 
                ? $"Expired ({PasswordDaysUntilExpiration})" 
                : $"Valid ({PasswordDaysUntilExpiration})";
            System.IO.File.AppendAllText(logPath, $"[{System.DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] PasswordExpirationText returning: {result}\n");
            return result;
        }
    }

    public string PasswordExpirationBackground => IsPasswordExpired ? "#E91E63" : "#4CAF50"; // Pink/Magenta if expired, Green if valid

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }
}
