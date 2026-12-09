using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using ADToolbox.Core.Services;
using ADToolbox.UI.ViewModels;
using System.DirectoryServices;
using System.DirectoryServices.AccountManagement;
using Avalonia.Input;
using ADToolbox.Core.Models;


namespace ADToolbox.UI.Views;

public partial class ConnectWindow : Window
{
    private const bool WaitForWarmupCompletionExperiment = false;
    private readonly AdAuthenticationService
        _authenticationService = new();
    private readonly SettingsService _settingsService = new();
    private static readonly string TimingLogFilePath = Path.Combine(Path.GetTempPath(), "ADToolbox_Timing.txt");
    


    // P/Invoke to check CAPS LOCK state
    [DllImport("user32.dll")]
    private static extern short GetKeyState(int vKey);
    private const int VK_CAPITAL = 0x14;

    private bool IsCapsLockOn()
    {
        return (GetKeyState(VK_CAPITAL) & 0x0001) != 0;
    }

    public ConnectWindow()
    {
        InitializeComponent();
        
        KeyDown += ConnectWindow_KeyDown;
        
        // Load username when the window is fully loaded
        this.Loaded += async (s, e) =>
        {
            try
            {
                string debugLog = $"[{DateTime.Now:HH:mm:ss.fff}] ConnectWindow.Loaded event fired\n";
                
                if (this.FindControl<TextBox>("PasswordBox") is TextBox passwordBox)
                {
                    passwordBox.GotFocus += PasswordBox_GotFocus;
                    passwordBox.LostFocus += PasswordBox_LostFocus;
                    debugLog += $"[DEBUG] PasswordBox found and handlers attached\n";
                }
                else
                {
                    debugLog += $"[WARNING] PasswordBox not found\n";
                }
                
                // Load last username for this domain
                if (this.DataContext is ConnectWindowViewModel vm)
                {
                    debugLog += $"[DEBUG] DataContext found: Domain='{vm.Domain}', Username='{vm.Username}'\n";
                    var lastUsername = _settingsService.GetLastUsername(vm.Domain);
                    debugLog += $"[DEBUG] Retrieved from settings: '{lastUsername}'\n";
                    
                    if (!string.IsNullOrEmpty(lastUsername))
                    {
                        vm.Username = lastUsername;
                        debugLog += $"✓ LOADED: {vm.Domain} -> {lastUsername}\n";
                    }
                    else
                    {
                        debugLog += $"✗ NO USERNAME FOUND for domain: {vm.Domain}\n";
                    }
                }
                else
                {
                    debugLog += $"[ERROR] DataContext is NULL or not ConnectWindowViewModel. Type: {this.DataContext?.GetType().Name ?? "null"}\n";
                }
                
                // Write to file for debugging
                string logPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ADToolbox", "debug.log");
                File.AppendAllText(logPath, debugLog);
                Console.WriteLine(debugLog);
            }
            catch (Exception ex)
            {
                string errorLog = $"[EXCEPTION] Error in Loaded event: {ex.Message}\n[STACK TRACE] {ex.StackTrace}\n";
                try
                {
                    string logPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ADToolbox", "debug.log");
                    File.AppendAllText(logPath, errorLog);
                }
                catch { }
                Console.WriteLine(errorLog);
            }
        };
    }



    private void PasswordBox_GotFocus(object? sender, RoutedEventArgs e)
    {
        if (this.FindControl<Border>("CapsLockWarningBorder") is Border warning)
        {
            warning.IsVisible = IsCapsLockOn();
        }
    }

    private void PasswordBox_LostFocus(object? sender, RoutedEventArgs e)
    {
        // Hide warning when password box loses focus
        if (this.FindControl<Border>("CapsLockWarningBorder") is Border warning)
        {
            warning.IsVisible = false;
        }
    }
    private void ConnectWindow_KeyDown(
    object? sender,
    KeyEventArgs e)
{
    if (e.Key != Key.Enter)
        return;

    if (DataContext is not ConnectWindowViewModel vm)
        return;

    if (!vm.CanConnect)
        return;

    Connect_Click(sender, null!);
}

    private void Password_KeyDown(
        object? sender,
        KeyEventArgs e)
    {
        // Check CAPS LOCK state and show/hide warning
        if (this.FindControl<TextBlock>("CapsLockWarning") is TextBlock warning)
        {
            warning.IsVisible = IsCapsLockOn();
        }
    }

    private async void Connect_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (DataContext is not ConnectWindowViewModel vm)
            return;

        if (!vm.CanConnect)
            return;

        vm.IsAuthenticating = true;
        vm.Status = "Authenticating....Please wait.";

