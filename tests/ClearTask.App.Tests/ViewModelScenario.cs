using System.Runtime.CompilerServices;
using ClearTask.App.ViewModels;
using ClearTask.Core;

namespace ClearTask.App.Tests;

// All process identities are synthetic. No Windows process or dialog is opened.
internal sealed class ViewModelScenario(params ProcessSnapshot[] snapshots)
    : IProcessFeed, IProcessDetailProvider, IProcessController
{
    public static ProcessRow Row(uint pid) => new(new(pid, 1000 + pid), pid,
        "chrome.exe", "Chrome", "Example Publisher", "browser", "app.chrome", ["browser"],
        2, 1024, VerificationState.Verified, "확인", SafetyLevel.Safe, "웹 브라우저",
        "탭 닫힘", RecommendedAction.Close, true);

    public static ProcessSnapshot Snapshot(long sequence, params ProcessRow[] rows) =>
        new(sequence, DateTimeOffset.UnixEpoch.AddSeconds(sequence), new(sequence, 1000, 500, false), rows);

    public static ProcessItemViewModel[] Visible(MainViewModel vm) =>
        vm.ProcessesView.Cast<ProcessItemViewModel>().ToArray();

    public const string Reason = "테스트 앱이 아직 실행 중입니다. 강제 종료를 확인하세요.";
    public Exception? FeedFailure { get; init; }
    public Dictionary<ProcessIdentity, ProcessDetail> Details { get; } = [];
    public List<ProcessActionRequest> Actions { get; } = [];
    public List<string> Events { get; } = [];
    public MainViewModel Create() => new(this, this, this);

    public async IAsyncEnumerable<ProcessSnapshot> WatchAsync([EnumeratorCancellation] CancellationToken cancellation)
    {
        if (FeedFailure is not null)
            throw FeedFailure;

        foreach (var snapshot in snapshots)
        {
            cancellation.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return snapshot;
        }
    }

    public Task<ProcessDetail?> GetDetailAsync(ProcessIdentity identity) =>
        Task.FromResult<ProcessDetail?>(Details.TryGetValue(identity, out var detail) ? detail : DefaultDetail(identity));

    public static ProcessDetail DefaultDetail(ProcessIdentity identity) =>
        new(identity, [], [], false, true, true, null,
            ParentState.Unavailable, SignatureState.ValidOfflineRevocationUnchecked, false,
            VerificationState.Verified, null, "Test Publisher");

    public Task<ProcessActionResult> ExecuteAsync(ProcessActionRequest request, CancellationToken cancellation)
    {
        Actions.Add(request);
        Events.Add(request.AllowForceTerminateAfterTimeout ? "force" : "close");
        return Task.FromResult(request.AllowForceTerminateAfterTimeout
            ? new ProcessActionResult(ProcessActionOutcome.TerminatedForced, "종료 완료")
            : new ProcessActionResult(ProcessActionOutcome.StillRunningNeedsForceConfirm, Reason));
    }
}
