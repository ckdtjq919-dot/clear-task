using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using ClearTask.Core;

namespace ClearTask.App.Converters;

public sealed class SafetyLevelToBrushConverter : IValueConverter
{
    public string Role { get; set; } = "Background";

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var level = value as SafetyLevel?;
        string prefix = level switch
        {
            SafetyLevel.Safe => "Safe",
            SafetyLevel.Caution => "Caution",
            SafetyLevel.Discouraged => "Discouraged",
            SafetyLevel.Forbidden => "Forbidden",
            _ => "Unknown"
        };

        string suffix = Role switch
        {
            "Foreground" => "FgBrush",
            "Border" => "BorderBrush",
            _ => "BgBrush"
        };

        if (Application.Current?.TryFindResource(prefix + suffix) is Brush brush)
            return brush;

        return Brushes.Transparent;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class SafetyLevelToIconConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        string key = (value as SafetyLevel?) switch
        {
            SafetyLevel.Safe => "IconSafe",
            SafetyLevel.Caution => "IconCaution",
            SafetyLevel.Discouraged => "IconDiscouraged",
            SafetyLevel.Forbidden => "IconForbidden",
            _ => "IconUnknown"
        };

        if (Application.Current?.TryFindResource(key) is Geometry geometry)
            return geometry;

        return Geometry.Empty;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool flag = value is bool b && b;
        if (Invert)
            flag = !flag;
        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class NullOrEmptyToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool hasContent = value switch
        {
            null => false,
            string text => !string.IsNullOrWhiteSpace(text),
            System.Collections.ICollection collection => collection.Count > 0,
            _ => true
        };

        if (Invert)
            hasContent = !hasContent;

        return hasContent ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
