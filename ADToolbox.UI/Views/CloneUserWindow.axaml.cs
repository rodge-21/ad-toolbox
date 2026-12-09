using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using ADToolbox.UI.ViewModels;
using ADToolbox.UI.Services;

namespace ADToolbox.UI.Views;

public partial class CloneUserWindow : Window
{
    public CloneUserWindow()
    {
        InitializeComponent();
        KeyDown += Window_KeyDown;
        Opened += (_, _) => SessionWindowRegistry.RegisterFromDataContext(this);
    }

    public CloneUserWindow(string sourceUsername)
    {
        InitializeComponent();
        KeyDown += Window_KeyDown;
        Opened += (_, _) => SessionWindowRegistry.RegisterFromDataContext(this);
        DataContext = new CloneUserWindowViewModel(sourceUsername);
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private async void CopyPassword_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not CloneUserWindowViewModel vm)
            return;

        if (!vm.CanCopyClonedPassword)
            return;

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
            return;

        await clipboard.SetTextAsync(vm.ClonedUserPassword);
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
