using System.Windows;

namespace ClearTask.App.Services;

/// <summary>
/// Manages live English (default) / Korean string dictionary switching with zero restart.
/// </summary>
public static class LocalizationManager
{
    private const string EnUri = "Resources/Strings.en.xaml";
    private const string KoUri = "Resources/Strings.ko.xaml";

    public static string CurrentLanguage { get; private set; } = "en";
    public static bool IsKorean => CurrentLanguage.Equals("ko", StringComparison.OrdinalIgnoreCase);

    public static string Normalize(string? language) =>
        language?.Split('-')[0].Equals("ko", StringComparison.OrdinalIgnoreCase) == true ? "ko" : "en";

    public static string T(string en, string ko) => IsKorean ? ko : en;

    public static void Apply(string? language)
    {
        string normalized = Normalize(language);
        CurrentLanguage = normalized;

        var dictionaries = Application.Current?.Resources?.MergedDictionaries;
        if (dictionaries is null || dictionaries.Count == 0)
            return;

        int existingIndex = -1;
        for (int i = 0; i < dictionaries.Count; i++)
        {
            var src = dictionaries[i].Source?.OriginalString;
            if (src is not null && src.Contains("Strings.", StringComparison.OrdinalIgnoreCase))
            {
                existingIndex = i;
                break;
            }
        }

        var next = new ResourceDictionary
        {
            Source = new Uri(normalized == "ko" ? KoUri : EnUri, UriKind.Relative)
        };

        if (existingIndex >= 0)
            dictionaries[existingIndex] = next;
        else
            dictionaries.Add(next);
    }
}
