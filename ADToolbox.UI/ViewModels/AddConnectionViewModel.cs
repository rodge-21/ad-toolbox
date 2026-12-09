using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ADToolbox.UI.ViewModels;

public partial class AddConnectionViewModel : ObservableObject
{
    [ObservableProperty]
    private string displayName = string.Empty;

    [ObservableProperty]
    private string domainOrTenantId = string.Empty;

    [ObservableProperty]
    private string clientId = string.Empty;

    public bool IsClientIdEnabled => LooksLikeGuid(DomainOrTenantId);

    public bool CanAdd => true;

    partial void OnDomainOrTenantIdChanged(string value)
    {
        if (!IsClientIdEnabled && !string.IsNullOrWhiteSpace(ClientId))
        {
            ClientId = string.Empty;
        }

        OnPropertyChanged(nameof(IsClientIdEnabled));
    }

    private static bool LooksLikeGuid(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;

        return Guid.TryParse(value.Trim(), out _);
    }
}
