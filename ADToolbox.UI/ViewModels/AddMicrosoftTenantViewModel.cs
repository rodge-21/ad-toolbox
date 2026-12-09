using CommunityToolkit.Mvvm.ComponentModel;

namespace ADToolbox.UI.ViewModels;

public partial class AddMicrosoftTenantViewModel : ObservableObject
{
    [ObservableProperty]
    private string friendlyName = string.Empty;

    [ObservableProperty]
    private string tenantId = string.Empty;

    [ObservableProperty]
    private string clientId = string.Empty;

    public bool CanAdd =>
        !string.IsNullOrWhiteSpace(FriendlyName) &&
        !string.IsNullOrWhiteSpace(TenantId) &&
        !string.IsNullOrWhiteSpace(ClientId);

    partial void OnFriendlyNameChanged(string value)
    {
        OnPropertyChanged(nameof(CanAdd));
    }

    partial void OnTenantIdChanged(string value)
    {
        OnPropertyChanged(nameof(CanAdd));
    }

    partial void OnClientIdChanged(string value)
    {
        OnPropertyChanged(nameof(CanAdd));
    }
}
