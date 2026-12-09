using Avalonia.Data.Converters;
using System;
using System.Globalization;

namespace ADToolbox.UI.Converters;

public class DNToDisplayNameConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo? culture)
    {
        if (value is not string dn || string.IsNullOrEmpty(dn))
            return value;

        // DN format: CN=username,OU=...,DC=...
        // Extract just the CN part
        try
        {
            var cnPart = dn.Split(',')[0];  // Get "CN=username"
            var displayName = cnPart.Substring("CN=".Length);  // Remove "CN=" prefix
            return displayName;
        }
        catch
        {
            return dn;  // Fallback to full DN if parsing fails
        }
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo? culture)
    {
        throw new NotImplementedException();
    }
}
