using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using ADToolbox.UI.ViewModels;
using ADToolbox.UI.Models;

namespace ADToolbox.UI.Views;

public partial class AddConnectionWindow : Window
{
    public AddConnectionWindow()
    {
        InitializeComponent();
        DataContext = new AddConnectionViewModel();
    }

    private void Add_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not AddConnectionViewModel vm)
            return;

        var displayName = (vm.DisplayName ?? string.Empty).Trim();
        var domainOrTenantId = (vm.DomainOrTenantId ?? string.Empty).Trim();
        var clientId = (vm.ClientId ?? string.Empty).Trim();

        var looksLikeTenantGuid = Guid.TryParse(domainOrTenantId, out _);

        if (looksLikeTenantGuid)
        {
            var friendlyName = string.IsNullOrWhiteSpace(displayName)
                ? domainOrTenantId
                : displayName;

            Close(new ConnectionInfo
            {
                ConnectionType = "Microsoft Entra",
                FriendlyName = friendlyName,
                TenantId = domainOrTenantId,
                ClientId = clientId
            });

            return;
        }

        var name = string.IsNullOrWhiteSpace(displayName)
            ? (!string.IsNullOrWhiteSpace(domainOrTenantId) ? domainOrTenantId : "AD Connection")
            : displayName;

        Close(new ConnectionInfo
        {
            ConnectionType = "Active Directory",
            Name = name,
            Domain = domainOrTenantId
        });
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e)
    {
        Close(null);
    }

    private void TextBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Return)
        {
            Add_Click(null, new RoutedEventArgs());
        }
    }
}
