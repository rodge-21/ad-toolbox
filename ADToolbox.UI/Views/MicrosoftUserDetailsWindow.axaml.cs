using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ADToolbox.UI.ViewModels;
using ADToolbox.Core.Models;
using ADToolbox.UI.Views;

namespace ADToolbox.UI.Views;

public partial class MicrosoftUserDetailsWindow : Window
{
    public MicrosoftUserDetailsWindow()
    {
        InitializeComponent();
        KeyDown += MicrosoftUserDetailsWindow_KeyDown;
    }

    private void Close_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private void MicrosoftUserDetailsWindow_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }

    private void GroupsGrid_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is not MicrosoftUserDetailsWindowViewModel vm)
            return;

        if (vm.SelectedGroup is not MicrosoftEntraUserGroupMembershipInfo selectedGroup)
            return;

        vm.OnGroupDoubleClick(selectedGroup);

        var groupDetailsWindow = new MicrosoftGroupDetailsWindow
        {
            DataContext = new MicrosoftGroupDetailsWindowViewModel(vm.GraphSessionContext, selectedGroup)
        };

        groupDetailsWindow.Show(this);
    }

    private void AccountDetailsTab_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MicrosoftUserDetailsWindowViewModel vm)
        {
            vm.SelectAccountDetailsTab();
        }
    }

    private void GroupMembershipsTab_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MicrosoftUserDetailsWindowViewModel vm)
        {
            vm.SelectGroupMembershipsTab();
        }
    }

    private void AssignedDevicesTab_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MicrosoftUserDetailsWindowViewModel vm)
        {
            vm.SelectAssignedDevicesTab();
        }
    }

    private void AssignedDevicesGrid_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is not MicrosoftUserDetailsWindowViewModel vm)
            return;

        if (vm.SelectedAssignedDevice is not MicrosoftEntraUserAssignedDeviceInfo selectedDevice)
            return;

        var deviceInfo = new MicrosoftEntraDeviceInfo
        {
            Id = selectedDevice.ObjectId,
            DisplayName = selectedDevice.DeviceName,
            DeviceId = selectedDevice.DeviceId,
            OperatingSystem = selectedDevice.OperatingSystem,
            TrustType = selectedDevice.JoinType
        };

        var deviceDetailsWindow = new MicrosoftDeviceDetailsWindow
        {
            DataContext = new MicrosoftDeviceDetailsWindowViewModel(vm.GraphSessionContext, deviceInfo)
        };

        deviceDetailsWindow.Show(this);
    }
}
