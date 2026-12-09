using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using ADToolbox.Core.Models;
using ADToolbox.Core.Services;
using CommunityToolkit.Mvvm.Input;

namespace ADToolbox.UI.ViewModels;

public partial class AuditLogWindowViewModel : ViewModelBase
{
    private readonly AuditLogService _auditLogService = new();
    
    private ObservableCollection<AuditLogEntry> _auditEntries = new();
    public ObservableCollection<AuditLogEntry> AuditEntries
    {
        get => _auditEntries;
        set => SetProperty(ref _auditEntries, value);
    }

    private string _filterAction = "All";
    public string FilterAction
    {
        get => _filterAction;
        set => SetProperty(ref _filterAction, value);
    }

    private string _filterUsername = "";
    public string FilterUsername
    {
        get => _filterUsername;
        set => SetProperty(ref _filterUsername, value);
    }

    private string _filterTargetUser = "";
    public string FilterTargetUser
    {
        get => _filterTargetUser;
        set => SetProperty(ref _filterTargetUser, value);
    }

    private string _statusMessage = "Loading audit log...";
    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public AuditLogWindowViewModel()
    {
        LoadAuditLog();
    }

    [RelayCommand]
    private void LoadAuditLog()
    {
        Task.Run(async () =>
        {
            try
            {
                var entries = _auditLogService.GetAuditLog(500);
                AuditEntries = new ObservableCollection<AuditLogEntry>(entries);
                StatusMessage = $"Loaded {entries.Count} audit entries";
            }
            catch (Exception ex)
            {
                StatusMessage = $"Error loading audit log: {ex.Message}";
            }
        });
    }

    [RelayCommand]
    private void ApplyFilters()
    {
        try
        {
            var entries = _auditLogService.GetAuditLog(500);

            // Filter by action
            if (!string.IsNullOrEmpty(FilterAction) && FilterAction != "All")
            {
                entries = entries
                    .Where(e => e.Action.Equals(FilterAction, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            // Filter by admin username
            if (!string.IsNullOrEmpty(FilterUsername))
            {
                entries = entries
                    .Where(e => e.AdminUsername.Contains(FilterUsername, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            // Filter by target user
            if (!string.IsNullOrEmpty(FilterTargetUser))
            {
                entries = entries
                    .Where(e => e.TargetUser.Contains(FilterTargetUser, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            AuditEntries = new ObservableCollection<AuditLogEntry>(entries);
            StatusMessage = $"Filtered to {entries.Count} audit entries";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error applying filters: {ex.Message}";
        }
    }

    [RelayCommand]
    private void ClearFilters()
    {
        FilterAction = "All";
        FilterUsername = "";
        FilterTargetUser = "";
        LoadAuditLog();
    }

    [RelayCommand]
    private void ExportToCsv()
    {
        try
        {
            string fileName = $"ADToolbox_AuditLog_{DateTime.Now:yyyy-MM-dd_HHmmss}.csv";
            string filePath = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                fileName);

            var csv = new System.Text.StringBuilder();
            csv.AppendLine("Timestamp,Action,AdminUsername,TargetUser,Domain,Status,Result,PasswordLength,ChangeAtLogon,SpecialChars");

            foreach (var entry in AuditEntries)
            {
                csv.AppendLine($"\"{entry.Timestamp:O}\",\"{entry.Action}\",\"{entry.AdminUsername}\",\"{entry.TargetUser}\",\"{entry.Domain}\",\"{entry.Status}\",\"{entry.Result}\",{entry.PasswordLength},{entry.ChangeAtLogon},{entry.SpecialCharsEnabled}");
            }

            System.IO.File.WriteAllText(filePath, csv.ToString());
            StatusMessage = $"Exported to {filePath}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error exporting: {ex.Message}";
        }
    }
}
