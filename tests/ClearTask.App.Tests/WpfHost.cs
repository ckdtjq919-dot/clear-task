using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using Xunit;

namespace ClearTask.App.Tests;

[CollectionDefinition(nameof(WpfHost))]
public sealed class WpfCollection : ICollectionFixture<WpfHost> { }

public sealed class WpfHost : IAsyncLifetime
{
    private readonly TaskCompletionSource<Dispatcher> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    public Task InitializeAsync()
    {
        var thread = new Thread(Run) { IsBackground = true, Name = "ClearTask headless WPF tests" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return ready.Task.WaitAsync(Timeout);
    }

    private void Run()
    {
        try
        {
            // WPF only permits an explicit resource assembly when there is no entry assembly.
            var entry = Assembly.GetEntryAssembly();
            try
            {
                Assembly.SetEntryAssembly(null);
                Application.ResourceAssembly = typeof(App).Assembly;
            }
            finally
            {
                Assembly.SetEntryAssembly(entry);
            }

            // Application queues OnStartup in its constructor. Cancel it before pumping
            // the dispatcher so the production feed and window never start.
            var hooks = Dispatcher.CurrentDispatcher.Hooks;
            List<DispatcherOperation> posted = [];
            void Capture(object? sender, DispatcherHookEventArgs e) => posted.Add(e.Operation);
            hooks.OperationPosted += Capture;
            var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            hooks.OperationPosted -= Capture;
            var startup = posted.Single();
            if (!startup.Abort())
                throw new InvalidOperationException("Could not suppress App.OnStartup.");
            app.InitializeComponent();
            ready.SetResult(app.Dispatcher);
            app.Run();
            stopped.TrySetResult();
        }
        catch (Exception error)
        {
            ready.TrySetException(error);
            stopped.TrySetException(error);
        }
    }

    public async Task OnUiThread(Func<Task> test)
    {
        var dispatcher = await ready.Task;
        await dispatcher.InvokeAsync(test).Task.Unwrap().WaitAsync(Timeout);
    }

    public async Task DisposeAsync()
    {
        if (ready.Task.IsCompletedSuccessfully)
        {
            var dispatcher = await ready.Task;
            await dispatcher.InvokeAsync(() => Application.Current.Shutdown()).Task.WaitAsync(Timeout);
            await stopped.Task.WaitAsync(Timeout);
        }
    }
}
