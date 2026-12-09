using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace ADToolbox.UI.Views;

public partial class ConfirmMoveWindow : Window
{
    public ConfirmMoveWindow()
    {
        InitializeComponent();
        KeyDown += Window_KeyDown;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Close(false);
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        Close(true);
    }

    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close(false);
        }
    }
}
