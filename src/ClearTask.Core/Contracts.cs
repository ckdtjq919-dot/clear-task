namespace ClearTask.Core;

public enum RecommendedAction { None, Close, Restart }
public enum SafetyLevel { Safe, Caution, Discouraged, Forbidden }
public enum VerificationState { Unknown, Partial, Verified, Mismatch, AccessDenied, Ambiguous }
public enum SignatureState { Unknown, ValidOfflineRevocationUnchecked, Unsigned, Invalid, Untrusted }
public enum ParentState { Unavailable, Present, Exited, Reused }

public readonly record struct ProcessIdentity(uint ProcessId, long CreationTimeUtcFileTime);

/// <param name="DiskBytesPerSecond">Process read + write transfer rate, including non-disk I/O.
/// Null until two valid samples exist. This is not physical disk utilization.</param>
public sealed record ProcessRow(
    ProcessIdentity? Identity, uint ProcessId, string ExecutableName, string DisplayName,
    string? Publisher, string? Category, string? GroupId, IReadOnlyList<string> Tags,
    double? CpuPercent, long? PrivateWorkingSetBytes, VerificationState Verification,
    string VerificationSummary, SafetyLevel? Level, string Description, string Impact,
    RecommendedAction RecommendedAction, bool CanClose, long? DiskBytesPerSecond = null);

public sealed record ProcessDetail(
    ProcessIdentity Identity, IReadOnlyList<string>? HostedServices,
    IReadOnlyList<string> MismatchReasons, bool? AutoRestart, bool? DataLossRisk,
    bool RequiresConfirmation, uint? ParentProcessId, ParentState Parent,
    SignatureState Signature, bool? IsCritical, VerificationState Verification,
    string? DisplayPath, string? SignerCommonName);

public sealed record SignatureInfo(SignatureState State, string? SignerCommonName = null,
    string? Thumbprint = null, bool IsMicrosoftSigned = false, string? Sha1Thumbprint = null);

public sealed record SystemSummary(
    double? TotalCpuPercent, long? TotalMemoryBytes, long? UsedMemoryBytes, bool IsElevated);

public sealed record ProcessSnapshot(
    long Sequence, DateTimeOffset CapturedAt, SystemSummary Summary,
    IReadOnlyList<ProcessRow> Rows);

public interface IProcessFeed
{
    IAsyncEnumerable<ProcessSnapshot> WatchAsync(CancellationToken cancellation);
}

public interface IProcessDetailProvider
{
    Task<ProcessDetail?> GetDetailAsync(ProcessIdentity identity);
}
