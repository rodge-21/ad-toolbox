using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using ADToolbox.UI.ViewModels;
using ADToolbox.Core.Models;
using ADToolbox.Core.Services;
using ADToolbox.UI.Services;

namespace ADToolbox.UI.Views;

public partial class ComputerManagementWindow : Window
{
    public ComputerManagementWindow()
    {
        InitializeComponent();
        Opened += ComputerManagementWindow_Opened;
    }

    private async void ComputerManagementWindow_Opened(object? sender, EventArgs e)
    {
        SessionWindowRegistry.RegisterFromDataContext(this);

        if (DataContext is not ComputerManagementWindowViewModel vm)
            return;

        await vm.RefreshComputerInfoAsync();
    }

    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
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

    private async void Refresh_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (DataContext is not ComputerManagementWindowViewModel vm)
            return;

        await vm.RefreshComputerInfoAsync();
    }

    private void MoveComputer_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (DataContext is not ComputerManagementWindowViewModel vm)
            return;

        if (vm.Computer is null)
            return;

        // Get session from reflection (it's private in ViewModel)
        var sessionField = vm.GetType()
            .GetField("_session", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var session = sessionField?.GetValue(vm) as ConnectionSession;

        // Get domain from session
        string domain = session?.Domain ?? "";

        if (string.IsNullOrEmpty(domain))
        {
            // Fallback: extract domain from computer's DN
            if (!string.IsNullOrEmpty(vm.Computer.DistinguishedName))
            {
                // Extract DC components from DN to reconstruct domain
                var dcMatches = System.Text.RegularExpressions.Regex.Matches(
                    vm.Computer.DistinguishedName, 
                    @"DC=([^,]+)", 
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                
                if (dcMatches.Count > 0)
                {
                    domain = string.Join(".", 
                        dcMatches.Cast<System.Text.RegularExpressions.Match>()
                            .Select(m => m.Groups[1].Value));
                }
            }
        }

        var moveWindow = new MoveUserWindow(
            vm.Computer.SamAccountName,
            vm.CurrentOU,
            vm.Computer.DistinguishedName,
            domain,
            session,
            "Computer");

        SessionWindowRegistry.Register(moveWindow, session);

        moveWindow.Show(this);
    }

    private async void EnableComputer_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (DataContext is not ComputerManagementWindowViewModel vm)
            return;

        if (vm.Computer is null || !vm.CanEnable)
            return;

        await vm.EnableComputerCommand.ExecuteAsync(null);
    }

    private async void DisableComputer_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (DataContext is not ComputerManagementWindowViewModel vm)
            return;

        if (vm.Computer is null || !vm.CanDisable)
            return;

        await vm.DisableComputerCommand.ExecuteAsync(null);
    }
}
