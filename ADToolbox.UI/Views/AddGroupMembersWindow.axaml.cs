using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace ADToolbox.UI.Views;

public partial class AddGroupMembersWindow : Window
{
    public AddGroupMembersWindow()
    {
        InitializeComponent();
    }

    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    private async void SearchTextBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Return)
        {
            if (DataContext is ViewModels.AddGroupMembersWindowViewModel vm)
            {
                await vm.SearchCommand.ExecuteAsync(null);
            }
            e.Handled = true;
        }
    }

    private async void Search_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.AddGroupMembersWindowViewModel vm)
        {
            await vm.SearchCommand.ExecuteAsync(null);
        }
    }

    private void SelectAll_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.AddGroupMembersWindowViewModel vm)
        {
            vm.SelectAll();
        }
    }

    private void DeselectAll_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.AddGroupMembersWindowViewModel vm)
        {
            vm.DeselectAll();
        }
    }

    private async void AddSelected_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.AddGroupMembersWindowViewModel vm)
        {
            var selectedUsers = vm.GetSelectedUsers();
            if (selectedUsers.Count == 0)
            {
                vm.SearchStatus = "Please select at least one user to add.";
                return;
            }

            var confirm = await ShowConfirmDialogAsync(vm.TargetGroupName, selectedUsers);
            if (!confirm)
                return;

            await vm.AddSelectedUsersCommand.ExecuteAsync(null);

            if (vm.LastAddOperationSucceeded)
            {
                Close();
            }
        }
    }

    private async Task<bool> ShowConfirmDialogAsync(
        string targetGroupName,
        System.Collections.Generic.IReadOnlyList<ViewModels.SelectedUserInfo> selectedUsers)
    {
        var count = selectedUsers.Count;

        var windowBackground = ResolveBrush("AdtWindowBackgroundBrush", Brushes.Black);
        var cardBackground = ResolveBrush("AdtCardBackgroundBrush", Brushes.DimGray);
        var borderBrush = ResolveBrush("AdtBorderBrush", Brushes.Gray);
        var primaryTextBrush = ResolveBrush("AdtPrimaryTextBrush", ResolveBrush("AdtTextBrush", Brushes.White));
        var mutedTextBrush = ResolveBrush("AdtMutedTextBrush", Brushes.Gainsboro);

        var header = new TextBlock
        {
            Text = "Confirm Group Membership Changes",
            FontSize = 18,
            FontWeight = Avalonia.Media.FontWeight.SemiBold,
            Foreground = primaryTextBrush,
            Margin = new Avalonia.Thickness(0, 0, 0, 10)
        };

        var intro = new TextBlock
        {
            Text = $"You are about to add {count} user{(count == 1 ? string.Empty : "s")} to:",
            Foreground = mutedTextBrush,
            Margin = new Avalonia.Thickness(0, 0, 0, 10)
        };
        Grid.SetRow(intro, 1);

        var groupHeader = new TextBlock
        {
            Text = "Group:",
            FontWeight = Avalonia.Media.FontWeight.SemiBold,
            Foreground = primaryTextBrush,
            Margin = new Avalonia.Thickness(0, 0, 0, 2)
        };

        var groupValue = new TextBlock
        {
            Text = targetGroupName,
            Foreground = mutedTextBrush,
            Margin = new Avalonia.Thickness(0, 0, 0, 12)
        };

        var usersHeader = new TextBlock
        {
            Text = "Users:",
            FontWeight = Avalonia.Media.FontWeight.SemiBold,
            Foreground = primaryTextBrush,
            Margin = new Avalonia.Thickness(0, 0, 0, 4)
        };

        var usersList = new TextBlock
        {
            Text = string.Join(
                Environment.NewLine,
                selectedUsers.Select(u => $"• {u.DisplayName} ({u.SamAccountName})")),
            Foreground = mutedTextBrush,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap
        };

        var details = new ScrollViewer
        {
            Content = new StackPanel
            {
                Children =
                {
                    groupHeader,
                    groupValue,
                    usersHeader,
                    usersList
                }
            }
        };

        var detailsContainer = new Border
        {
            Background = cardBackground,
            BorderBrush = borderBrush,
            BorderThickness = new Avalonia.Thickness(1),
            CornerRadius = new Avalonia.CornerRadius(6),
            Padding = new Avalonia.Thickness(10),
            Child = details
        };
        Grid.SetRow(detailsContainer, 2);

        var cancelBtn = new Button
        {
            Content = "Cancel",
            Padding = new Avalonia.Thickness(16, 10)
        };
        cancelBtn.Classes.Add("adt-secondary");

        var addBtn = new Button
        {
            Content = "Add Users",
            Padding = new Avalonia.Thickness(16, 10)
        };
        addBtn.Classes.Add("adt-primary");

        var buttons = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
            Margin = new Avalonia.Thickness(0, 12, 0, 0),
            Children =
            {
                cancelBtn,
                addBtn
            }
        };
        Grid.SetRow(buttons, 3);

        var dialog = new Window
        {
            Width = 560,
            Height = 460,
            MinWidth = 500,
            MinHeight = 400,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Title = "Confirm Group Membership Changes",
            Icon = Icon,
            Background = windowBackground,
            Content = new Grid
            {
                RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"),
                Margin = new Avalonia.Thickness(16),
                Children =
                {
                    header,
                    intro,
                    detailsContainer,
                    buttons
                }
            }
        };

        bool result = false;
        addBtn.Click += (_, _) =>
        {
            result = true;
            dialog.Close();
        };

        cancelBtn.Click += (_, _) =>
        {
            result = false;
            dialog.Close();
        };

        await dialog.ShowDialog(this);
        return result;
    }

    private static IBrush ResolveBrush(string resourceKey, IBrush fallback)
    {
        var app = Avalonia.Application.Current;
        if (app is not null
            && app.TryGetResource(resourceKey, app.ActualThemeVariant, out var resource)
            && resource is IBrush brush)
        {
            return brush;
        }

        return fallback;
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
