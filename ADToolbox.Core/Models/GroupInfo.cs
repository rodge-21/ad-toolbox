using System;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ADToolbox.Core.Models;

public partial class GroupInfo : ObservableObject
{
    [ObservableProperty]
    private string displayName = string.Empty;

    [ObservableProperty]
    private string samAccountName = string.Empty;

    [ObservableProperty]
    private string distinguishedName = string.Empty;

    [ObservableProperty]
    private string description = string.Empty;

    [ObservableProperty]
    private int memberCount;

    [ObservableProperty]
    private string groupType = string.Empty; // "Security" or "Distribution"

    [ObservableProperty]
    private ObservableCollection<string> members = new();
}
