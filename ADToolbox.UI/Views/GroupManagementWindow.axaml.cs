using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia;
using ADToolbox.UI.Services;
using ADToolbox.UI.ViewModels;
using ADToolbox.Core.Services;
using ADToolbox.Core.Models;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace ADToolbox.UI.Views;

public partial class GroupManagementWindow : Window
{
    public GroupManagementWindow()
    {
        InitializeComponent();
        Opened += (_, _) => SessionWindowRegistry.RegisterFromDataContext(this);
    }

    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    private async void Refresh_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is GroupManagementWindowViewModel vm)
        {
            await vm.RefreshCommand.ExecuteAsync(null);
        }
    }

    private async void AddMembers_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not GroupManagementWindowViewModel vm)
            return;

        var addMembersDialog = new AddGroupMembersWindow
        {
            DataContext = new AddGroupMembersWindowViewModel(vm)
        };

        await addMembersDialog.ShowDialog(this);
    }

    private async void RemoveMember_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not GroupManagementWindowViewModel vm)
        {
            return;
        }

        var selected = vm.GetSelectedMembersForConfirmation();
        if (selected.Count == 0)
        {
            vm.StatusMessage = "Please select one or more members to remove.";
            vm.StatusColor = ResolveBrush("AdtDangerTextBrush", Brushes.IndianRed);
            return;
        }

        var confirm = await ShowRemoveConfirmDialogAsync(vm.Group.SamAccountName, selected);
        if (!confirm)
        {
            return;
        }

        await vm.RemoveMemberCommand.ExecuteAsync(null);
    }

    private async void MembersListBox_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is not GroupManagementWindowViewModel vm || sender is not ListBox listBox)
        {
            return;
        }

        if (listBox.SelectedItem is not GroupMemberListItem selectedMember)
        {
            return;
        }

        var preloadedUser = vm.CreatePreloadedUser(selectedMember);
        var managementWindow = new ManagementWindow
        {
            DataContext = new ManagementWindowViewModel(
                preloadedUser,
                new PasswordResetService(),
                vm.Session)
        };

        SessionWindowRegistry.Register(managementWindow, vm.Session);
        managementWindow.Show();

        if (managementWindow.DataContext is not ManagementWindowViewModel mgmtVm)
        {
            return;
        }

        mgmtVm.StatusMessage = "Resolving selected member...";
        mgmtVm.StatusColor = ResolveBrush("AdtWarningTextBrush", Brushes.Goldenrod);

        var graphSession = GraphSessionRegistry.ActiveSession;
        var resolution = await vm.ResolveMemberForNavigationAsync(selectedMember, graphSession);

        if (resolution.User is not null)
        {
            mgmtVm.User = resolution.User;
        }

        mgmtVm.StatusMessage = resolution.StatusMessage;
        mgmtVm.StatusColor = resolution.IsAdResolved
            ? ResolveBrush("AdtSuccessTextBrush", Brushes.LimeGreen)
            : ResolveBrush("AdtWarningTextBrush", Brushes.Goldenrod);
    }

    private void MembersListBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (DataContext is not GroupManagementWindowViewModel vm || sender is not ListBox listBox)
        {
            return;
        }

        var selected = listBox.SelectedItems
            .OfType<GroupMemberListItem>()
            .ToList();

        vm.SetSelectedMembers(selected);
    }

    private async Task<bool> ShowRemoveConfirmDialogAsync(
        string groupSamAccountName,
        System.Collections.Generic.IReadOnlyList<GroupMemberListItem> members)
    {
        var count = members.Count;

        var windowBackground = ResolveBrush("AdtWindowBackgroundBrush", Brushes.Black);
        var cardBackground = ResolveBrush("AdtCardBackgroundBrush", Brushes.DimGray);
        var borderBrush = ResolveBrush("AdtBorderBrush", Brushes.Gray);
        var primaryTextBrush = ResolveBrush("AdtTextBrush", Brushes.White);
        var mutedTextBrush = ResolveBrush("AdtMutedTextBrush", Brushes.Gainsboro);

        var title = new TextBlock
        {
            Text = "Remove Group Members",
            FontSize = 18,
            FontWeight = FontWeight.SemiBold,
            Foreground = primaryTextBrush
        };

        var intro = new TextBlock
        {
            Text = "The following users will be removed:",
            Foreground = mutedTextBrush,
            Margin = new Avalonia.Thickness(0, 6, 0, 6)
        };

        var userLines = string.Join(
            Environment.NewLine,
            members.Select(m => $"• {m.DisplayName} ({(string.IsNullOrWhiteSpace(m.SamAccountName) ? "n/a" : m.SamAccountName)})"));

        var userList = new TextBlock
        {
            Text = userLines,
            Foreground = mutedTextBrush,
            TextWrapping = TextWrapping.Wrap
        };

        var groupLabel = new TextBlock
        {
            Text = "Group:",
            FontWeight = FontWeight.SemiBold,
            Foreground = primaryTextBrush,
            Margin = new Avalonia.Thickness(0, 10, 0, 2)
        };

        var groupValue = new TextBlock
        {
            Text = groupSamAccountName,
            Foreground = mutedTextBrush
        };

        var details = new Border
        {
            Background = cardBackground,
            BorderBrush = borderBrush,
            BorderThickness = new Avalonia.Thickness(1),
            CornerRadius = new Avalonia.CornerRadius(6),
            Padding = new Avalonia.Thickness(10),
            Child = new ScrollViewer
            {
                MaxHeight = 240,
                Content = new StackPanel
                {
                    Spacing = 0,
                    Children =
                    {
                        intro,
                        userList,
                        groupLabel,
                        groupValue
                    }
                }
            }
        };

        var cancelBtn = new Button
        {
            Content = "Cancel",
            Padding = new Avalonia.Thickness(16, 10)
        };
        cancelBtn.Classes.Add("adt-secondary");

        var removeBtn = new Button
        {
            Content = $"Remove {count} Member{(count == 1 ? string.Empty : "s")}",
            Padding = new Avalonia.Thickness(16, 10)
        };
        removeBtn.Classes.Add("adt-primary");

        var buttonPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { cancelBtn, removeBtn }
        };

        var root = new StackPanel
        {
            Spacing = 12,
            Margin = new Avalonia.Thickness(16),
            Children = { title, details, buttonPanel }
        };

        var dialog = new Window
        {
            Title = "Remove Group Members",
            Width = 560,
            MinWidth = 520,
            Height = 460,
            MinHeight = 380,
            CanResize = true,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = windowBackground,
            Content = root
        };

        var result = false;
        cancelBtn.Click += (_, _) => dialog.Close();
        removeBtn.Click += (_, _) =>
        {
            result = true;
            dialog.Close();
        };

        await dialog.ShowDialog(this);
        return result;
    }

    private IBrush ResolveBrush(string key, IBrush fallback)
    {
        var app = Application.Current;
        if (app is not null
            && app.TryGetResource(key, app.ActualThemeVariant, out var resource)
            && resource is IBrush brush)
        {
            return brush;
        }

        return fallback;
    }
}
