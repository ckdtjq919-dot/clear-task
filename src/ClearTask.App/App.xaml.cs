using System.IO;
using System.Windows;
using ClearTask.App.Services;
using ClearTask.App.ViewModels;
using ClearTask.App.Views;
using ClearTask.Core;
using ClearTask.ProcessDb;
using ClearTask.Windows;

namespace ClearTask.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        bool useMock = e.Args.Any(a => a.Equals("--mock", StringComparison.OrdinalIgnoreCase));
        bool readOnly = e.Args.Any(a => a.Equals("--read-only", StringComparison.OrdinalIgnoreCase));

        MainViewModel viewModel;
        if (useMock)
        {
            var mock = new MockProcessFeed();
            viewModel = new MainViewModel(mock, mock, readOnly ? null : mock,
                modeBadgeText: readOnly ? "Mock 미리보기 (읽기 전용)" : "Mock 미리보기 모드");
        }
        else
        {
            string dbRoot = Path.Combine(AppContext.BaseDirectory, "process-db");
            var database = ProcessDatabase.Load(dbRoot);
            var matcher = new ProcessMatcher();
            bool minimized = false;

            var feed = new WindowsProcessFeed(
                language: "ko",
                intervalProvider: () => minimized ? TimeSpan.FromSeconds(4) : TimeSpan.FromSeconds(1),
                database: database,
                matcher: matcher,
                enableActions: !readOnly);

            IProcessController? controller = readOnly
                ? null
                : new WindowsProcessController(database, matcher, language: "ko");

            string? dbNotice = database.Errors.Count > 0
                ? $"프로세스 DB 일부를 불러오지 못해 작업 제어가 안전 잠금되었습니다 ({string.Join(", ", database.Errors)})"
                : null;

            string badge = readOnly ? "읽기 전용 모니터링" : "안전 모니터링 · 제어";
            viewModel = new MainViewModel(feed, feed, controller, badge, dbNotice);
            viewModel.MinimizedChanged += isMin => minimized = isMin;
        }

        var window = new MainWindow(viewModel);
        MainWindow = window;
        window.Show();
    }
}
