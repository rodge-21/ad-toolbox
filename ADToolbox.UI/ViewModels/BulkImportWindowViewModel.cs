using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Threading;
using ADToolbox.Core.Models;
using ADToolbox.Core.Services;

namespace ADToolbox.UI.ViewModels;

public partial class BulkImportWindowViewModel : ObservableObject
{
    private readonly BulkImportService _bulkImportService;
    private ConnectionSession? _session;
    private List<BulkImportUser> _importedUsers = new();
    private BulkImportResult _lastImportResult = new();

    [ObservableProperty]
    private ObservableCollection<BulkImportUser> previewUsers = new();

    private string _selectedFilePath = "";
    public string SelectedFilePath
    {
        get => _selectedFilePath;
        set => SetProperty(ref _selectedFilePath, value);
    }

    private string _psCommandOutput = "";
    public string PSCommandOutput
    {
        get => _psCommandOutput;
        set => SetProperty(ref _psCommandOutput, value);
    }

    private bool _isImporting = false;
    public bool IsImporting
    {
        get => _isImporting;
        set => SetProperty(ref _isImporting, value);
    }

    private bool _canImport = false;
    public bool CanImport
    {
        get => _canImport;
        set => SetProperty(ref _canImport, value);
    }

    private string _templateDownloadSuccessMessage = "";
    public string TemplateDownloadSuccessMessage
    {
        get => _templateDownloadSuccessMessage;
        set
        {
            if (SetProperty(ref _templateDownloadSuccessMessage, value))
            {
                OnPropertyChanged(nameof(HasTemplateDownloadSuccess));
            }
        }
    }

    private string _templateDownloadErrorMessage = "";
    public string TemplateDownloadErrorMessage
    {
        get => _templateDownloadErrorMessage;
        set
        {
            if (SetProperty(ref _templateDownloadErrorMessage, value))
            {
                OnPropertyChanged(nameof(HasTemplateDownloadError));
            }
        }
    }

    private string _lastTemplateFilePath = "";
    public string LastTemplateFilePath
    {
        get => _lastTemplateFilePath;
        set
        {
            if (SetProperty(ref _lastTemplateFilePath, value))
            {
                OnPropertyChanged(nameof(CanOpenTemplateFolder));
            }
        }
    }

    public bool HasTemplateDownloadSuccess => !string.IsNullOrWhiteSpace(TemplateDownloadSuccessMessage);
    public bool HasTemplateDownloadError => !string.IsNullOrWhiteSpace(TemplateDownloadErrorMessage);
    public bool CanOpenTemplateFolder => !string.IsNullOrWhiteSpace(LastTemplateFilePath);

    public bool CanExportCreatedCredentials => _lastImportResult.CreatedCredentials.Count > 0;

    public BulkImportWindowViewModel()
    {
        _bulkImportService = new BulkImportService();
    }

    public void SetSession(ConnectionSession session)
    {
        _session = session;
    }

    public void SaveTemplateToPath(string filePath)
    {
        string templateContent = _bulkImportService.GenerateTemplate();
        Directory.CreateDirectory(Path.GetDirectoryName(filePath) ?? "");
        File.WriteAllText(filePath, templateContent);
    }

    public void SetTemplateDownloadSuccess(string filePath)
    {
        TemplateDownloadErrorMessage = "";
        LastTemplateFilePath = filePath;
        TemplateDownloadSuccessMessage = $"Template saved successfully.\n{filePath}";
    }

    public void SetTemplateDownloadError(string errorMessage)
    {
        TemplateDownloadSuccessMessage = "";
        TemplateDownloadErrorMessage = $"Failed to save template.\n{errorMessage}";
    }

    public void ClearTemplateDownloadNotifications()
    {
        TemplateDownloadSuccessMessage = "";
        TemplateDownloadErrorMessage = "";
    }

    [RelayCommand]
    public async Task SelectFile()
    {
        try
        {
            // Use file picker (will need to integrate with UI)
            PSCommandOutput += "📁 Select a CSV file to import...\n";
        }
        catch (Exception ex)
        {
            PSCommandOutput += $"❌ Error: {ex.Message}\n";
        }
    }

    public void SetSelectedFile(string filePath)
    {
        SelectedFilePath = filePath;
        _lastImportResult = new BulkImportResult();
        OnPropertyChanged(nameof(CanExportCreatedCredentials));

        if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
        {
            _importedUsers = _bulkImportService.ParseCsv(filePath);
            CanImport = _importedUsers.Count > 0;
            
            // Update preview with actual data
            PreviewUsers.Clear();
            foreach (var user in _importedUsers)
            {
                PreviewUsers.Add(user);
            }
            
            PSCommandOutput += $"✓ Loaded {_importedUsers.Count} users from file\n";
        }
        else
        {
            CanImport = false;
            PreviewUsers.Clear();
            PSCommandOutput += "❌ Invalid file path\n";
        }
    }

    [RelayCommand]
    public async Task StartImport()
    {
        await RunImportAsync();
    }

    public void ResetImportLog()
    {
        PSCommandOutput = "";
    }

    public async Task<int> RunImportAsync()
    {
        if (_session == null || _importedUsers.Count == 0)
        {
            PSCommandOutput += "❌ No users to import\n";
            _lastImportResult = new BulkImportResult();
            OnPropertyChanged(nameof(CanExportCreatedCredentials));
            return 0;
        }

        IsImporting = true;
        ResetImportLog();

        _bulkImportService.SetLogCallback(msg => 
        {
            Dispatcher.UIThread.Post(() =>
            {
                PSCommandOutput += msg;
            });
        });

        try
        {
            _lastImportResult = await _bulkImportService.BulkImportUsersWithResultAsync(
                _session.Context,
                _importedUsers,
                _session.Username,
                _session.GetPassword());
            OnPropertyChanged(nameof(CanExportCreatedCredentials));

            int successCount = _lastImportResult.SuccessCount;
            PSCommandOutput += $"\n✅ Bulk import completed! {successCount} users created.\n";
            return successCount;
        }
        catch (Exception ex)
        {
            PSCommandOutput += $"\n❌ Import failed: {ex.Message}\n";
            _lastImportResult = new BulkImportResult();
            OnPropertyChanged(nameof(CanExportCreatedCredentials));
            return 0;
        }
        finally
        {
            IsImporting = false;
        }
    }

    public bool ExportCreatedCredentials(string filePath)
    {
        if (_session == null || _lastImportResult.CreatedCredentials.Count == 0)
            return false;

        _bulkImportService.ExportCreatedCredentialsCsv(
            filePath,
            _lastImportResult.CreatedCredentials,
            _session.Username,
            _session.Domain);

        PSCommandOutput += $"\n💾 Credentials exported: {filePath}\n";
        return true;
    }
}
