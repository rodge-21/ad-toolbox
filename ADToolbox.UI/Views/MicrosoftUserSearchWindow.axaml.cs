using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ADToolbox.Core.Models;
using ADToolbox.Core.Interfaces;
using ADToolbox.Core.Services;
using ADToolbox.UI.Services;
using ADToolbox.UI.ViewModels;

namespace ADToolbox.UI.Views;

public partial class MicrosoftUserSearchWindow : Window
{
    private readonly IGraphAuthenticationService _graphAuthenticationService;
    private readonly List<Window> _childWindows = [];
    private bool _isDisconnecting;
    private bool _sessionTerminated;

    public MicrosoftUserSearchWindow()
        : this(new GraphAuthenticationService())
    {
    }

    public MicrosoftUserSearchWindow(IGraphAuthenticationService graphAuthenticationService)
    {
        _graphAuthenticationService = graphAuthenticationService;
        InitializeComponent();
        Closing += MicrosoftUserSearchWindow_Closing;
        KeyDown += MicrosoftUserSearchWindow_KeyDown;
    }

    private async void SearchBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Return && DataContext is MicrosoftUserSearchWindowViewModel vm)
        {
            await vm.SearchCommand.ExecuteAsync(null);
            e.Handled = true;
        }
    }

    private async void Disconnect_Click(object? sender, RoutedEventArgs e)
    {
        await DisconnectAndCloseAsync();
    }

    private void UsersGrid_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is not MicrosoftUserSearchWindowViewModel vm)
            return;

        if (vm.SelectedUser is not MicrosoftEntraUserInfo selectedUser)
            return;

        var detailsWindow = new MicrosoftUserDetailsWindow
        {
            DataContext = new MicrosoftUserDetailsWindowViewModel(vm.GraphSessionContext, selectedUser)
        };

        TrackChildWindow(detailsWindow);
        detailsWindow.Show(this);
    }

    private void GroupsGrid_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is not MicrosoftUserSearchWindowViewModel vm)
            return;

        if (vm.SelectedGroup is not MicrosoftEntraGroupInfo selectedGroup)
            return;

        var groupForDetails = new MicrosoftEntraUserGroupMembershipInfo
        {
            GroupId = selectedGroup.GroupId,
            GroupName = selectedGroup.GroupName,
            GroupType = selectedGroup.GroupType
        };

        var detailsWindow = new MicrosoftGroupDetailsWindow
        {
            DataContext = new MicrosoftGroupDetailsWindowViewModel(vm.GraphSessionContext, groupForDetails)
        };

        TrackChildWindow(detailsWindow);
        detailsWindow.Show(this);
    }

    private void DevicesGrid_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is not MicrosoftUserSearchWindowViewModel vm)
            return;

        if (vm.SelectedDevice is not MicrosoftEntraDeviceInfo selectedDevice)
            return;

        var detailsWindow = new MicrosoftDeviceDetailsWindow
        {
            DataContext = new MicrosoftDeviceDetailsWindowViewModel(vm.GraphSessionContext, selectedDevice)
        };

        TrackChildWindow(detailsWindow);
        detailsWindow.Show(this);
    }

    private void CreateUser_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MicrosoftUserSearchWindowViewModel vm)
            return;

        var createWindow = new MicrosoftCreateUserWindow
        {
            DataContext = new MicrosoftCreateUserWindowViewModel(vm.GraphSessionContext)
        };

        TrackChildWindow(createWindow);
        createWindow.Show(this);
    }

    private void CreateGroup_Click(object? sender, RoutedEventArgs e)
    {
        ShowInfoWindow(
            "Create Group",
            "Create Group workflow is next on the Entra roadmap and will be added in a dedicated window.");
    }

    private void BulkImportUsers_Click(object? sender, RoutedEventArgs e)
    {
        ShowInfoWindow(
            "Bulk Import Users",
            "Bulk Import Users workflow is planned and will be added after Create Group.");
    }

    private void Settings_Click(object? sender, RoutedEventArgs e)
    {
        ShowInfoWindow(
            "Entra Settings",
            "Entra settings panel is planned. Connection profile settings remain available from Connection Manager.");
    }

    private async void Refresh_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MicrosoftUserSearchWindowViewModel vm)
            return;

        await vm.RefreshSelectedTypeAsync();
    }

    private void ActionsMenuButton_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.ContextMenu is ContextMenu menu)
        {
            menu.Open(button);
        }
    }

    private void ShowInfoWindow(string title, string message)
    {
        var infoWindow = new Window
        {
            Width = 520,
            Height = 200,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Title = title,
            Content = new TextBlock
            {
                Text = message,
                Margin = new Avalonia.Thickness(16),
                TextWrapping = Avalonia.Media.TextWrapping.Wrap
            }
        };

        infoWindow.Show(this);
    }

    private async void MicrosoftUserSearchWindow_Closing(object? sender, WindowClosingEventArgs e)
    {
        if (_sessionTerminated || _isDisconnecting)
        {
            return;
        }

        e.Cancel = true;
        await DisconnectAndCloseAsync();
    }

    private void MicrosoftUserSearchWindow_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
        }
    }

    private async Task DisconnectAndCloseAsync()
    {
        if (_isDisconnecting)
        {
            return;
        }

        _isDisconnecting = true;
        try
        {
            CloseChildWindows();

            if (DataContext is MicrosoftUserSearchWindowViewModel vm)
            {
                vm.ClearForDisconnect();
                await _graphAuthenticationService.ClearCachedAuthenticationStateAsync(vm.GraphSessionContext);
                GraphSessionRegistry.ClearIfCurrent(vm.GraphSessionContext);
                vm.GraphSessionContext.Dispose();
            }

            _sessionTerminated = true;
            Close();
        }
        finally
        {
            _isDisconnecting = false;
        }
    }

    private void TrackChildWindow(Window childWindow)
    {
        _childWindows.Add(childWindow);
        childWindow.Closed += ChildWindow_Closed;
    }

    private void ChildWindow_Closed(object? sender, EventArgs e)
    {
        if (sender is not Window childWindow)
        {
            return;
        }

        childWindow.Closed -= ChildWindow_Closed;
        _childWindows.Remove(childWindow);
    }

    private void CloseChildWindows()
    {
        foreach (var childWindow in _childWindows.ToList())
        {
            childWindow.Closed -= ChildWindow_Closed;
            childWindow.Close();
        }

        _childWindows.Clear();
    }
}
