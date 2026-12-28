using System.Windows;

namespace ClearTask.App.Services;

public static class ThemeManager
{
    private const string LightUri = "Themes/Colors.Light.xaml";
    private const string DarkUri = "Themes/Colors.Dark.xaml";

    public static bool IsDark { get; private set; }

    public static void Apply(bool dark)
    {
        IsDark = dark;
        var dictionaries = Application.Current?.Resources?.MergedDictionaries;
        if (dictionaries is null || dictionaries.Count == 0)
            return;

        int existingIndex = -1;
        for (int i = 0; i < dictionaries.Count; i++)
        {
            var src = dictionaries[i].Source?.OriginalString;
            if (src is not null && src.Contains("Colors.", StringComparison.OrdinalIgnoreCase))
            {
                existingIndex = i;
                break;
            }
        }

        var next = new ResourceDictionary
        {
            Source = new Uri(dark ? DarkUri : LightUri, UriKind.Relative)
        };

        if (existingIndex >= 0)
            dictionaries[existingIndex] = next;
        else
            dictionaries.Insert(0, next);

        WindowChromeHelper.ApplyToOpenWindows(dark);
    }
}
