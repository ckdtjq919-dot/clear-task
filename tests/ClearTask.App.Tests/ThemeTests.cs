using System.Globalization;
using System.Windows;
using System.Windows.Media;
using ClearTask.App.Converters;
using ClearTask.App.Services;
using ClearTask.App.Views;
using ClearTask.Core;
using Xunit;

namespace ClearTask.App.Tests;

[Collection(nameof(WpfHost))]
public sealed class ThemeTests(WpfHost host)
{
    [Fact]
    public Task ToggleReplacesPaletteAndResolvesSafetyResources() => host.OnUiThread(() =>
    {
        using var vm = new ViewModelScenario().Create();
        try
        {
            Assert.False(ThemeManager.IsDark);
            foreach (bool dark in new[] { true, false })
            {
                vm.IsDarkTheme = dark;
                Assert.Equal(dark, ThemeManager.IsDark);
                Assert.Equal(dark ? "Light Mode" : "Dark Mode", vm.ThemeToggleLabel);
                var palette = Assert.Single(Application.Current.Resources.MergedDictionaries,
                    d => d.Source?.OriginalString.Contains("Colors.") == true);
                Assert.EndsWith(dark ? "Colors.Dark.xaml" : "Colors.Light.xaml", palette.Source.OriginalString);
                foreach (var level in Enum.GetValues<SafetyLevel>().Cast<SafetyLevel?>().Append(null))
                    AssertSafetyResources(level);
            }
        }
        finally
        {
            vm.IsDarkTheme = false;
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task ToggleLanguageSwapsStringDictionaryAndLabels() => host.OnUiThread(async () =>
    {
        using var vm = new ViewModelScenario(ViewModelScenario.Snapshot(1, ViewModelScenario.Row(1))).Create();
        try
        {
            await vm.StartAsync();
            var row = Assert.Single(ViewModelScenario.Visible(vm));
            Assert.Equal("en", LocalizationManager.CurrentLanguage);
            Assert.False(vm.IsKorean);
            Assert.Equal("한국어", vm.LanguageToggleLabel);
            Assert.Equal("Safe", row.SafetyBadgeText);
            Assert.Equal("Live", vm.LiveStatusText);
            Assert.Equal("Group by App", vm.GroupingToggleLabel);

            vm.ToggleLanguageCommand.Execute(null);
            Assert.Equal("ko", LocalizationManager.CurrentLanguage);
            Assert.True(vm.IsKorean);
            Assert.Equal("English", vm.LanguageToggleLabel);
            Assert.Equal("안전", row.SafetyBadgeText);
            Assert.Equal("실시간", vm.LiveStatusText);
            Assert.Equal("앱 단위 묶음", vm.GroupingToggleLabel);
            Assert.Equal("다크 모드", vm.ThemeToggleLabel);
            var koDict = Assert.Single(Application.Current.Resources.MergedDictionaries,
                d => d.Source?.OriginalString.Contains("Strings.") == true);
            Assert.EndsWith("Strings.ko.xaml", koDict.Source.OriginalString);

            vm.ToggleLanguageCommand.Execute(null);
            Assert.Equal("en", LocalizationManager.CurrentLanguage);
            Assert.False(vm.IsKorean);
            Assert.Equal("Safe", row.SafetyBadgeText);
            var enDict = Assert.Single(Application.Current.Resources.MergedDictionaries,
                d => d.Source?.OriginalString.Contains("Strings.") == true);
            Assert.EndsWith("Strings.en.xaml", enDict.Source.OriginalString);
        }
        finally
        {
            vm.CurrentLanguage = "en";
        }
    });

    private static void AssertSafetyResources(SafetyLevel? level)
    {
        var app = Application.Current;
        string prefix = level?.ToString() ?? "Unknown";
        foreach (var (key, role) in new[] { ("Bg", "Background"), ("Fg", "Foreground"), ("Border", "Border") })
        {
            var converter = Assert.IsType<SafetyLevelToBrushConverter>(app.FindResource($"Safety{key}Converter"));
            Assert.Equal(role, converter.Role);
            var brush = Assert.IsType<SolidColorBrush>(
                converter.Convert(level, typeof(Brush), null, CultureInfo.InvariantCulture));
            Assert.Same(app.FindResource($"{prefix}{key}Brush"), brush);
            Assert.True(brush.Opacity > 0 && brush.Color.A > 0);
        }
        var icons = Assert.IsType<SafetyLevelToIconConverter>(app.FindResource("SafetyIconConverter"));
        var icon = Assert.IsAssignableFrom<Geometry>(
            icons.Convert(level, typeof(Geometry), null, CultureInfo.InvariantCulture));
        Assert.Same(app.FindResource($"Icon{prefix}"), icon);
        Assert.False(icon.IsEmpty());
    }

    [Theory]
    [InlineData(ActionDialogMode.GracefulClose, false)]
    [InlineData(ActionDialogMode.GracefulClose, true)]
    [InlineData(ActionDialogMode.RestartExplorer, false)]
    [InlineData(ActionDialogMode.RestartExplorer, true)]
    [InlineData(ActionDialogMode.ForceTerminateAfterTimeout, false)]
    [InlineData(ActionDialogMode.ForceTerminateAfterTimeout, true)]
    public Task ConfirmationDialogConstructsWithoutShowing(ActionDialogMode mode, bool dark) =>
        host.OnUiThread(() =>
        {
            try
            {
                ThemeManager.Apply(dark);
                bool restart = mode == ActionDialogMode.RestartExplorer;
                var request = new ActionDialogRequest(mode, "Test", restart ? "explorer.exe" : "test.exe",
                    42, SafetyLevel.Caution, "주의", "테스트 작업", !restart, restart,
                    mode == ActionDialogMode.ForceTerminateAfterTimeout ? ViewModelScenario.Reason : null);
                var dialog = new ActionConfirmDialog(request);
                try
                {
                    Assert.False(dialog.IsVisible);
                    Assert.NotNull(dialog.Content);
                }
                finally
                {
                    dialog.Close();
                }
            }
            finally
            {
                ThemeManager.Apply(false);
            }
            return Task.CompletedTask;
        });
}
