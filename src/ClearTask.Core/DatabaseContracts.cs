namespace ClearTask.Core;

public sealed record LocalText(string Ko, string? En = null)
{
    public string In(string language) => ProcessRules.Text(language, Ko, En);
}

public sealed record SignatureRule(bool Required, string[]? SignerCNs = null,
    bool? IsMicrosoftSigned = null, bool AllowOfflineVerified = true, string[]? CertificateThumbprints = null);

public sealed record MatchRule(string[] ExecutableNames, string[] PathGlobs, SignatureRule Signature,
    string ParentValidationMode, string[]? ParentExecutables = null, string[]? ServiceNames = null,
    int? MinWindowsBuild = null, int? MaxWindowsBuild = null);

public sealed record RuleSafety(SafetyLevel Level, LocalText Impact, RecommendedAction Action,
    bool? AutoRestart, bool? DataLossRisk, bool RequiresConfirmation);

public sealed record ProcessRule(string Id, LocalText DisplayName, LocalText Description, string Category,
    string Publisher, string VerificationStatus, DateOnly? LastVerified, MatchRule Match, RuleSafety Safety,
    string? GroupId = null, string[]? Tags = null);

public interface IProcessDatabase
{
    IReadOnlyList<ProcessRule> Find(string executableName);
    IReadOnlyList<string> Errors { get; }
}

public sealed record ProcessEvidence(string ExecutableName, string? Path, SignatureInfo Signature,
    ParentState Parent, string? ParentExecutable, IReadOnlyList<string>? HostedServices, bool? Critical);

public sealed record MatchResult(VerificationState Verification, SafetyDecision Decision,
    IReadOnlyList<ProcessRule> Rules, IReadOnlyList<string> Reasons);

public interface IProcessMatcher
{
    MatchResult Match(IProcessDatabase database, ProcessEvidence evidence);
}
