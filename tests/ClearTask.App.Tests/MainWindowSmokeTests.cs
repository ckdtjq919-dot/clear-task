using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClearTask.App.Controls;
using ClearTask.App.ViewModels;
using ClearTask.App.Views;
using ClearTask.Core;
using Xunit;
using static ClearTask.App.Tests.ViewModelScenario;

namespace ClearTask.App.Tests;

[Collection(nameof(WpfHost))]
public sealed class MainWindowSmokeTests(WpfHost host)
{
    [Fact]
    public Task BoundWindowLaysOutMemoryBarsAndSelectedDetails() => host.OnUiThread(async () =>
    {
        var app = Application.Current;
        Assert.Same(typeof(App).Assembly, Application.ResourceAssembly);
        foreach (var file in new[] { "Colors.Light.xaml", "Icons.xaml", "Styles.xaml", "Strings.en.xaml" })
            Assert.Contains(app.Resources.MergedDictionaries, d => d.Source.OriginalString.EndsWith(file));

        var normal = Row(1) with { DisplayName = "Service host", GroupId = null, PrivateWorkingSetBytes = 512L << 20 };
        var mismatch = Row(4) with { DisplayName = "Mismatch", Verification = VerificationState.Mismatch, Level = null, CanClose = false };
        var denied = Row(5) with { DisplayName = "Restricted", Verification = VerificationState.AccessDenied, Level = null, CanClose = false };
        var scenario = new ViewModelScenario(Snapshot(1, normal, Row(2), Row(3), mismatch, denied) with
        {
            Summary = new(25, 8L << 30, 3L << 30, false)
        });
        var normalId = normal.Identity!.Value;
        var mismatchId = mismatch.Identity!.Value;
        var deniedId = denied.Identity!.Value;
        scenario.Details[normalId] = DefaultDetail(normalId) with { HostedServices = ["TestService"] };
        scenario.Details[mismatchId] = DefaultDetail(mismatchId) with
        {
            Verification = VerificationState.Mismatch, MismatchReasons = ["Unexpected path"]
        };
        scenario.Details[deniedId] = DefaultDetail(deniedId) with
        {
            Verification = VerificationState.AccessDenied, HostedServices = null
        };

        using var vm = scenario.Create();
        PresentationTraceSources.Refresh();
        var sources = new[] { PresentationTraceSources.DataBindingSource, PresentationTraceSources.ResourceDictionarySource };
        var levels = sources.ToDictionary(s => s, s => s.Switch.Level);
        using var errors = new StringWriter();
        using var listener = new TextWriterTraceListener(errors);
        foreach (var source in sources)
        {
            source.Listeners.Add(listener);
            source.Switch.Level = SourceLevels.Error;
        }
        MainWindow? window = null;
        try
        {
            window = new MainWindow(vm);
            Assert.Same(vm, window.DataContext);
            Assert.Same(app.FindResource("CanvasBgBrush"), window.Background);
            Assert.Equal(app.FindResource("StrAppTitle"), window.Title);
            var icon = Assert.IsAssignableFrom<BitmapSource>(window.Icon);
            Assert.True(icon.PixelWidth > 0);
            Assert.Equal("pack://application:,,,/ClearTask;component/Assets/cleartask.ico", icon.ToString());
            await vm.StartAsync();
            Assert.Null(vm.FeedErrorMessage);
            var root = Assert.IsType<Grid>(window.Content);
            await Layout(window, root);
            var bars = Descendants<ProgressBar>(root).ToArray();
            AssertBar(bars, vm, nameof(vm.MemoryUsagePercent), 37.5);
            var rows = Visible(vm);
            Assert.Equal(4, rows.Length);
            Assert.Single(rows, r => r.IsGroupRow);
            foreach (var row in rows)
                AssertBar(bars, row, nameof(row.MemoryBarPercent), row.MemoryBarPercent);

            var panel = Assert.Single(Descendants<ProcessDetailPanel>(root));
            foreach (var row in rows)
            {
                vm.SelectedProcess = row;
                await Layout(window, root);
                var detail = vm.DetailViewModel;
                Assert.Same(row, detail.Item);
                Assert.Equal(row.IsGroupRow, detail.IsGroupSelection);
                Assert.Contains(Descendants<TextBlock>(panel),
                    t => t.DataContext == detail && t.Text == row.DisplayName && t.ActualWidth > 0);
                if (row.IsGroupRow)
                    AssertItems(panel, nameof(detail.GroupMemberSummaries), detail.GroupMemberSummaries);
                else if (row.Identity == normalId)
                    AssertItems(panel, nameof(detail.HostedServices), ["TestService"]);
                else if (row.Identity == mismatchId)
                    AssertItems(panel, nameof(detail.MismatchReasons), ["Unexpected path"]);
                else
                {
                    Assert.Equal(deniedId, row.Identity);
                    Assert.True(detail.IsAccessDenied);
                    Assert.Contains(Descendants<Border>(panel), b =>
                        b.GetBindingExpression(UIElement.VisibilityProperty)?.ParentBinding.Path.Path ==
                        nameof(detail.IsAccessDenied) && b.Visibility == Visibility.Visible && b.ActualWidth > 0);
                }
            }
            Assert.False(window.IsVisible);
            Assert.Empty(errors.ToString());
        }
        finally
        {
            foreach (var (source, level) in levels)
            {
                source.Switch.Level = level;
                source.Listeners.Remove(listener);
            }
            window?.Close();
        }
    });

    private static async Task Layout(Window window, Grid root)
    {
        var size = new Size(1280, 800);
        window.ApplyTemplate();
        window.Measure(size);
        window.Arrange(new Rect(size));
        window.UpdateLayout();
        // A never-shown Window can skip layout. Explicitly realize its content and row templates.
        root.Measure(size);
        root.Arrange(new Rect(size));
        root.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        root.UpdateLayout();
    }

    private static void AssertBar(ProgressBar[] bars, object context, string path, double expected)
    {
        var bar = Assert.Single(bars, b => b.DataContext == context &&
            b.GetBindingExpression(ProgressBar.ValueProperty)?.ParentBinding.Path.Path == path);
        var binding = bar.GetBindingExpression(ProgressBar.ValueProperty)!;
        Assert.Equal(BindingMode.OneWay, binding.ParentBinding.Mode);
        Assert.Equal(BindingStatus.Active, binding.Status);
        Assert.Equal(expected, bar.Value);
        Assert.True(bar.Value > 0);
    }

    private static void AssertItems(ProcessDetailPanel panel, string path, IReadOnlyList<string> expected)
    {
        var list = Assert.Single(Descendants<ItemsControl>(panel), c =>
            c.GetBindingExpression(ItemsControl.ItemsSourceProperty)?.ParentBinding.Path.Path == path);
        Assert.NotEmpty(expected);
        Assert.Equal(expected, list.Items.Cast<string>());
        Assert.True(list.ActualHeight > 0);
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match)
                yield return match;
            foreach (var descendant in Descendants<T>(child))
                yield return descendant;
        }
    }
}
