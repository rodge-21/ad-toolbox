using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using ADToolbox.UI.ViewModels;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ADToolbox.UI.Views;

public partial class ImportProgressWindow : Window
{
    private bool _isImportCompleted;

    public ImportProgressWindow()
    {
        InitializeComponent();
        KeyDown += Window_KeyDown;
        Closing += ImportProgressWindow_Closing;
    }

    public void MarkImportCompleted()
    {
        _isImportCompleted = true;
        DoneButton.IsEnabled = true;

        if (DataContext is BulkImportWindowViewModel vm)
        {
            ExportButton.IsEnabled = vm.CanExportCreatedCredentials;
        }
    }

    private async void Export_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not BulkImportWindowViewModel vm)
            return;

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null)
            return;

        var files = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export Created Credentials",
            SuggestedFileName = $"BulkImport_Credentials_{System.DateTime.Now:yyyyMMdd_HHmmss}.csv",
            FileTypeChoices = new List<FilePickerFileType>
            {
                new("CSV Files") { Patterns = new List<string> { "*.csv" } }
            }
        });

        if (files == null)
            return;

        if (vm.ExportCreatedCredentials(files.Path.LocalPath))
        {
            ExportButton.IsEnabled = false;
        }
    }

    private void Done_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !DoneButton.IsEnabled)
        {
            e.Handled = true;
        }
    }

    private void ImportProgressWindow_Closing(object? sender, WindowClosingEventArgs e)
    {
        if (!_isImportCompleted)
        {
            e.Cancel = true;
        }
    }
}
