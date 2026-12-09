using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ADToolbox.UI.ViewModels;

public partial class ConfirmMoveWindowViewModel : ObservableObject
{
    private string _objectType = "User";
    public string ObjectType
    {
        get => _objectType;
        set
        {
            if (SetProperty(ref _objectType, string.IsNullOrWhiteSpace(value) ? "User" : value))
            {
                OnPropertyChanged(nameof(ObjectLabel));
                OnPropertyChanged(nameof(ConfirmTitle));
                OnPropertyChanged(nameof(WarningMessage));
                OnPropertyChanged(nameof(ConfirmButtonText));
            }
        }
    }

    public string ObjectLabel => ObjectType;
    public string ConfirmTitle => $"Confirm {ObjectType} Move";
    public string WarningMessage => $"This action will move the {ObjectType.ToLowerInvariant()} to a new organizational unit. The move will take effect immediately.";
    public string ConfirmButtonText => $"✓ Move {ObjectType}";

    private string _username = "";
    public string Username
    {
        get => _username;
        set => SetProperty(ref _username, value);
    }

    private string _currentLocation = "";
    public string CurrentLocation
    {
        get => _currentLocation;
        set => SetProperty(ref _currentLocation, value);
    }

    private string _targetLocation = "";
    public string TargetLocation
    {
        get => _targetLocation;
        set => SetProperty(ref _targetLocation, value);
    }

    private bool _isMoving = false;
    public bool IsMoving
    {
        get => _isMoving;
        set => SetProperty(ref _isMoving, value);
    }

    public ConfirmMoveWindowViewModel(
        string username,
        string currentLocation,
        string targetLocation,
        string objectType = "User")
    {
        ObjectType = objectType;
        Username = username;
        CurrentLocation = currentLocation;
        TargetLocation = targetLocation;
    }
}
