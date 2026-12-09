using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ADToolbox.UI.ViewModels;

namespace ADToolbox.UI.Views;

public partial class UserDetailsWindow : Window
{
    public UserDetailsWindow()
    {
        InitializeComponent();
        DataContext = new UserDetailsWindowViewModel();
    }

    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }

    private void Close_Click(object? sender, RoutedEventArgs e)
    {
        this.Close();
    }
}
