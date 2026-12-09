using ADToolbox.Core.Models;
using System;
using System.Runtime.InteropServices;

namespace ADToolbox.UI.ViewModels;

public partial class ConnectWindowViewModel : ViewModelBase
{
    private string _username = "";
    private string _password = "";
    private string _status = "Ready";
    private bool _isAuthenticating = false;

    public string ConnectionName { get; }

    public string Domain { get; }

    public string Username
    {
        get => _username;
        set
        {
            if (SetProperty(ref _username, value))
            {
                OnPropertyChanged(nameof(CanConnect));
            }
        }
    }

    public string Password
    {
        get => _password;
        set
        {
            if (SetProperty(ref _password, value))
            {
                OnPropertyChanged(nameof(CanConnect));
            }
        }
    }

    public bool CanConnect =>
        !string.IsNullOrWhiteSpace(Username) &&
        !string.IsNullOrWhiteSpace(Password) &&
        !IsAuthenticating;

    public string Status
    {
        get => _status;
        set => SetProperty(ref _status, value);
    }

    public bool IsAuthenticating
    {
        get => _isAuthenticating;
        set
        {
            if (SetProperty(ref _isAuthenticating, value))
            {
                OnPropertyChanged(nameof(CanConnect));
            }
        }
    }

    private bool _rememberCredentials = false;

    public bool RememberCredentials
    {
        get => _rememberCredentials;
        set => SetProperty(ref _rememberCredentials, value);
    }

    public ConnectWindowViewModel(ConnectionProfile profile)
    {
        ConnectionName = profile.Name;
        Domain = profile.Domain;

        // Try to load saved credentials from Windows Credential Manager
        LoadSavedCredentials();
    }

    /// <summary>
    /// Load credentials from Windows Credential Manager if they exist for this domain.
    /// </summary>
    private void LoadSavedCredentials()
    {
        try
        {
            var credentialKey = $"ADToolbox_{Domain}";
            
            if (TryGetCredential(credentialKey, out string? username, out string? password))
            {
                Username = username ?? "";
                Password = password ?? "";
                RememberCredentials = true;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[CredMgr] Error loading saved credentials: {ex.Message}");
        }
    }

    /// <summary>
    /// Save credentials to Windows Credential Manager.
    /// </summary>
    public void SaveCredentials()
    {
        if (!RememberCredentials || string.IsNullOrEmpty(Username) || string.IsNullOrEmpty(Password))
            return;

        try
        {
            var credentialKey = $"ADToolbox_{Domain}";
            SaveCredential(credentialKey, Username, Password);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error saving credentials: {ex.Message}");
        }
    }

    /// <summary>
    /// Clear saved credentials from Windows Credential Manager.
    /// </summary>
    public void ClearSavedCredentials()
    {
        try
        {
            var credentialKey = $"ADToolbox_{Domain}";
            DeleteCredential(credentialKey);
            RememberCredentials = false;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error clearing saved credentials: {ex.Message}");
        }
    }

    // Windows Credential Manager P/Invoke methods
    [DllImport("Advapi32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern bool CredWrite(ref CREDENTIAL Credential, uint Flags);

    [DllImport("Advapi32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern bool CredRead(string target, uint type, uint reservedFlag, out IntPtr Credential);

    [DllImport("Advapi32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern bool CredDelete(string target, uint type, uint flags);

    [DllImport("ole32.dll", SetLastError = true)]
    private static extern void CoTaskMemFree(IntPtr ptr);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct CREDENTIAL
    {
        public uint Flags;
        public uint Type;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string TargetName;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string TargetAlias;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string UserName;
    }

    private bool TryGetCredential(string target, out string? username, out string? password)
    {
        username = null;
        password = null;

        try
        {
            if (!CredRead(target, 1, 0, out IntPtr credPtr))
            {
                return false;
            }

            CREDENTIAL credential = Marshal.PtrToStructure<CREDENTIAL>(credPtr);
            username = credential.UserName;

            if (credential.CredentialBlobSize > 0)
            {
                byte[] blobBytes = new byte[credential.CredentialBlobSize];
                Marshal.Copy(credential.CredentialBlob, blobBytes, 0, (int)credential.CredentialBlobSize);
                password = System.Text.Encoding.Unicode.GetString(blobBytes);
            }

            CoTaskMemFree(credPtr);
            return true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[CredRead] Exception: {ex.Message}");
            return false;
        }
    }

    private void SaveCredential(string target, string username, string password)
    {
        try
        {
            byte[] passwordBytes = System.Text.Encoding.Unicode.GetBytes(password);
            IntPtr passwordPtr = Marshal.AllocCoTaskMem(passwordBytes.Length);
            Marshal.Copy(passwordBytes, 0, passwordPtr, passwordBytes.Length);

            CREDENTIAL credential = new CREDENTIAL
            {
                Flags = 0,
                Type = 1, // CRED_TYPE_GENERIC
                TargetName = target,
                CredentialBlobSize = (uint)passwordBytes.Length,
                CredentialBlob = passwordPtr,
                Persist = 2, // CRED_PERSIST_LOCAL_MACHINE
                UserName = username
            };

            if (!CredWrite(ref credential, 0))
            {
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            }

            CoTaskMemFree(passwordPtr);
        }
        catch (Exception ex)
        {
            throw new Exception($"Failed to save credential: {ex.Message}", ex);
        }
    }

    private void DeleteCredential(string target)
    {
        try
        {
            if (!CredDelete(target, 1, 0))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        catch (Exception ex)
        {
            throw new Exception($"Failed to delete credential: {ex.Message}", ex);
        }
    }
}