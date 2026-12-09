using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ADToolbox.Core.Models;
using ADToolbox.UI.ViewModels;

namespace ADToolbox.UI.Views;

public partial class PasswordPreviewWindow : Window
{
    public PasswordPreviewWindow()
    {
        InitializeComponent();
        KeyDown += Window_KeyDown;
    }

    public PasswordPreviewWindow(
        string generatedPassword,
        int passwordLength,
        bool changeAtLogon,
        bool includeSpecialCharacters,
        DomainPasswordPolicyInfo? domainPolicy) : this()
    {
        KeyDown += Window_KeyDown;
        DataContext = new PasswordPreviewWindowViewModel(
            generatedPassword,
            passwordLength,
            changeAtLogon,
            includeSpecialCharacters,
            domainPolicy);
    }

    private void GenerateNewPassword_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PasswordPreviewWindowViewModel vm)
        {
            vm.RegenerateGeneratedPassword();
            vm.ValidationError = "";
        }
    }

    private void Confirm_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PasswordPreviewWindowViewModel vm)
        {
            // If manual mode, validate before confirming
            if (vm.IsManualMode)
            {
                // Validate password complexity
                if (!vm.ValidatePassword(vm.ManualPassword))
                {
                    return;
                }

                // Validate passwords match
                if (vm.ManualPassword != vm.ConfirmPassword)
                {
                    vm.ValidationError = "Passwords do not match.";
                    return;
                }
            }

            Close(true); // Return true = confirmed
        }
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e)
    {
        Close(false); // Return false = cancelled
    }

    private void ManualPassword_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PasswordPreviewWindowViewModel vm)
        {
            vm.IsManualMode = !vm.IsManualMode;
            vm.ValidationError = "";
            vm.ManualPassword = "";
            vm.ConfirmPassword = "";
        }
    }

    /// <summary>
    /// Gets the password that should be used (generated or manual)
    /// </summary>
    public string GetPasswordToUse()
    {
        if (DataContext is PasswordPreviewWindowViewModel vm)
        {
            return vm.GetPasswordToUse();
        }
        return "";
    }

    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close(false);
        }
    }
}
