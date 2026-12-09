using Avalonia.Controls;
using Avalonia.Interactivity;
using System;
using System.IO;
using System.Reflection;

namespace ADToolbox.UI.Views;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        SetBuildDate();
    }

    private void SetBuildDate()
    {
        if (this.FindControl<TextBlock>("BuildDateText") is not TextBlock buildDateText)
            return;

        try
        {
            var assemblyPath = Assembly.GetExecutingAssembly().Location;
            var buildDate = File.GetLastWriteTime(assemblyPath);
            buildDateText.Text = $"Build Date: {buildDate:MMM dd, yyyy}";
        }
        catch
        {
            buildDateText.Text = "Build Date: Sep 29, 2026";
        }
    }

    private void Close_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
