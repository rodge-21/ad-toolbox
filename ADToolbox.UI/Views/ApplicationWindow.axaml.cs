using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ADToolbox.UI.ViewModels;
using ADToolbox.Core.Models;
using ADToolbox.Core.Services;
using ADToolbox.UI.Services;

namespace ADToolbox.UI.Views;

public partial class ApplicationWindow : Window
{
    private ManagementWindow? _managementWindow;
    private bool _isDisconnecting = false;

    public ApplicationWindow()
    {
        InitializeComponent();
        KeyDown += ApplicationWindow_KeyDown;
        Closing += ApplicationWindow_Closing;
    }

    private void ApplicationWindow_Closing(object? sender, WindowClosingEventArgs e)
    {
        // Only close the app if NOT disconnecting (i.e., user clicked X)
        if (!_isDisconnecting)
        {
            Environment.Exit(0);
        }
    }

    private void ApplicationWindow_KeyDown(object? sender, KeyEventArgs e)
    {
        // Ctrl+S: Open Settings
        if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.S)
        {
            Settings_Click(null, null!);
            e.Handled = true;
        }
        // Ctrl+Q: Disconnect
        else if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.Q)
        {
            Disconnect_Click(null, null!);
            e.Handled = true;
        }
    }

    private void SearchTextBox_KeyDown(object? sender, KeyEventArgs e)
    {
        // Enter key triggers search
        if (e.Key == Key.Return)
        {
            if (DataContext is ApplicationWindowViewModel vm)
            {
                _ = vm.SearchCommand.ExecuteAsync(null);
            }
            e.Handled = true;
        }
    }

    private void Disconnect_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (DataContext is ApplicationWindowViewModel vm)
        {
            SessionSecurityCoordinator.Disconnect(vm.Session, this);
        }

        // Mark as disconnecting so Closing event won't exit the app
        _isDisconnecting = true;
        
        // Close this window to return to Connection Manager
        Close();
    }

    private void Settings_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (DataContext is not ApplicationWindowViewModel vm)
            return;

        var settingsWindow = new SettingsWindow(vm.Domain, vm.Session);
        settingsWindow.ShowDialog(this);
        
        // After settings dialog closes, reload settings in management window
        if (_managementWindow?.DataContext is ManagementWindowViewModel mgmtVm)
        {
            mgmtVm.ReloadSettings();
        }
    }

    private void About_Click(
        object? sender,
        RoutedEventArgs e)
    {
        var aboutWindow = new AboutWindow();
        aboutWindow.ShowDialog(this);
    }

    private async void Search_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (DataContext is not ApplicationWindowViewModel vm)
            return;

        await vm.SearchCommand.ExecuteAsync(null);
    }

    private void Results_DoubleTapped(
        object? sender,
        Avalonia.Input.TappedEventArgs e)
    {
        if (DataContext is not ApplicationWindowViewModel vm)
            return;

        if (vm.SearchResults.Count == 0)
            return;

        // Get the ListBox and its selected item
        if (sender is ListBox listBox && listBox.SelectedItem is UserInfo selectedUser)
        {
            // Open management window with session info
            _managementWindow = new ManagementWindow
            {
                DataContext = new ManagementWindowViewModel(
                    selectedUser,
                    new PasswordResetService(),
                    vm.Session)
            };

            SessionWindowRegistry.Register(_managementWindow, vm.Session);

            _managementWindow.Show();
        }
    }

    private void UserResult_DoubleTapped(
        object? sender,
        Avalonia.Input.TappedEventArgs e)
    {
        if (DataContext is not ApplicationWindowViewModel vm)
            return;

        // Get the Border parent element and find its DataContext (UserInfo)
        if (sender is Border border && border.DataContext is UserInfo selectedUser)
        {
            // Open management window with session info
            _managementWindow = new ManagementWindow
            {
                DataContext = new ManagementWindowViewModel(
                    selectedUser,
                    new PasswordResetService(),
                    vm.Session)
            };

            _managementWindow.Show();
            e.Handled = true;
        }
    }

    private void ComputerResult_DoubleTapped(
        object? sender,
        Avalonia.Input.TappedEventArgs e)
    {
        if (DataContext is not ApplicationWindowViewModel vm)
            return;

        // Get the Border parent element and find its DataContext (ComputerInfo)
        if (sender is Border border && border.DataContext is ComputerInfo selectedComputer)
        {
            // Open computer management window with session info
            var computerManagementWindow = new ComputerManagementWindow
            {
                DataContext = new ComputerManagementWindowViewModel(selectedComputer, vm.Session)
            };

            SessionWindowRegistry.Register(computerManagementWindow, vm.Session);

            computerManagementWindow.Show();
            e.Handled = true;
        }
    }

    private void GroupResult_DoubleTapped(
        object? sender,
        Avalonia.Input.TappedEventArgs e)
    {
        if (DataContext is not ApplicationWindowViewModel vm)
            return;

        // Get the Border parent element and find its DataContext (GroupInfo)
        if (sender is Border border && border.DataContext is GroupInfo selectedGroup)
        {
            // Open group management window with session info
            var groupManagementWindow = new GroupManagementWindow
            {
                DataContext = new GroupManagementWindowViewModel(selectedGroup, vm.Session)
            };

            SessionWindowRegistry.Register(groupManagementWindow, vm.Session);

            groupManagementWindow.Show();
            e.Handled = true;
        }
    }

    private void AdvancedMenu_Click(object? sender, RoutedEventArgs e)
    {
        // Show context menu
        if (sender is Button btn && btn.ContextMenu is ContextMenu menu)
        {
            menu.Open(btn);
        }
    }

    private void BulkImport_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ApplicationWindowViewModel vm)
            return;

        var bulkImportWindow = new BulkImportWindow
        {
            DataContext = new BulkImportWindowViewModel()
        };

        if (bulkImportWindow.DataContext is BulkImportWindowViewModel importVm)
        {
            importVm.SetSession(vm.Session);
        }

        SessionWindowRegistry.Register(bulkImportWindow, vm.Session);

        bulkImportWindow.ShowDialog(this);
    }

    private void LockedOutUsers_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ApplicationWindowViewModel vm)
            return;

        var lockedOutWindow = new LockedOutUsersWindow
        {
            DataContext = new LockedOutUsersWindowViewModel(vm.Session)
        };

        SessionWindowRegistry.Register(lockedOutWindow, vm.Session);

        lockedOutWindow.ShowDialog(this);
    }
}
