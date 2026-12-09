using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Selection;
using Avalonia.Input;
using Avalonia.Interactivity;
using ADToolbox.Core.Models;
using ADToolbox.UI.ViewModels;

namespace ADToolbox.UI.Views;

public partial class LockedOutUsersWindow : Window
{
    public LockedOutUsersWindow()
    {
        InitializeComponent();
        KeyDown += Window_KeyDown;
    }

    private async void Refresh_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is LockedOutUsersWindowViewModel vm)
        {
            await vm.RefreshLockedUsersCommand.ExecuteAsync(null);
        }
    }

    private async void UnlockSelected_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not LockedOutUsersWindowViewModel vm)
            return;

        SyncGridSelectionToViewModel(vm);

        if (vm.SelectedLockedUsers.Count == 0)
            return;

        var samList = vm.SelectedLockedUsers.Select(u => $"- {u.SamAccountName}");
        var message =
            $"Unlock {vm.SelectedLockedUsers.Count} selected account(s)?\n\n{string.Join(Environment.NewLine, samList)}";

        var confirm = await ShowConfirmDialogAsync(
            "Unlock Selected Accounts",
            message);

        if (!confirm)
            return;

        await vm.UnlockSelectedAsync();
    }

    private async void LockedUsersGrid_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is not LockedOutUsersWindowViewModel vm)
            return;

        SyncGridSelectionToViewModel(vm);

        if (vm.SelectedLockedUsers.Count == 0)
            return;

        var samList = vm.SelectedLockedUsers.Select(u => $"- {u.SamAccountName}");
        var message =
            $"Unlock {vm.SelectedLockedUsers.Count} selected account(s)?\n\n{string.Join(Environment.NewLine, samList)}";

        var confirm = await ShowConfirmDialogAsync(
            "Unlock Selected Accounts",
            message);

        if (!confirm)
            return;

        await vm.UnlockSelectedAsync();
    }

    private void Close_Click(object? sender, RoutedEventArgs e)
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

    private void LockedUsersGrid_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (DataContext is LockedOutUsersWindowViewModel vm)
        {
            SyncGridSelectionToViewModel(vm);
        }
    }

    private void LockedUsersGrid_KeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not DataGrid grid || DataContext is not LockedOutUsersWindowViewModel vm)
            return;

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.Key == Key.A)
        {
            foreach (var item in grid.ItemsSource?.OfType<object>() ?? Enumerable.Empty<object>())
            {
                if (!grid.SelectedItems.Contains(item))
                {
                    grid.SelectedItems.Add(item);
                }
            }

            SyncGridSelectionToViewModel(vm);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape)
        {
            // Let window-level ESC close the utility window.
            return;
        }
    }

    private async Task<bool> ShowConfirmDialogAsync(string title, string message)
    {
        var messageText = new TextBlock
        {
            Text = message,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            Margin = new Avalonia.Thickness(0, 0, 0, 12)
        };

        var cancelBtn = new Button
        {
            Content = "Cancel",
            Padding = new Avalonia.Thickness(14, 8)
        };
        cancelBtn.Classes.Add("adt-secondary");

        var confirmBtn = new Button
        {
            Content = "Unlock",
            Padding = new Avalonia.Thickness(14, 8)
        };
        confirmBtn.Classes.Add("adt-primary");

        var buttons = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
            Spacing = 8,
            Children = { cancelBtn, confirmBtn }
        };

        var panel = new StackPanel
        {
            Spacing = 8,
            Children = { messageText, buttons }
        };

        var dialog = new Window
        {
            Width = 420,
            Height = 240,
            MinWidth = 380,
            MinHeight = 200,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Title = title,
            Icon = Icon,
            Content = new Border
            {
                Padding = new Avalonia.Thickness(16),
                Child = panel
            }
        };

        bool result = false;
        confirmBtn.Click += (_, _) => { result = true; dialog.Close(); };
        cancelBtn.Click += (_, _) => { result = false; dialog.Close(); };
        dialog.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape)
            {
                args.Handled = true;
                result = false;
                dialog.Close();
            }
        };

        await dialog.ShowDialog(this);
        return result;
    }

    private void SyncGridSelectionToViewModel(LockedOutUsersWindowViewModel vm)
    {
        if (this.FindControl<DataGrid>("LockedUsersGrid") is not DataGrid grid)
            return;

        var selected = grid.SelectedItems?
            .OfType<LockedOutUserInfo>()
            .ToList() ?? [];

        vm.SetSelectedUsers(selected);
    }
}
