using System;
using System.Linq;
using System.Threading.Tasks;
using System.DirectoryServices.AccountManagement;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using ADToolbox.UI.ViewModels;

namespace ADToolbox.UI.Views;

public partial class AddToGroupWindow : Window
{
    public AddToGroupWindow()
    {
        InitializeComponent();
    }

    public AddToGroupWindow(string userSamAccountName, PrincipalContext context) : this()
    {
        var vm = new AddToGroupWindowViewModel(userSamAccountName, context);
        DataContext = vm;

        // Load groups when window opens
        _ = vm.LoadGroupsCommand.ExecuteAsync(null);
    }

    private async void AddSelectedGroups_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not AddToGroupWindowViewModel vm)
            return;

        var selectedGroups = vm.GetSelectedGroups();
        if (selectedGroups.Length == 0)
        {
            vm.StatusMessage = "Please select at least one group.";
            return;
        }

        var confirm = await ShowConfirmDialogAsync(vm.UserDisplayName, vm.UserSamAccountName, selectedGroups);
        if (!confirm)
            return;

        await vm.AddSelectedGroupsAsync();
    }

    private async Task<bool> ShowConfirmDialogAsync(string userDisplayName, string userSamAccountName, string[] selectedGroups)
    {
        var selectedCount = selectedGroups.Length;

        var windowBackground = ResolveBrush("AdtWindowBackgroundBrush", Brushes.Black);
        var cardBackground = ResolveBrush("AdtCardBackgroundBrush", Brushes.DimGray);
        var borderBrush = ResolveBrush("AdtBorderBrush", Brushes.Gray);
        var primaryTextBrush = ResolveBrush("AdtPrimaryTextBrush", ResolveBrush("AdtTextBrush", Brushes.White));
        var mutedTextBrush = ResolveBrush("AdtMutedTextBrush", Brushes.Gainsboro);

        var header = new TextBlock
        {
            Text = "Confirm Group Assignment",
            FontSize = 20,
            FontWeight = Avalonia.Media.FontWeight.SemiBold,
            Foreground = primaryTextBrush,
            Margin = new Avalonia.Thickness(0, 0, 0, 10)
        };

        var intro = new TextBlock
        {
            Text = $"You are about to add a user to {selectedCount} security group{(selectedCount == 1 ? string.Empty : "s")}.",
            Foreground = mutedTextBrush,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            Margin = new Avalonia.Thickness(0, 0, 0, 14)
        };
        Grid.SetRow(intro, 1);

        var userSectionHeader = new TextBlock
        {
            Text = "User",
            FontSize = 14,
            FontWeight = Avalonia.Media.FontWeight.SemiBold,
            Foreground = primaryTextBrush,
            Margin = new Avalonia.Thickness(0, 0, 0, 4)
        };

        var userValue = new TextBlock
        {
            Text = $"{userDisplayName} ({userSamAccountName})",
            Foreground = mutedTextBrush,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            Margin = new Avalonia.Thickness(0, 0, 0, 14)
        };

        var groupsSectionHeader = new TextBlock
        {
            Text = "Groups",
            FontSize = 14,
            FontWeight = Avalonia.Media.FontWeight.SemiBold,
            Foreground = primaryTextBrush,
            Margin = new Avalonia.Thickness(0, 0, 0, 4)
        };

        var selectedCountText = new TextBlock
        {
            Text = $"Groups Selected: {selectedCount}",
            Foreground = mutedTextBrush,
            Margin = new Avalonia.Thickness(0, 0, 0, 8)
        };

        var groupsList = new TextBlock
        {
            Text = string.Join(Environment.NewLine, selectedGroups.Select(g => $"• {g}")),
            Foreground = mutedTextBrush,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap
        };

        var details = new ScrollViewer
        {
            Content = new StackPanel
            {
                Spacing = 0,
                Children =
                {
                    userSectionHeader,
                    userValue,
                    groupsSectionHeader,
                    selectedCountText,
                    groupsList
                }
            }
        };
        Grid.SetRow(details, 2);

        var cancelBtn = new Button
        {
            Name = "CancelBtn",
            Content = "Cancel",
            Padding = new Avalonia.Thickness(16,10)
        };
        cancelBtn.Classes.Add("adt-secondary");

        var yesBtn = new Button
        {
            Name = "AddGroupsBtn",
            Content = "Add Groups",
            Padding = new Avalonia.Thickness(16,10)
        };
        yesBtn.Classes.Add("adt-primary");

        var buttons = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
            Margin = new Avalonia.Thickness(0, 12, 0, 0),
            Children =
            {
                cancelBtn,
                yesBtn
            }
        };
        Grid.SetRow(buttons, 3);

        var dialog = new Window
        {
            Width = 500,
            Height = 420,
            MinWidth = 450,
            MinHeight = 360,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Title = "Confirm Group Assignment",
            Icon = Icon,
            Background = windowBackground,
            Content = new Border
            {
                Background = cardBackground,
                BorderBrush = borderBrush,
                BorderThickness = new Avalonia.Thickness(1),
                CornerRadius = new Avalonia.CornerRadius(6),
                Margin = new Avalonia.Thickness(10),
                Padding = new Avalonia.Thickness(16),
                Child = new Grid
                {
                    RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"),
                    Children =
                    {
                        header,
                        intro,
                        details,
                        buttons
                    }
                }
            }
        };

        bool result = false;

        yesBtn.Click += (_, _) =>
        {
            result = true;
            dialog.Close();
        };

        cancelBtn.Click += (_, _) =>
        {
            result = false;
            dialog.Close();
        };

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

    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private void Done_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}

