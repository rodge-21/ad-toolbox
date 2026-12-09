using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using ADToolbox.UI.ViewModels;
using ADToolbox.Core.Models;
using ADToolbox.Core.Services;
using Avalonia.Media;
using ADToolbox.UI.Services;

namespace ADToolbox.UI.Views;

public partial class ManagementWindow : Window
{
    public ManagementWindow()
    {
        InitializeComponent();
        Opened += (_, _) => SessionWindowRegistry.RegisterFromDataContext(this);
    }

    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close_Click(null, new RoutedEventArgs());
        }
    }

    private void MenuButton_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (sender is Button button && button.ContextMenu is not null)
        {
            button.ContextMenu.Open(button);
        }
    }

    private void Close_Click(
        object? sender,
        RoutedEventArgs e)
    {
        // If clone panel is open, just close it (don't close the window)
        if (this.DataContext is ManagementWindowViewModel vm && vm.ShowClonePanel)
        {
            vm.ShowClonePanel = false;
            return;
        }
        
        // Close this window and return to the main search window
        this.Close();
    }

    private async void Unlock_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (DataContext is not ManagementWindowViewModel vm)
            return;

        await vm.UnlockUserFromAdAsync();
    }

    private async void ResetPassword_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (DataContext is not ManagementWindowViewModel vm)
            return;

        if (vm.User?.SamAccountName is null)
            return;

        try
        {
            vm.StatusMessage = "Generating password...";
            vm.StatusColor = Brushes.Yellow;
            var settingsService = new SettingsService();

            // Assume domain is from Session if available, otherwise default length
            int passwordLength = 18;
            string? domain = null;

            // Try to get domain from session using reflection (it's private)
            var sessionField = vm.GetType()
                .GetField("_session", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (sessionField?.GetValue(vm) is ConnectionSession session)
            {
                domain = session.Domain;
                var domainSettings = settingsService.GetDomainSettings(domain);
                passwordLength = domainSettings.GeneratedPasswordLength;
            }

            var domainSettingsForPreview = settingsService.GetDomainSettings(domain ?? "");
            DomainPasswordPolicyInfo policyInfo = new();
            if (sessionField?.GetValue(vm) is ConnectionSession activeSession)
            {
                policyInfo = new DomainPasswordPolicyService().GetDefaultDomainPasswordPolicy(activeSession);
            }

            // Generate password
            string generatedPassword = await vm.GeneratePasswordAsync(passwordLength);

            // Show preview dialog
            var previewWindow = new PasswordPreviewWindow(
                generatedPassword,
                passwordLength,
                vm.ChangePasswordAtLogon,
                domainSettingsForPreview.IncludeSpecialCharacters,
                policyInfo);

            var result = await previewWindow.ShowDialog<bool?>(this);

            // If user confirmed, do the reset
            if (result == true)
            {
                // Update ChangePasswordAtLogon from the dialog's selection
                if (previewWindow.DataContext is PasswordPreviewWindowViewModel previewVm)
                {
                    vm.ChangePasswordAtLogon = previewVm.ChangePasswordAtLogon;
                    // Get the password to use (either generated or manually entered)
                    string passwordToUse = previewVm.GetPasswordToUse();
                    vm.GeneratedPassword = passwordToUse;
                }

                await vm.ResetPasswordCommand.ExecuteAsync(null);
            }
            else
            {
                vm.StatusMessage = "Password reset cancelled.";
                vm.StatusColor = Brushes.White;
            }
        }
        catch (Exception ex)
        {
            vm.StatusMessage = $"✗ Error: {ex.Message}";
            vm.StatusColor = Brushes.OrangeRed;
        }
    }

    private async void CopyPassword_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (DataContext is not ManagementWindowViewModel vm)
            return;

        if (string.IsNullOrEmpty(vm.GeneratedPassword))
            return;

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is not null)
        {
            await clipboard.SetTextAsync(vm.GeneratedPassword);
            
            // Show checkmark feedback
            if (this.FindControl<TextBlock>("CopyFeedback") is TextBlock feedback)
            {
                feedback.IsVisible = true;
                
                // Hide after 1.5 seconds
                _ = Task.Delay(1500).ContinueWith(_ =>
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        feedback.IsVisible = false;
                    });
                });
            }
        }
    }

    private async void CopyUserSummary_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (DataContext is not ManagementWindowViewModel vm)
            return;

        if (vm.User is null)
            return;

        static string FormatValue(string? value)
            => string.IsNullOrWhiteSpace(value) ? "" : value;

        var groupLines = vm.GroupMemberships is { Count: > 0 }
            ? string.Join("\n", vm.GroupMemberships.Select(g => $"- {g}"))
            : "- None loaded";

        var summary =
            $"Display Name: {FormatValue(vm.User.DisplayName)}\n" +
            $"SAM: {FormatValue(vm.User.SamAccountName)}\n" +
            $"UPN: {FormatValue(vm.User.UserPrincipalName)}\n" +
            $"Email: {FormatValue(vm.User.Email)}\n" +
            $"DN: {FormatValue(vm.User.DistinguishedName)}\n" +
            $"Enabled: {vm.User.Enabled}\n" +
            $"Locked: {vm.User.IsAccountLocked}\n\n" +
            $"Group Memberships ({vm.GroupMemberships.Count}):\n" +
            groupLines;

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
            return;

        await clipboard.SetTextAsync(summary);
        vm.StatusMessage = "✅ User summary copied to clipboard.";
        vm.StatusColor = Brushes.LimeGreen;
    }

    private async void Refresh_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (DataContext is not ManagementWindowViewModel vm)
            return;

        await vm.RefreshInfoCommand.ExecuteAsync(null);
    }

    private void CloneUser_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (DataContext is not ManagementWindowViewModel vm)
            return;

        vm.ShowCloneUserPanel();
    }

    private void MoveUser_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (DataContext is not ManagementWindowViewModel vm)
            return;

        if (vm.User is null)
            return;

        // Get session from reflection (it's private in ViewModel)
        var sessionField = vm.GetType()
            .GetField("_session", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var session = sessionField?.GetValue(vm) as ConnectionSession;

        // Get domain from session
        string domain = session?.Domain ?? "";

        if (string.IsNullOrEmpty(domain))
        {
            // Fallback: extract domain from user's UPN or DN
            if (!string.IsNullOrEmpty(vm.User.UserPrincipalName))
            {
                domain = vm.User.UserPrincipalName.Split('@')[1];
            }
        }

        var moveWindow = new MoveUserWindow(
            vm.User.SamAccountName,
            vm.CurrentOU,
            vm.User.DistinguishedName,
            domain,
            session);

        moveWindow.Show(this);
    }

    private async void AddToGroup_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (DataContext is not ManagementWindowViewModel vm)
            return;

        if (vm.User is null)
            return;

        // Get session from reflection
        var sessionField = vm.GetType()
            .GetField("_session", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var session = sessionField?.GetValue(vm) as ConnectionSession;

        if (session is null)
            return;

        // Show Add to Group dialog
        var addToGroupWindow = new AddToGroupWindow(vm.User.SamAccountName, session.Context);
        var result = await addToGroupWindow.ShowDialog<bool?>(this);

        if (result == true)
        {
            vm.StatusMessage = "✓ User successfully added to group!";
            vm.StatusColor = Brushes.LimeGreen;
        }
    }

    private void EnableUser_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (DataContext is not ManagementWindowViewModel vm)
            return;

        if (vm.User is null || !vm.CanEnable)
            return;

        vm.EnableAccountCommand.Execute(null);
    }

    private void DisableUser_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (DataContext is not ManagementWindowViewModel vm)
            return;

        if (vm.User is null || vm.CanEnable)
            return;

        vm.DisableAccountCommand.Execute(null);
    }

    private void BackFromClone_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (DataContext is not ManagementWindowViewModel vm)
            return;

        vm.HideCloneUserPanel();
    }
    private async void ExecuteClone_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (DataContext is not ManagementWindowViewModel vm)
            return;

        if (vm.CloneUserVM is null)
            return;

        // Execute the clone command
        await vm.CloneUserVM.ExecuteCloneCommand.ExecuteAsync(null);
    }

    private async void CopyClonePassword_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (DataContext is not ManagementWindowViewModel vm || vm.CloneUserVM is null)
            return;

        if (!vm.CloneUserVM.CanCopyClonedPassword)
            return;

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
            return;

        await clipboard.SetTextAsync(vm.CloneUserVM.ClonedUserPassword);
        vm.StatusMessage = "✅ Cloned user password copied to clipboard.";
        vm.StatusColor = Brushes.LimeGreen;
    }
}
