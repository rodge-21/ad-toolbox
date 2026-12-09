using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using ADToolbox.Core.Models;
using ADToolbox.UI.ViewModels;
using ADToolbox.UI.Services;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ADToolbox.UI.Views;

public partial class BulkImportWindow : Window
{
    private Button? _openTemplateFolderButton;

    public BulkImportWindow()
    {
        InitializeComponent();
        KeyDown += Window_KeyDown;
        Opened += (_, _) => SessionWindowRegistry.RegisterFromDataContext(this);
        _openTemplateFolderButton = this.FindControl<Button>("OpenTemplateFolderButton");
    }

    private async void StartImport_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not BulkImportWindowViewModel vm)
            return;

        var progressWindow = new ImportProgressWindow
        {
            DataContext = vm
        };

        bool importCompleted = false;

        progressWindow.Closed += (_, _) =>
        {
            if (importCompleted)
            {
                Close();
            }
        };

        progressWindow.Show(this);

        await vm.RunImportAsync();
        importCompleted = true;
        progressWindow.MarkImportCompleted();
    }

    private async void SelectFile_Click(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null)
            return;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select CSV File",
            AllowMultiple = false,
            FileTypeFilter = new List<FilePickerFileType>
            {
                new FilePickerFileType("CSV Files") { Patterns = new List<string> { "*.csv" } },
                new FilePickerFileType("All Files") { Patterns = new List<string> { "*" } }
            }
        });

        if (files.Count > 0)
        {
            if (DataContext is ViewModels.BulkImportWindowViewModel vm)
            {
                vm.SetSelectedFile(files[0].Path.LocalPath);
            }
        }
    }

    private async void DownloadTemplate_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not BulkImportWindowViewModel vm)
            return;

        vm.ClearTemplateDownloadNotifications();

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null)
        {
            vm.SetTemplateDownloadError("Unable to access storage provider.");
            return;
        }

        try
        {
            var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save Bulk Import Template",
                SuggestedFileName = "BulkImport_Template.csv",
                FileTypeChoices = new List<FilePickerFileType>
                {
                    new("CSV Files") { Patterns = new List<string> { "*.csv" } }
                }
            });

            if (file == null)
                return;

            string filePath = file.Path.LocalPath;
            vm.SaveTemplateToPath(filePath);
            vm.SetTemplateDownloadSuccess(filePath);

            if (_openTemplateFolderButton != null)
            {
                _openTemplateFolderButton.IsEnabled = vm.CanOpenTemplateFolder;
            }
        }
        catch (Exception ex)
        {
            vm.SetTemplateDownloadError(ex.Message);
        }
    }

    private async void OpenTemplateFolder_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not BulkImportWindowViewModel vm || string.IsNullOrWhiteSpace(vm.LastTemplateFilePath))
            return;

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null)
            return;

        try
        {
            var fileInfo = new System.IO.FileInfo(vm.LastTemplateFilePath);
            var parent = fileInfo.Directory;
            if (parent == null)
                return;

            var folder = await topLevel.StorageProvider.TryGetFolderFromPathAsync(parent.FullName);
            if (folder != null)
            {
                await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                {
                    Title = "Template Location",
                    SuggestedStartLocation = folder,
                    AllowMultiple = false
                });
            }
        }
        catch
        {
            // Intentionally suppress secondary UX error here.
        }
    }

    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }
}
