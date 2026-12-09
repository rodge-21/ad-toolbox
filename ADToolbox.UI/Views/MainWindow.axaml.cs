using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ADToolbox.Core.Models;
using ADToolbox.Core.Services;
using ADToolbox.UI.ViewModels;
using ADToolbox.UI.Models;
using ADToolbox.UI.Services;

namespace ADToolbox.UI.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        KeyDown += MainWindow_KeyDown;
    }

    private void MainWindow_KeyDown(object? sender, KeyEventArgs e)
    {
        // Ctrl+N: New Connection
        if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.N)
        {
            AddConnection_Click(null, null!);
            e.Handled = true;
        }
    }

    private async void Connect_Click(
        object? sender,
        Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
            return;

        if (vm.SelectedConnection is null)
            return;

        if (vm.SelectedMicrosoftTenantProfile is not null)
        {
            await ConnectMicrosoft365TenantAsync(vm, vm.SelectedMicrosoftTenantProfile);
            return;
        }

        if (vm.SelectedAdConnection is null)
            return;

        var connectWindow = new ConnectWindow
        {
            DataContext =
                new ConnectWindowViewModel(
                    vm.SelectedAdConnection)
        };

        var session =
            await connectWindow.ShowDialog<ConnectionSession?>(
                this);

        if (session is not null)
        {
            vm.SetCurrentSession(session);
            
            // Open application window as a regular window
            var appWindow = new ApplicationWindow
            {
                DataContext = new ApplicationWindowViewModel()
            };
            
            if (appWindow.DataContext is ApplicationWindowViewModel appVm)
            {
                appVm.SetSession(session);
            }
            
            // Handle ApplicationWindow closed event
            appWindow.Closed += (s, e) =>
            {
                // When management window closes, show connection manager again
                this.Show();
            };
            
            // Show ApplicationWindow
            appWindow.Show();
            
            // Hide Connection Manager while management window is open
            this.Hide();
        }
    }

    private async void Connections_DoubleTapped(
        object? sender,
        Avalonia.Input.TappedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
            return;

        if (vm.SelectedConnection is null)
            return;

        if (vm.SelectedMicrosoftTenantProfile is not null)
        {
            await ConnectMicrosoft365TenantAsync(vm, vm.SelectedMicrosoftTenantProfile);
            return;
        }

        if (vm.SelectedAdConnection is null)
            return;

        var connectWindow = new ConnectWindow
        {
            DataContext =
                new ConnectWindowViewModel(
                    vm.SelectedAdConnection)
        };

        var session =
            await connectWindow.ShowDialog<ConnectionSession?>(
                this);

        if (session is not null)
        {
            vm.SetCurrentSession(session);
            
            // Open application window as a regular window
            var appWindow = new ApplicationWindow
            {
                DataContext = new ApplicationWindowViewModel()
            };
            
            if (appWindow.DataContext is ApplicationWindowViewModel appVm)
            {
                appVm.SetSession(session);
            }
            
            // Handle ApplicationWindow closed event
            appWindow.Closed += (s, e) =>
            {
                // When management window closes, show connection manager again
                this.Show();
            };
            
            // Show ApplicationWindow
            appWindow.Show();
            
            // Hide Connection Manager while management window is open
            this.Hide();
        }
    }

    private void OpenConnectWindow()
    {
        var window = new ConnectWindow();

        window.ShowDialog(this);
    }

    private async void AddConnection_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
            return;

        var addWindow = new AddConnectionWindow();
        var result = await addWindow.ShowDialog<ConnectionInfo?>(this);

        if (result is null)
            return;

        if (string.Equals(result.ConnectionType, "Microsoft Entra", StringComparison.OrdinalIgnoreCase))
        {
            var tenantId = (result.TenantId ?? string.Empty).Trim();
            var clientId = (result.ClientId ?? string.Empty).Trim();
            var friendlyName = (result.FriendlyName ?? string.Empty).Trim();

            if (string.IsNullOrWhiteSpace(friendlyName))
            {
                friendlyName = !string.IsNullOrWhiteSpace(tenantId)
                    ? tenantId
                    : "Microsoft Entra";
            }

            var tenantProfile = new MicrosoftTenantProfile
            {
                FriendlyName = friendlyName,
                TenantId = tenantId,
                ClientId = clientId
            };

            var existing = vm.MicrosoftTenantProfiles.FirstOrDefault(t =>
                string.Equals(t.TenantId, tenantProfile.TenantId, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(tenantProfile.TenantId));

            if (existing is not null)
            {
                existing.FriendlyName = tenantProfile.FriendlyName;
                existing.ClientId = tenantProfile.ClientId;
            }
            else
            {
                vm.MicrosoftTenantProfiles.Add(tenantProfile);
            }

            await vm.SaveConnections();

            if (!string.IsNullOrWhiteSpace(tenantProfile.TenantId))
            {
                vm.SelectFirstMicrosoftTenant(tenantProfile.TenantId);
            }
            else
            {
                vm.SelectedConnection = vm.ConnectionItems.FirstOrDefault(i => i.MicrosoftTenantProfile == tenantProfile);
            }

            return;
        }

        var name = (result.Name ?? string.Empty).Trim();
        var domain = (result.Domain ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(name))
        {
            name = string.IsNullOrWhiteSpace(domain) ? "AD Connection" : domain;
        }

        var newConnection = new ConnectionProfile
        {
            Name = name,
            Domain = domain
        };

        vm.Connections.Add(newConnection);
        await vm.SaveConnections();
        vm.SelectedConnection = vm.ConnectionItems.FirstOrDefault(i => i.ActiveDirectoryProfile == newConnection);
    }

    private async Task ConnectMicrosoft365TenantAsync(MainWindowViewModel vm, MicrosoftTenantProfile tenantProfile)
    {
        try
        {
            var tenantService = new Microsoft365TenantService();
            var graphSession = await tenantService.AuthenticateAsync(tenantProfile);
            var tenantInfo = await tenantService.ConnectAndLoadTenantInfoAsync(graphSession);

            if (!string.IsNullOrWhiteSpace(tenantInfo.TenantName))
            {
                tenantProfile.FriendlyName = tenantInfo.TenantName;
                await vm.SaveConnections();
            }

            var userSearchWindow = new MicrosoftUserSearchWindow
            {
                DataContext = new MicrosoftUserSearchWindowViewModel(graphSession)
            };
            GraphSessionRegistry.SetActive(graphSession);
            await userSearchWindow.ShowDialog(this);
        }
        catch (Exception ex)
        {
            await ShowErrorAsync("Microsoft 365 Tenant Sign-in Failed", ex.Message);
        }
    }

    private async Task ShowErrorAsync(string title, string message)
    {
        var closeButton = new Button
        {
            Content = "OK",
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
            Width = 80
        };

        var dialog = new Window
        {
            Title = title,
            Width = 420,
            Height = 180,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = message },
                    closeButton
                }
            }
        };

        closeButton.Click += (_, _) => dialog.Close();

        await dialog.ShowDialog(this);
    }
}