using System.Runtime.CompilerServices;
using ClearTask.App.ViewModels;
using ClearTask.Core;

namespace ClearTask.App.Tests;

// All process identities are synthetic. No Windows process or dialog is opened.
internal sealed class ViewModelScenario(params ProcessSnapshot[] snapshots)
    : IProcessFeed, IProcessDetailProvider, IProcessController
{
    public const string Reason = "테스트 앱이 아직 실행 중입니다. 강제 종료를 확인하세요.";
    public List<ProcessActionRequest> Actions { get; } = [];
    public List<string> Events { get; } = [];
    public MainViewModel Create() => new(this, this, this);

    public async IAsyncEnumerable<ProcessSnapshot> WatchAsync([EnumeratorCancellation] CancellationToken cancellation)
    {
        foreach (var snapshot in snapshots)
        {
            cancellation.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return snapshot;
        }
    }

    public Task<ProcessDetail?> GetDetailAsync(ProcessIdentity identity) =>
        Task.FromResult<ProcessDetail?>(new(identity, [], [], false, true, true, null,
            ParentState.Unavailable, SignatureState.ValidOfflineRevocationUnchecked, false,
            VerificationState.Verified, null, "Test Publisher"));

    public Task<ProcessActionResult> ExecuteAsync(ProcessActionRequest request, CancellationToken cancellation)
    {
        Actions.Add(request);
        Events.Add(request.AllowForceTerminateAfterTimeout ? "force" : "close");
        return Task.FromResult(request.AllowForceTerminateAfterTimeout
            ? new ProcessActionResult(ProcessActionOutcome.TerminatedForced, "종료 완료")
            : new ProcessActionResult(ProcessActionOutcome.StillRunningNeedsForceConfirm, Reason));
    }
}
