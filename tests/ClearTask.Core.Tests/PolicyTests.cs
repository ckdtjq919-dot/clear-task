using Xunit;

namespace ClearTask.Core.Tests;

public class PolicyTests
{
    private readonly ISafetyPolicy policy = new SafetyPolicy();

    [Fact]
    public void CriticalAndProtectedOverrideEvenVerifiedSafeRules()
    {
        foreach (var (critical, locked) in new[] { (true, false), (false, true) })
        {
            var result = policy.Evaluate(critical, locked, VerificationState.Verified,
                [(SafetyLevel.Safe, RecommendedAction.Close, false)], false);
            Assert.Equal(SafetyLevel.Forbidden, result.Level);
            Assert.Equal(RecommendedAction.None, result.RecommendedAction);
            Assert.False(result.CanClose);
        }
    }

    [Fact]
    public void SharedHostUsesStrictestLevelRegardlessOfOrder()
    {
        SafetyLevel?[] levels = [SafetyLevel.Safe, SafetyLevel.Discouraged, SafetyLevel.Caution];
        foreach (var order in new[] { levels, levels.Reverse() })
        {
            var result = policy.Evaluate(false, false, VerificationState.Verified, order.Select(l => (l, RecommendedAction.Close, true)), false);
            Assert.Equal(SafetyLevel.Discouraged, result.Level);
            Assert.False(result.RequiresConfirmation);
            Assert.Equal(RecommendedAction.None, result.RecommendedAction);
            Assert.False(result.CanClose);
        }
        Assert.Equal(SafetyLevel.Forbidden, policy.Evaluate(false, false, VerificationState.Unknown,
            [(null, RecommendedAction.None, false), (SafetyLevel.Forbidden, RecommendedAction.Close, false)], true).Level);
    }

    [Theory]
    [InlineData(true, RecommendedAction.Close)]
    [InlineData(false, RecommendedAction.None)]
    [InlineData(false, RecommendedAction.Restart)]
    public void SharedOrConflictingActionsLock(bool shared, RecommendedAction other)
    {
        var decision = policy.Evaluate(false, false, VerificationState.Verified,
            [(SafetyLevel.Safe, RecommendedAction.Close, true), (SafetyLevel.Safe, other, false)], shared);
        Assert.Equal(RecommendedAction.None, decision.RecommendedAction);
        Assert.False(decision.RequiresConfirmation);
    }

    [Fact]
    public void MissingEvidenceNeverAllowsActions()
    {
        Assert.Equal(default, policy.Evaluate(null, false, VerificationState.Verified,
            [(SafetyLevel.Safe, RecommendedAction.Close, false)], false));
        Assert.Equal(default, policy.Evaluate(false, false, VerificationState.Verified,
            [(null, RecommendedAction.Restart, false), (SafetyLevel.Safe, RecommendedAction.Restart, false)], false));
        Assert.Equal(default, policy.Evaluate(false, false, VerificationState.AccessDenied,
            [(SafetyLevel.Safe, RecommendedAction.Close, false)], false));
    }

    [Fact]
    public void NoneNeverNeedsConfirmation()
    {
        var result = policy.Evaluate(false, false, VerificationState.Verified,
            [(SafetyLevel.Safe, RecommendedAction.None, true)], false);
        Assert.False(result.RequiresConfirmation);
        Assert.False(result.CanClose);
    }

    [Fact]
    public void MissingAndReusedParentsAreDistinct()
    {
        Assert.Equal(ParentState.Exited, ProcessRules.Parent(20, null, true));
        Assert.Equal(ParentState.Unavailable, ProcessRules.Parent(20, null, false));
        Assert.Equal(ParentState.Reused, ProcessRules.Parent(20, 21, false));
        Assert.Equal(ParentState.Present, ProcessRules.Parent(20, 10, false));
    }

    [Fact]
    public void LanguageFallsBackToKorean()
    {
        Assert.Equal("English", ProcessRules.Text("en-US", "한국어", "English"));
        Assert.Equal("한국어", ProcessRules.Text("en", "한국어", null));
    }
}
