using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Avalonia.Media;
using ADToolbox.Core.Models;

namespace ADToolbox.UI.ViewModels;

public class PasswordPreviewWindowViewModel : ViewModelBase
{
    private readonly Random _random = new();

    private string _generatedPassword = "";
    public string GeneratedPassword
    {
        get => _generatedPassword;
        set => SetProperty(ref _generatedPassword, value);
    }

    private int _passwordLength;
    public int PasswordLength
    {
        get => _passwordLength;
        set
        {
            if (SetProperty(ref _passwordLength, value))
            {
                if (!IsManualMode)
                {
                    RegenerateGeneratedPassword();
                }

                UpdateRequirementStatus();
                OnPropertyChanged(nameof(MinLengthText));
                OnPropertyChanged(nameof(PolicyComplianceMessage));
            }
        }
    }

    private bool _includeSpecialCharacters;
    public bool IncludeSpecialCharacters
    {
        get => _includeSpecialCharacters;
        set
        {
            if (SetProperty(ref _includeSpecialCharacters, value))
            {
                if (!IsManualMode)
                {
                    RegenerateGeneratedPassword();
                }

                OnPropertyChanged(nameof(PolicyComplianceMessage));
            }
        }
    }

    private bool _changePasswordAtLogon;
    public bool ChangePasswordAtLogon
    {
        get => _changePasswordAtLogon;
        set => SetProperty(ref _changePasswordAtLogon, value);
    }

    private bool _isManualMode;
    public bool IsManualMode
    {
        get => _isManualMode;
        set => SetProperty(ref _isManualMode, value);
    }

    private DomainPasswordPolicyInfo _domainPolicy = new();
    public DomainPasswordPolicyInfo DomainPolicy
    {
        get => _domainPolicy;
        set
        {
            if (SetProperty(ref _domainPolicy, value))
            {
                OnPropertyChanged(nameof(DomainPolicyMinimumLengthText));
                OnPropertyChanged(nameof(DomainPolicyComplexityText));
                OnPropertyChanged(nameof(PolicyComplianceMessage));
            }
        }
    }

    public string DomainPolicyMinimumLengthText =>
        DomainPolicy.IsAvailable
            ? $"Minimum Length: {DomainPolicy.MinimumPasswordLength}"
            : "Minimum Length: (unavailable)";

    public string DomainPolicyComplexityText =>
        DomainPolicy.IsAvailable
            ? $"Complexity: {(DomainPolicy.ComplexityEnabled ? "Enabled" : "Disabled")}"
            : "Complexity: (unavailable)";

    public string PolicyComplianceMessage =>
        !DomainPolicy.IsAvailable
            ? "Policy compliance cannot be confirmed from domain policy metadata."
            : PasswordLength >= DomainPolicy.MinimumPasswordLength
                ? $"✅ Compliant: current length {PasswordLength} meets minimum {DomainPolicy.MinimumPasswordLength}."
                : $"❌ Not compliant: current length {PasswordLength} is below minimum {DomainPolicy.MinimumPasswordLength}.";

    private string _manualPassword = "";
    public string ManualPassword
    {
        get => _manualPassword;
        set
        {
            if (SetProperty(ref _manualPassword, value))
            {
                UpdateRequirementStatus();
            }
        }
    }

    private string _confirmPassword = "";
    public string ConfirmPassword
    {
        get => _confirmPassword;
        set => SetProperty(ref _confirmPassword, value);
    }

    private string _validationError = "";
    public string ValidationError
    {
        get => _validationError;
        set => SetProperty(ref _validationError, value);
    }

    // Requirement status properties
    private bool _hasMinLength;
    public bool HasMinLength
    {
        get => _hasMinLength;
        set => SetProperty(ref _hasMinLength, value);
    }

    private bool _hasUppercase;
    public bool HasUppercase
    {
        get => _hasUppercase;
        set => SetProperty(ref _hasUppercase, value);
    }

    private bool _hasLowercase;
    public bool HasLowercase
    {
        get => _hasLowercase;
        set => SetProperty(ref _hasLowercase, value);
    }

    private bool _hasDigit;
    public bool HasDigit
    {
        get => _hasDigit;
        set => SetProperty(ref _hasDigit, value);
    }

    private bool _hasSpecialChar;
    public bool HasSpecialChar
    {
        get => _hasSpecialChar;
        set => SetProperty(ref _hasSpecialChar, value);
    }

    // Computed colors for requirements
    public string MinLengthColor => HasMinLength ? "#4CAF50" : "#A0A0A0"; // Green if met, gray if not
    public string UppercaseColor => HasUppercase ? "#4CAF50" : "#A0A0A0";
    public string LowercaseColor => HasLowercase ? "#4CAF50" : "#A0A0A0";
    public string DigitColor => HasDigit ? "#4CAF50" : "#A0A0A0";
    public string SpecialCharColor => HasSpecialChar ? "#4CAF50" : "#A0A0A0";

