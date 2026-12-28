namespace ClearTask.Core;

public readonly record struct SafetyDecision(
    SafetyLevel? Level, RecommendedAction RecommendedAction, bool RequiresConfirmation)
{
    // Phase 1 exposes recommendations only. No action is executable.
    public bool CanClose => false;
}

public interface ISafetyPolicy
{
    SafetyDecision Evaluate(bool? isCritical, bool protectedTarget, VerificationState verification,
        IEnumerable<(SafetyLevel? Level, RecommendedAction Action, bool RequiresConfirmation)> rules,
        bool isSharedHost);
}

public sealed class SafetyPolicy : ISafetyPolicy
{
    public SafetyDecision Evaluate(bool? isCritical, bool protectedTarget, VerificationState verification,
        IEnumerable<(SafetyLevel? Level, RecommendedAction Action, bool RequiresConfirmation)> rules,
        bool isSharedHost)
    {
        SafetyDecision locked = new(SafetyLevel.Forbidden, RecommendedAction.None, false);
        if (protectedTarget || isCritical == true)
            return locked;

        SafetyLevel? strictest = null;
        bool incomplete = false;
        bool confirmation = false;
        RecommendedAction? action = null;
        foreach (var (level, requested, confirm) in rules)
        {
            confirmation |= confirm;
            action = !Enum.IsDefined(requested) || (action.HasValue && action != requested)
                ? RecommendedAction.None : requested;
            if (level == SafetyLevel.Forbidden)
                return locked;
            if (level is null || !Enum.IsDefined(level.Value))
                incomplete = true;
            else if (strictest is null || level > strictest)
                strictest = level;
        }

        if (incomplete || isCritical is null || verification != VerificationState.Verified)
            return default;
        if (isSharedHost || strictest is null or SafetyLevel.Discouraged || action is null or RecommendedAction.None)
            return new(strictest, RecommendedAction.None, false);
        return new(strictest, action.Value, confirmation || strictest != SafetyLevel.Safe);
    }
}

public static class ProcessRules
{
    public static ParentState Parent(long childTime, long? parentTime, bool exited) =>
        exited ? ParentState.Exited :
        parentTime is null or <= 0 ? ParentState.Unavailable :
        parentTime > childTime ? ParentState.Reused : ParentState.Present;

    public static string SignatureSummary(SignatureState state, string language) => state switch
    {
        SignatureState.ValidOfflineRevocationUnchecked => Text(language,
            "서명 유효(오프라인/폐기 미확인)", "Valid offline (revocation unchecked)"),
        SignatureState.Unsigned => Text(language, "서명 없음", "Unsigned"),
        SignatureState.Invalid => Text(language, "서명 무결성 오류", "Signature integrity failure"),
        SignatureState.Untrusted => Text(language, "서명 신뢰 검증 실패", "Signature not trusted"),
        _ => Text(language, "서명 확인 불가", "Signature unavailable")
    };

    public static string Text(string? language, string ko, string? en) =>
        language?.Split('-')[0].Equals("en", StringComparison.OrdinalIgnoreCase) == true
        && !string.IsNullOrWhiteSpace(en) ? en : ko;
}
