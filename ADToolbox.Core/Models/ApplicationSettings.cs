using CommunityToolkit.Mvvm.ComponentModel;

namespace ADToolbox.Core.Models;

public class ApplicationSettings
{
    public Dictionary<string, DomainSettings> DomainSettings { get; set; } = new();
    public DomainSettings DefaultSettings { get; set; } = new();
    public Dictionary<string, string> LastUsernames { get; set; } = new();
}

public partial class DomainSettings : ObservableObject
{
    [ObservableProperty]
    private string domain = "";

    [ObservableProperty]
    private bool changePasswordAtLogonDefault = true;

    [ObservableProperty]
    private int generatedPasswordLength = 18;

    [ObservableProperty]
    private bool includeSpecialCharacters = true;

    [ObservableProperty]
    private string? lastModified;
}
