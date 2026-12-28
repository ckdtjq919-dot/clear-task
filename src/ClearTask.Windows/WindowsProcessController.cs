using System.ComponentModel;
using ClearTask.Core;
using static ClearTask.Core.ProcessActionOutcome;

namespace ClearTask.Windows;

internal interface IControlTarget : IDisposable
{
    ProcessEvidence Inspect();
    ProcessActionOutcome? Check();
    ProcessActionOutcome? RequestClose(out bool windowless);
    ProcessActionOutcome? ForceClose(bool allowResponsive);
    Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellation);
    ProcessActionOutcome RestartExplorer();
}

public sealed class WindowsProcessController : IProcessController
{
    private readonly IProcessDatabase database;
    private readonly IProcessMatcher matcher;
    private readonly Func<ProcessIdentity, bool, IControlTarget> open;
    private readonly TimeSpan timeout;
    private readonly ProcessLanguage processLanguage;
    private readonly SemaphoreSlim gate = new(1);
    // One short-lived, single-use confirmation per identity, scoped to this controller.
    private readonly record struct Confirmation(long Expires, bool Safe, bool Windowless);
    private readonly Dictionary<ProcessIdentity, Confirmation> pending = [];

    public WindowsProcessController(IProcessDatabase database, IProcessMatcher matcher,
        string language = "ko", TimeSpan? timeout = null,
        Func<string>? languageProvider = null)
        : this(database, matcher, (id, force) => new ControlTarget(id, force), language, timeout, languageProvider) { }

    internal WindowsProcessController(IProcessDatabase database, IProcessMatcher matcher,
        Func<ProcessIdentity, bool, IControlTarget> open, string language = "ko", TimeSpan? timeout = null,
        Func<string>? languageProvider = null)
    {
        this.database = database;
        this.matcher = matcher;
        this.open = open;
        processLanguage = new(language, languageProvider);
        this.timeout = timeout ?? TimeSpan.FromSeconds(5);
        if (this.timeout <= TimeSpan.Zero || this.timeout > TimeSpan.FromMinutes(1))
            throw new ArgumentOutOfRangeException(nameof(timeout));
    }

    public async Task<ProcessActionResult> ExecuteAsync(ProcessActionRequest request, CancellationToken cancellation)
    {
        await gate.WaitAsync(cancellation).ConfigureAwait(false);
        try
        {
            var outcome = await Task.Run(() => Execute(request, cancellation), cancellation).ConfigureAwait(false);
            return Result(outcome, pending.GetValueOrDefault(request.Identity));
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 5) { return Result(AccessDenied); }
        catch (UnauthorizedAccessException) { return Result(AccessDenied); }
        catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException)
        {
            return Result(Failed);
        }
        finally { gate.Release(); }
    }

    private async Task<ProcessActionOutcome> Execute(ProcessActionRequest request, CancellationToken token)
    {
        var (id, action, force) = request;
        foreach (var expired in pending.Where(p => Environment.TickCount64 >= p.Value.Expires).Select(p => p.Key).ToArray())
            pending.Remove(expired);
        bool confirmed = pending.Remove(id, out var prior);
        if (id.ProcessId is 0 or 4 || id.ProcessId == Environment.ProcessId || id.CreationTimeUtcFileTime <= 0 ||
            action is not (RecommendedAction.Close or RecommendedAction.Restart) ||
            (force && (!confirmed || action != RecommendedAction.Close)) || database.Errors.Count != 0)
            return BlockedBySafetyPolicy;

        using var target = open(id, force);
        if (target.Check() is { } invalid) return invalid;
        var evidence = target.Inspect(); // Fresh path, SCM, parent and uncached file signature.
        if (evidence.Path == null || evidence.HostedServices == null ||
            evidence.Signature.State != SignatureState.ValidOfflineRevocationUnchecked)
            return BlockedBySafetyPolicy;
        var match = matcher.Match(database, evidence);
        if (!ActionPolicy.Allows(id, evidence.ExecutableName, evidence.Critical,
            evidence.HostedServices.Count > 1, match, action)) return BlockedBySafetyPolicy;

        token.ThrowIfCancellationRequested();
        if (target.Check() is { } changed) return changed;
        if (action == RecommendedAction.Restart)
        {
            if (!evidence.Signature.IsMicrosoftSigned || !string.Equals(evidence.Path,
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
                StringComparison.OrdinalIgnoreCase)) return BlockedBySafetyPolicy;
            return target.RestartExplorer();
        }

        bool safe = match.Decision.Level == SafetyLevel.Safe && match.Rules.All(r =>
            r.Safety.Level == SafetyLevel.Safe && r.Safety.DataLossRisk == false);
        if (force)
        {
            if (Environment.TickCount64 >= prior.Expires || (prior.Windowless && !safe))
                return BlockedBySafetyPolicy;
            if (target.ForceClose(prior.Safe && safe) is { } error) return error;
            return await target.WaitAsync(timeout, CancellationToken.None).ConfigureAwait(false)
                ? TerminatedForced : Failed;
        }

        if (target.RequestClose(out bool windowless) is { } failure) return failure;
        if (windowless && !safe) return BlockedBySafetyPolicy;
        if (!windowless && await target.WaitAsync(timeout, token).ConfigureAwait(false)) return ClosedGracefully;
        token.ThrowIfCancellationRequested();
        if (target.Check() is { } stale) return stale;
        pending[id] = new(Environment.TickCount64 + 60_000, safe, windowless);
        return StillRunningNeedsForceConfirm;
    }

    private ProcessActionResult Result(ProcessActionOutcome outcome, Confirmation prior = default)
    {
        var (ko, en) = outcome switch
        {
            ClosedGracefully => ("프로그램이 정상적으로 종료됐습니다.", "The app closed normally."),
            TerminatedForced => ("프로그램을 강제 종료했습니다.", "The app was forcibly closed."),
            Restarted => ("Windows 탐색기를 다시 시작했습니다.", "Windows Explorer restarted."),
            StillRunningNeedsForceConfirm when prior.Windowless => ("창이 없는 백그라운드 프로그램입니다. 강제 종료를 확인하면 종료합니다.",
                "This background app has no window. Confirm that you want to force it to close."),
            StillRunningNeedsForceConfirm when prior.Safe => ("프로그램이 아직 실행 중입니다. 강제 종료를 확인하면 종료합니다.",
                "The app is still running. Confirm that you want to force it to close."),
            StillRunningNeedsForceConfirm => ("아직 실행 중입니다. 저장 창을 확인하세요. 응답이 없을 때만 강제 종료를 다시 확인하세요. 저장하지 않은 내용이 사라질 수 있습니다.",
                "The app is still running. Check for a prompt to save your work. Only force the app to close if it is not responding. Unsaved work may be lost."),
            BlockedBySafetyPolicy => ("안전 조건을 충족하지 않아 작업을 차단했습니다.", "Safety checks blocked this action."),
            ProcessExitedOrReused => ("프로그램이 종료됐거나 다른 프로세스로 바뀌었습니다.", "The process exited or its ID was reused."),
            AccessDenied => ("이 프로그램을 제어할 권한이 없습니다.", "Access to this process was denied."),
            _ => ("작업 완료를 확인할 수 없습니다.", "The action could not be confirmed.")
        };
        return new(outcome, ProcessRules.Text(processLanguage.Current, ko, en));
    }
}
