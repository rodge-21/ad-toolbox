using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace ADToolbox.UI.Views;

public partial class MicrosoftDeviceDetailsWindow : Window
{
    public MicrosoftDeviceDetailsWindow()
    {
        InitializeComponent();
        KeyDown += MicrosoftDeviceDetailsWindow_KeyDown;
    }

    private void Close_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private void MicrosoftDeviceDetailsWindow_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }
}
