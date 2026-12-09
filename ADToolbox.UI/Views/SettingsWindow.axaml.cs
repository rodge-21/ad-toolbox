using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ADToolbox.Core.Models;
using ADToolbox.UI.ViewModels;

namespace ADToolbox.UI.Views;

public partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();
        KeyDown += Window_KeyDown;
    }

    public SettingsWindow(string? currentDomain = null, ConnectionSession? session = null)
    {
        InitializeComponent();
        KeyDown += Window_KeyDown;
        DataContext = new SettingsWindowViewModel(currentDomain, session);
    }

    private void Save_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (DataContext is not SettingsWindowViewModel vm)
            return;

        if (!vm.CanSaveSettings)
            return;

        vm.SaveSettingsCommand.Execute(null);
        
        // Close the window after saving
        Close();
    }

    private void Close_Click(
        object? sender,
        RoutedEventArgs e)
    {
        Close();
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