    // Computed text with checkmark/cross
    public string MinLengthText => (HasMinLength ? "✓ " : "✗ ") + $"Minimum {GetRequiredLength()} characters";
    public string UppercaseText => (HasUppercase ? "✓ " : "✗ ") + "At least one uppercase letter (A-Z)";
    public string LowercaseText => (HasLowercase ? "✓ " : "✗ ") + "At least one lowercase letter (a-z)";
    public string DigitText => (HasDigit ? "✓ " : "✗ ") + "At least one digit (0-9)";
    public string SpecialCharText => (HasSpecialChar ? "✓ " : "✗ ") + "At least one special character (!@#%^&*-_=+)";

    public PasswordPreviewWindowViewModel(
        string password,
        int length,
        bool changeAtLogon,
        bool includeSpecialCharacters,
        DomainPasswordPolicyInfo? domainPolicy)
    {
        _generatedPassword = password;
        _passwordLength = length;
        _changePasswordAtLogon = changeAtLogon;
        _includeSpecialCharacters = includeSpecialCharacters;
        _isManualMode = false;
        _domainPolicy = domainPolicy ?? new DomainPasswordPolicyInfo();
        UpdateRequirementStatus();
    }

    public void RegenerateGeneratedPassword()
    {
        GeneratedPassword = GeneratePassword(PasswordLength, IncludeSpecialCharacters);
    }

    /// <summary>
    /// Updates requirement status based on current manual password
    /// </summary>
    private void UpdateRequirementStatus()
    {
        HasMinLength = _manualPassword.Length >= GetRequiredLength();
        HasUppercase = Regex.IsMatch(_manualPassword, "[A-Z]");
        HasLowercase = Regex.IsMatch(_manualPassword, "[a-z]");
        HasDigit = Regex.IsMatch(_manualPassword, "[0-9]");
        HasSpecialChar = Regex.IsMatch(_manualPassword, "[!@#%^&*()\\-_=+\\[\\]{}|;:,.<>?]");

        // Notify computed properties
        OnPropertyChanged(nameof(MinLengthColor));
        OnPropertyChanged(nameof(UppercaseColor));
        OnPropertyChanged(nameof(LowercaseColor));
        OnPropertyChanged(nameof(DigitColor));
        OnPropertyChanged(nameof(SpecialCharColor));
        OnPropertyChanged(nameof(MinLengthText));
        OnPropertyChanged(nameof(UppercaseText));
        OnPropertyChanged(nameof(LowercaseText));
        OnPropertyChanged(nameof(DigitText));
        OnPropertyChanged(nameof(SpecialCharText));
    }

    /// <summary>
    /// Validates password complexity: minimum configured length, uppercase, lowercase, digit, special char
    /// </summary>
    public bool ValidatePassword(string password)
    {
        ValidationError = "";
        int requiredLength = GetRequiredLength();

        if (string.IsNullOrWhiteSpace(password))
        {
            ValidationError = "Password cannot be empty.";
            return false;
        }

        if (password.Length < requiredLength)
        {
            ValidationError = $"Password must be at least {requiredLength} characters (current: {password.Length}).";
            return false;
        }

        if (!Regex.IsMatch(password, "[A-Z]"))
        {
            ValidationError = "Password must contain at least one uppercase letter.";
            return false;
        }

        if (!Regex.IsMatch(password, "[a-z]"))
        {
            ValidationError = "Password must contain at least one lowercase letter.";
            return false;
        }

        if (!Regex.IsMatch(password, "[0-9]"))
        {
            ValidationError = "Password must contain at least one digit.";
            return false;
        }

        if (!Regex.IsMatch(password, "[!@#%^&*()\\-_=+\\[\\]{}|;:,.<>?]"))
        {
            ValidationError = "Password must contain at least one special character (!@#%^&*-_=+).";
            return false;
        }

        return true;
    }

    /// <summary>
    /// Gets the password to use (either generated or manual)
    /// </summary>
    public string GetPasswordToUse()
    {
        return IsManualMode ? ManualPassword : GeneratedPassword;
    }

    private string GeneratePassword(int length, bool includeSpecial)
    {
        int effectiveLength = length <= 0 ? 18 : length;

        const string uppercase = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        const string lowercase = "abcdefghijklmnopqrstuvwxyz";
        const string digits = "0123456789";
        const string special = "!@#%^&*()-_=+[]{}|;:,.<>?";

        string pool = includeSpecial
            ? uppercase + lowercase + digits + special
            : uppercase + lowercase + digits;

        var chars = new List<char>
        {
            uppercase[_random.Next(uppercase.Length)],
            lowercase[_random.Next(lowercase.Length)],
            digits[_random.Next(digits.Length)]
        };

        if (includeSpecial)
        {
            chars.Add(special[_random.Next(special.Length)]);
        }

        while (chars.Count < effectiveLength)
        {
            chars.Add(pool[_random.Next(pool.Length)]);
        }

        return new string(chars.OrderBy(_ => _random.Next()).ToArray());
    }

    private int GetRequiredLength()
    {
        return PasswordLength > 0 ? PasswordLength : 18;
    }
}