        try
        {
            bool isValid =
                await Task.Run(
                    () =>
                        _authenticationService.ValidateCredentials(
                            vm.Domain,
                            vm.Username,
                            vm.Password));

            if (!isValid)
            {
                // Check if account might be locked
                var searchService = new AdUserSearchService();
                try
                {
                    var user = await Task.Run(() =>
                        searchService.FindUser(null, vm.Username));
                    
                    if (user != null)
                    {
                        // Check for common locked conditions
                        if (!user.Enabled)
                        {
                            vm.Status = "Account is disabled. Contact your administrator.";
                        }
                        else
                        {
                            // Try to check lock status via search result
                            vm.Status = "Authentication failed. Check the username and password, or try again later if account is locked.";
                        }
                    }
                    else
                    {
                        vm.Status = "User not found. Check the username.";
                    }
                }
                catch
                {
                    vm.Status = "Authentication failed. Check the username and password.";
                }

                vm.IsAuthenticating = false;
                return;
            }

            vm.Status = "Authentication successful.";

            var session =
                new ConnectionSession(
                    vm.Domain,
                    vm.Username,
                    vm.Password);

            var passwordPolicyService = new DomainPasswordPolicyService();
            var policyInfo = passwordPolicyService.GetDefaultDomainPasswordPolicy(session);
            if (policyInfo.IsAvailable)
            {
                _settingsService.EnsureDomainSettingsInitializedFromPolicy(
                    vm.Domain,
                    policyInfo.MinimumPasswordLength);
            }

            // Save this username for next time
            _settingsService.SaveLastUsername(vm.Domain, vm.Username);

            // Save credentials to Windows Credential Manager if "Remember me" is checked
            vm.SaveCredentials();

            // Warm up AD in the background - both PrincipalSearcher and DirectoryEntry/DirectorySearcher
            PostAuthWarmupState.MarkWarmupBegin();
            if (WaitForWarmupCompletionExperiment)
            {
                var warmupDurationMs = await Task.Run(() => RunPostAuthWarmup(session, vm.Username));
                AppendTimingLogSafe($"[WARMUP_AWAITED] UTC={DateTime.UtcNow:O} ElapsedMs={warmupDurationMs}");
            }
            else
            {
                _ = Task.Run(() => RunPostAuthWarmup(session, vm.Username));
            }

            Close(session);
        }
        catch (Exception ex)
        {
            vm.Status = ex.Message;
            vm.IsAuthenticating = false;
        }
    }

    private static long RunPostAuthWarmup(ConnectionSession session, string username)
    {
        var warmupTimer = System.Diagnostics.Stopwatch.StartNew();
        AppendTimingLogSafe($"[WARMUP_BEGIN] UTC={DateTime.UtcNow:O}");

        try
        {
            // Warmup 1 experiment: exact identity lookup for user search path
            var findOneTimer = System.Diagnostics.Stopwatch.StartNew();
            using var user = UserPrincipal.FindByIdentity(
                session.Context,
                IdentityType.SamAccountName,
                username);
            findOneTimer.Stop();

            AppendTimingLogSafe($"[WARMUP_FINDONE_COMPLETED] UTC={DateTime.UtcNow:O} ElapsedMs={findOneTimer.ElapsedMilliseconds}");
            Console.WriteLine("[WARMUP] PrincipalSearcher warmed up successfully");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[WARMUP] PrincipalSearcher warmup failed: {ex.Message}");
            AppendTimingLogSafe($"[WARMUP_FINDONE_COMPLETED] UTC={DateTime.UtcNow:O} Failed=true ErrorType={ex.GetType().Name}");
        }

        try
        {
            // Warmup 2: Pre-load ALL OUs and cache them
            var ouService = new OrganizationalUnitService();
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            var allOUs = ouService.GetAllOUsAsync(session.Context, session.Username, session.GetPassword()).Result;
            stopwatch.Stop();

            AppendTimingLogSafe($"[WARMUP_OU_COMPLETED] UTC={DateTime.UtcNow:O} ElapsedMs={stopwatch.ElapsedMilliseconds} Count={allOUs.Count}");
            Console.WriteLine($"[WARMUP] Pre-loaded and cached {allOUs.Count} OUs in {stopwatch.ElapsedMilliseconds}ms");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[WARMUP] OU pre-load warmup failed: {ex.Message}");
            AppendTimingLogSafe($"[WARMUP_OU_COMPLETED] UTC={DateTime.UtcNow:O} Failed=true ErrorType={ex.GetType().Name}");
        }
        finally
        {
            warmupTimer.Stop();
            PostAuthWarmupState.MarkWarmupCompleted();
            AppendTimingLogSafe($"[WARMUP_COMPLETED] UTC={DateTime.UtcNow:O} ElapsedMs={warmupTimer.ElapsedMilliseconds}");
        }

        return warmupTimer.ElapsedMilliseconds;
    }

    private void Cancel_Click(
        object? sender,
        RoutedEventArgs e)
    {
        Close(null);
    }

    private static void AppendTimingLogSafe(string line)
    {
        try
        {
            File.AppendAllText(TimingLogFilePath, line + Environment.NewLine);
        }
        catch
        {
            // Best-effort diagnostics only.
        }
    }

    private void ForgetCredentials_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (DataContext is not ConnectWindowViewModel vm)
            return;

        try
        {
            vm.ClearSavedCredentials();
            vm.Status = "Saved credentials have been removed.";
        }
        catch (Exception ex)
        {
            vm.Status = $"Error removing credentials: {ex.Message}";
        }
    }
}