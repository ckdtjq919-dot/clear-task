using System.Windows;
using ClearTask.App.Services;
using ClearTask.App.ViewModels;
using ClearTask.App.Views;

namespace ClearTask.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Phase 1 UI Composition Root:
        // Uses MockProcessFeed until ClearTask.Windows + ClearTask.ProcessDb merge into main.
        var feed = new MockProcessFeed();
        var viewModel = new MainViewModel(feed, feed);
        var window = new MainWindow(viewModel);
        MainWindow = window;
        window.Show();
    }
}
