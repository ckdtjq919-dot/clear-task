namespace ClearTask.Core;

public sealed record ProcessActionRequest(ProcessIdentity Identity, RecommendedAction Action,
    bool AllowForceTerminateAfterTimeout);

public enum ProcessActionOutcome
{
    ClosedGracefully, TerminatedForced, Restarted, StillRunningNeedsForceConfirm,
    BlockedBySafetyPolicy, ProcessExitedOrReused, AccessDenied, Failed
}

public sealed record ProcessActionResult(ProcessActionOutcome Outcome, string Message);

public interface IProcessController
{
    Task<ProcessActionResult> ExecuteAsync(ProcessActionRequest request, CancellationToken cancellation);
}

public static class ActionPolicy
{
    public static bool Allows(ProcessIdentity id, string name, bool? critical, bool shared,
        MatchResult? match, RecommendedAction action)
    {
        if (id.ProcessId is 0 or 4 || id.ProcessId == Environment.ProcessId || id.CreationTimeUtcFileTime <= 0 ||
            critical != false || shared || match?.Verification != VerificationState.Verified ||
            match.Decision.Level is not (SafetyLevel.Safe or SafetyLevel.Caution) ||
            match.Decision.RecommendedAction != action || match.Rules.Count == 0 ||
            match.Rules.Any(r => r.VerificationStatus != "verified" || !r.Match.Signature.Required ||
                r.Safety.Level is not (SafetyLevel.Safe or SafetyLevel.Caution) || r.Safety.Action != action))
            return false;

        return name.ToLowerInvariant() switch
        {
            "svchost.exe" or "csrss.exe" or "lsass.exe" or "wininit.exe" or "winlogon.exe" or
                "smss.exe" or "services.exe" => false,
            "explorer.exe" => action == RecommendedAction.Restart,
            _ => action == RecommendedAction.Close
        };
    }
}
