using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using ADToolbox.UI.ViewModels;

namespace ADToolbox.UI.Views;

public partial class MicrosoftCreateUserWindow : Window
{
    public MicrosoftCreateUserWindow()
    {
        InitializeComponent();
        KeyDown += MicrosoftCreateUserWindow_KeyDown;
        DataContextChanged += MicrosoftCreateUserWindow_DataContextChanged;
    }

    private void MicrosoftCreateUserWindow_DataContextChanged(object? sender, System.EventArgs e)
    {
        if (DataContext is not MicrosoftCreateUserWindowViewModel vm)
            return;

        vm.RequestClose -= Vm_RequestClose;
        vm.RequestCopyToClipboard -= Vm_RequestCopyToClipboard;

        vm.RequestClose += Vm_RequestClose;
        vm.RequestCopyToClipboard += Vm_RequestCopyToClipboard;
    }

    private void Vm_RequestClose()
    {
        Close();
    }

    private async void Vm_RequestCopyToClipboard(string value)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.Clipboard is not null)
        {
            await topLevel.Clipboard.SetTextAsync(value);
        }
    }

    private void AvailableGroupsGrid_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is not MicrosoftCreateUserWindowViewModel vm)
            return;

        vm.AddSelectedGroupCommand.Execute(null);
    }

    private void MicrosoftCreateUserWindow_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }
}
