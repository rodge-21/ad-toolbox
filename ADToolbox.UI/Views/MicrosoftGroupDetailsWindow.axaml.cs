using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ADToolbox.Core.Models;
using ADToolbox.UI.ViewModels;

namespace ADToolbox.UI.Views;

public partial class MicrosoftGroupDetailsWindow : Window
{
    public MicrosoftGroupDetailsWindow()
    {
        InitializeComponent();
        KeyDown += MicrosoftGroupDetailsWindow_KeyDown;
    }

    private void Close_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private void MicrosoftGroupDetailsWindow_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }

    private void MembersGrid_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is not MicrosoftGroupDetailsWindowViewModel viewModel)
            return;

        var selectedMember = viewModel.SelectedMember;
        if (selectedMember is null && sender is DataGrid grid)
        {
            selectedMember = grid.SelectedItem as MicrosoftEntraUserInfo;
        }

        if (selectedMember is null || string.IsNullOrWhiteSpace(selectedMember.Id))
            return;

        viewModel.OnMemberDoubleClick(selectedMember);

        var userWindow = new MicrosoftUserDetailsWindow
        {
            DataContext = new MicrosoftUserDetailsWindowViewModel(viewModel.GraphSessionContext, new MicrosoftEntraUserInfo
            {
                Id = selectedMember.Id,
                DisplayName = selectedMember.DisplayName,
                UserPrincipalName = selectedMember.UserPrincipalName,
                Mail = selectedMember.Mail,
                AccountEnabled = selectedMember.AccountEnabled
            })
        };

        userWindow.Show(this);
    }
}
