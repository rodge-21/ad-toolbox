using Avalonia.Controls;
using Avalonia.Interactivity;
using ADToolbox.Core.Models;

namespace ADToolbox.UI.Views;

public partial class TenantInfoWindow : Window
{
    public TenantInfoWindow(Microsoft365TenantInfo tenantInfo)
    {
        InitializeComponent();

        this.FindControl<TextBlock>("TenantNameText")!.Text = tenantInfo.TenantName;
        this.FindControl<TextBlock>("TenantIdText")!.Text = tenantInfo.TenantId;
        this.FindControl<ItemsControl>("DomainsList")!.ItemsSource = tenantInfo.VerifiedDomains;
    }

    private void Close_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
