using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ADToolbox.Core.Models;
using ADToolbox.Core.Services;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Media;

namespace ADToolbox.UI.ViewModels;

public partial class ComputerManagementWindowViewModel : ViewModelBase
{
    private ComputerInfo? _computer;
    private readonly AdUserSearchService _userSearchService = new();

    public ComputerInfo? Computer
    {
        get => _computer;
        set
        {
            if (_computer is not null)
            {
                _computer.PropertyChanged -= Computer_PropertyChanged;
            }

            if (SetProperty(ref _computer, value))
            {
                if (_computer is not null)
                {
                    _computer.PropertyChanged += Computer_PropertyChanged;
                }

                UpdateCurrentOu();
                OnPropertyChanged(nameof(EnabledColor));
                OnPropertyChanged(nameof(CanEnable));
                OnPropertyChanged(nameof(CanDisable));
            }
        }
    }

    private void Computer_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ComputerInfo.Enabled))
        {
            OnPropertyChanged(nameof(EnabledColor));
            OnPropertyChanged(nameof(CanEnable));
            OnPropertyChanged(nameof(CanDisable));
        }

        if (e.PropertyName == nameof(ComputerInfo.DistinguishedName))
        {
            UpdateCurrentOu();
        }
    }

    private string _currentOU = "";

    public string CurrentOU
    {
        get => _currentOU;
        set => SetProperty(ref _currentOU, value);
    }

    private string _statusMessage = "";

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    private IBrush _statusColor = Brushes.White;

    public IBrush StatusColor
    {
        get => _statusColor;
        set => SetProperty(ref _statusColor, value);
    }

    public IBrush EnabledColor =>
        Computer?.Enabled == true
            ? Brushes.LimeGreen
            : Brushes.OrangeRed;

    public bool CanEnable =>
        Computer is not null && !Computer.Enabled;

    public bool CanDisable =>
        Computer is not null && Computer.Enabled;

    private readonly ConnectionSession? _session;
    private readonly SettingsService _settingsService = new();
    private readonly AccountStatusService _accountStatusService = new();

    private string _operationInProgress = "";

    public string OperationInProgress
    {
        get => _operationInProgress;
        set => SetProperty(ref _operationInProgress, value);
    }

    private bool _isOperating = false;

    public bool IsOperating
    {
        get => _isOperating;
        set => SetProperty(ref _isOperating, value);
    }

    public ComputerManagementWindowViewModel(ComputerInfo computer, ConnectionSession? session = null)
    {
        Computer = computer;
        _session = session;
        StatusMessage = $"Loaded: {computer.DisplayName}";
        StatusColor = Brushes.LimeGreen;
    }

    public async Task RefreshComputerInfoAsync()
    {
        if (Computer is null || _session is null)
            return;

        IsOperating = true;
        OperationInProgress = "Refreshing computer details...";

        try
        {
            var fullComputer = await Task.Run(() =>
                _userSearchService.SearchComputer(_session.Context, Computer.SamAccountName));

            if (fullComputer is not null)
            {
                Computer = fullComputer;
                StatusMessage = $"Loaded: {fullComputer.DisplayName}";
                StatusColor = Brushes.LimeGreen;
            }
            else
            {
                StatusMessage = "Computer details not found in AD.";
                StatusColor = Brushes.OrangeRed;
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error refreshing computer info: {ex.Message}";
            StatusColor = Brushes.OrangeRed;
        }
        finally
        {
            OperationInProgress = "";
            IsOperating = false;
        }
    }

    private void UpdateCurrentOu()
    {
        if (string.IsNullOrEmpty(Computer?.DistinguishedName))
        {
            CurrentOU = "";
            return;
        }

        var parts = Computer.DistinguishedName.Split(',');
        var ouParts = new System.Collections.Generic.List<string>();
        foreach (var part in parts.Skip(1))
        {
            if (!part.StartsWith("DC=", StringComparison.OrdinalIgnoreCase))
            {
                ouParts.Add(part);
            }
        }

        CurrentOU = string.Join(" > ", ouParts);
    }

    [RelayCommand]
    private async Task EnableComputer()
    {
        if (Computer is null || _session is null)
            return;

        IsOperating = true;
        OperationInProgress = "Enabling computer...";

        try
        {
            await Task.Run(() =>
            {
                _accountStatusService.EnableComputer(_session.Context, Computer.SamAccountName);
            });

            Computer.Enabled = true;
            StatusMessage = "Computer enabled successfully.";
            StatusColor = Brushes.LimeGreen;
            OperationInProgress = "";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error enabling computer: {ex.Message}";
            StatusColor = Brushes.OrangeRed;
            OperationInProgress = "";
        }
        finally
        {
            IsOperating = false;
        }
    }

    [RelayCommand]
    private async Task DisableComputer()
    {
        if (Computer is null || _session is null)
            return;

        IsOperating = true;
        OperationInProgress = "Disabling computer...";

        try
        {
            await Task.Run(() =>
            {
                _accountStatusService.DisableComputer(_session.Context, Computer.SamAccountName);
            });

            Computer.Enabled = false;
            StatusMessage = "Computer disabled successfully.";
            StatusColor = Brushes.OrangeRed;
            OperationInProgress = "";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error disabling computer: {ex.Message}";
            StatusColor = Brushes.OrangeRed;
            OperationInProgress = "";
        }
        finally
        {
            IsOperating = false;
        }
    }
}
