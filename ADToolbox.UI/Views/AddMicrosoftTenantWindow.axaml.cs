using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using ADToolbox.UI.Models;
using ADToolbox.UI.ViewModels;

namespace ADToolbox.UI.Views;

public partial class AddMicrosoftTenantWindow : Window
{
    public AddMicrosoftTenantWindow()
    {
        InitializeComponent();
        DataContext = new AddMicrosoftTenantViewModel();
    }

    private void Add_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not AddMicrosoftTenantViewModel vm)
            return;

        if (!vm.CanAdd)
            return;

        if (!Guid.TryParse(vm.TenantId?.Trim(), out _))
        {
            ShowValidation("Tenant ID must be a valid GUID.");
            return;
        }

        if (!Guid.TryParse(vm.ClientId?.Trim(), out _))
        {
            ShowValidation("Client ID must be a valid GUID.");
            return;
        }

        Close(new AddMicrosoftTenantInfo
        {
            FriendlyName = vm.FriendlyName.Trim(),
            TenantId = vm.TenantId.Trim(),
            ClientId = vm.ClientId.Trim()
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

    private void ShowValidation(string message)
    {
        var validationText = this.FindControl<TextBlock>("ValidationMessageText");
        if (validationText is null)
            return;

        validationText.Text = message;
        validationText.IsVisible = true;
    }
}
