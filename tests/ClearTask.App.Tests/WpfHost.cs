using System.Windows;
using System.Windows.Threading;
using Xunit;

namespace ClearTask.App.Tests;

// StartAsync posts snapshots to Application.Current.Dispatcher. Host a real dispatcher
// on one STA thread without starting App.xaml, showing a window or requesting elevation.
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
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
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
