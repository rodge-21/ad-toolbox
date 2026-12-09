using System;
using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace ADToolbox.UI.Converters;

public class StatusToColorConverter : IValueConverter
{
    private static bool IsErrorStatus(string status)
    {
        // Red for error messages
        return status.Contains("failed", StringComparison.OrdinalIgnoreCase) ||
               status.Contains("error", StringComparison.OrdinalIgnoreCase) ||
               (!status.Equals("Ready", StringComparison.OrdinalIgnoreCase) &&
                !status.StartsWith("Authenticating", StringComparison.OrdinalIgnoreCase) &&
                !status.Equals("Authentication successful.", StringComparison.OrdinalIgnoreCase));
    }

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo? culture)
    {
        if (value is not string status)
            return new SolidColorBrush(Colors.Gray);

        // Green for success/ready states, Red for errors
        return IsErrorStatus(status)
            ? new SolidColorBrush(Color.Parse("#A00000"))  // Dark red
            : new SolidColorBrush(Color.Parse("#2D7D2D")); // Dark green
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo? culture)
    {
        throw new NotImplementedException();
    }
}

public class StatusToBackgroundColorConverter : IValueConverter
{
    private static bool IsErrorStatus(string status)
    {
        // Red for error messages
        return status.Contains("failed", StringComparison.OrdinalIgnoreCase) ||
               status.Contains("error", StringComparison.OrdinalIgnoreCase) ||
               (!status.Equals("Ready", StringComparison.OrdinalIgnoreCase) &&
                !status.StartsWith("Authenticating", StringComparison.OrdinalIgnoreCase) &&
                !status.Equals("Authentication successful.", StringComparison.OrdinalIgnoreCase));
    }

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo? culture)
    {
        if (value is not string status)
            return new SolidColorBrush(Colors.Gray);

        // Dark green background for success/ready, Dark red for errors
        return IsErrorStatus(status)
            ? new SolidColorBrush(Color.Parse("#3C2C2C"))  // Very dark red
            : new SolidColorBrush(Color.Parse("#1A3A1A")); // Very dark green
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo? culture)
    {
        throw new NotImplementedException();
    }
}

public class StatusToTextColorConverter : IValueConverter
{
    private static bool IsErrorStatus(string status)
    {
        // Red for error messages
        return status.Contains("failed", StringComparison.OrdinalIgnoreCase) ||
               status.Contains("error", StringComparison.OrdinalIgnoreCase) ||
               (!status.Equals("Ready", StringComparison.OrdinalIgnoreCase) &&
                !status.StartsWith("Authenticating", StringComparison.OrdinalIgnoreCase) &&
                !status.Equals("Authentication successful.", StringComparison.OrdinalIgnoreCase));
    }

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo? culture)
    {
        if (value is not string status)
            return new SolidColorBrush(Colors.White);

        // Light green for success/ready, Light red for errors
        return IsErrorStatus(status)
            ? new SolidColorBrush(Color.Parse("#FF6B6B"))  // Light red
            : new SolidColorBrush(Color.Parse("#5FE75F")); // Light green
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo? culture)
    {
        throw new NotImplementedException();
    }
}
