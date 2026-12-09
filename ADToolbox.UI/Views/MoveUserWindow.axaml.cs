using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ADToolbox.UI.ViewModels;
using ADToolbox.Core.Services;
using ADToolbox.Core.Models;
using ADToolbox.UI.Services;

namespace ADToolbox.UI.Views;

public partial class MoveUserWindow : Window
{
    private readonly string _objectType;

    public MoveUserWindow()
    {
        InitializeComponent();
        KeyDown += Window_KeyDown;
        Opened += (_, _) => SessionWindowRegistry.RegisterFromDataContext(this);
        _objectType = "User";
    }

    public MoveUserWindow(
        string username,
        string currentOU,
        string objectDN,
        string domain,
        ConnectionSession? session = null,
        string objectType = "User")
    {
        InitializeComponent();
        KeyDown += Window_KeyDown;
        Opened += (_, _) => SessionWindowRegistry.RegisterFromDataContext(this);
        _objectType = string.IsNullOrWhiteSpace(objectType) ? "User" : objectType;

        DataContext = new MoveUserWindowViewModel(
            username,
            currentOU,
            objectDN,
            domain,
            session);
    }

    private void SelectOU_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (sender is not Button button)
        {
            Console.WriteLine("[SelectOU_Click] Sender is not a Button!");
            return;
        }

        if (button.Tag is not string dn)
        {
            Console.WriteLine("[SelectOU_Click] Button.Tag is not a string!");
            return;
        }

        if (DataContext is not MoveUserWindowViewModel vm)
        {
            Console.WriteLine("[SelectOU_Click] DataContext is not MoveUserWindowViewModel!");
            return;
        }

        Console.WriteLine($"[SelectOU_Click] Looking for OU with DN: {dn}");

        // Find the OU from either search results or all OUs
        OrganizationalUnit? selected = null;
        
        // First check search results (when searching)
        Console.WriteLine($"[SelectOU_Click] Searching in SearchResults ({vm.SearchResults.Count} items)");
        foreach (var ou in vm.SearchResults)
        {
            if (ou.DistinguishedName == dn)
            {
                selected = ou;
                Console.WriteLine($"[SelectOU_Click] Found in SearchResults: {selected.DisplayPath}");
                break;
            }
        }

        // If not found in search results, check all OUs (when browsing)
        if (selected is null)
        {
            Console.WriteLine($"[SelectOU_Click] Not found in SearchResults, checking AllOUs ({vm.AllOUs.Count} items)");
            foreach (var ou in vm.AllOUs)
            {
                if (ou.DistinguishedName == dn)
                {
                    selected = ou;
                    Console.WriteLine($"[SelectOU_Click] Found in AllOUs: {selected.DisplayPath}");
                    break;
                }
            }
        }

        // Set the selected OU
        if (selected is not null)
        {
            Console.WriteLine($"[SelectOU_Click] Setting SelectedOU to: {selected.DisplayPath}");
            Console.WriteLine($"[SelectOU_Click] Before: TargetOU='{vm.TargetOU}'");
            vm.SelectedOU = selected;
            Console.WriteLine($"[SelectOU_Click] After: TargetOU='{vm.TargetOU}'");
        }
        else
        {
            Console.WriteLine($"[SelectOU_Click] FAILED: Could not find OU with DN: {dn}");
        }
    }

    private async void SelectOU_DoubleClick(
        object? sender,
        Avalonia.Input.TappedEventArgs e)
    {
        // When double-click on Button, get the OU from the Button's DataContext
        if (sender is not Control control)
            return;

        if (control.DataContext is not OrganizationalUnit ou)
            return;

        if (DataContext is not MoveUserWindowViewModel vm)
            return;

        Console.WriteLine($"[SelectOU_DoubleClick] Double-clicked OU: {ou.DisplayPath}");

        // Set the selected OU (which populates Target OU field)
        vm.SelectedOU = ou;
        Console.WriteLine($"[SelectOU_DoubleClick] SelectedOU set, TargetOU='{vm.TargetOU}'");
        
        // Trigger move operation immediately
        Console.WriteLine($"[SelectOU_DoubleClick] Triggering move operation...");
        Move_Click(null, new RoutedEventArgs());
    }

    private async void Move_Click(
        object? sender,
        RoutedEventArgs e)
    {
        Console.WriteLine($"[Move_Click] STARTED");
        
        if (DataContext is not MoveUserWindowViewModel vm)
        {
            Console.WriteLine($"[Move_Click] DataContext is not MoveUserWindowViewModel!");
            return;
        }

        Console.WriteLine($"[Move_Click] TargetOU='{vm.TargetOU}'");
        Console.WriteLine($"[Move_Click] TargetOUDisplay='{vm.TargetOUDisplay}'");
        Console.WriteLine($"[Move_Click] SelectedOU='{vm.SelectedOU?.DisplayPath}'");

        // Validate selection first
        if (string.IsNullOrWhiteSpace(vm.TargetOU))
        {
            Console.WriteLine($"[Move_Click] FAILED: TargetOU is empty/whitespace!");
            vm.StatusMessage = "Please select a target OU first.";
            vm.StatusColor = Avalonia.Media.Brushes.OrangeRed;
            return;
        }

        Console.WriteLine($"[Move_Click] TargetOU validated, showing confirmation dialog...");

        // Show confirmation dialog
        var confirmDialog = new ConfirmMoveWindow
        {
            DataContext = new ConfirmMoveWindowViewModel(
                vm.Username,
                vm.CurrentOU,
                vm.TargetOU,
                _objectType)  // Pass full DN instead of display name
        };

        Console.WriteLine($"[Move_Click] Confirmation dialog created");
        var result = await confirmDialog.ShowDialog<bool>(this);
        Console.WriteLine($"[Move_Click] Dialog closed, result={result}");

        // Only proceed if user confirmed
        if (result)
        {
            Console.WriteLine($"[Move_Click] User confirmed, executing move...");
            await vm.MoveUserCommand.ExecuteAsync(null);
            Console.WriteLine($"[Move_Click] Move completed");
        }
        else
        {
            Console.WriteLine($"[Move_Click] User cancelled");
        }
    }

    private void Cancel_Click(
        object? sender,
        RoutedEventArgs e)
    {
        Close();
    }

    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }
}
