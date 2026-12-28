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
                [SafetyLevel.Safe], RecommendedAction.Close);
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
            var result = policy.Evaluate(false, false, VerificationState.Verified, order, RecommendedAction.Close);
            Assert.Equal(SafetyLevel.Discouraged, result.Level);
            Assert.True(result.RequiresConfirmation);
            Assert.False(result.CanClose);
        }
        Assert.Equal(SafetyLevel.Forbidden, policy.Evaluate(false, false, VerificationState.Unknown,
            [null, SafetyLevel.Forbidden, SafetyLevel.Safe], RecommendedAction.Close).Level);
    }

    [Fact]
    public void MissingEvidenceNeverAllowsActions()
    {
        Assert.Equal(default, policy.Evaluate(null, false, VerificationState.Verified,
            [SafetyLevel.Safe], RecommendedAction.Close));
        Assert.Equal(default, policy.Evaluate(false, false, VerificationState.Verified,
            [null, SafetyLevel.Safe], RecommendedAction.Restart));
        Assert.Equal(default, policy.Evaluate(false, false, VerificationState.AccessDenied,
            [SafetyLevel.Safe], RecommendedAction.Close));
    }

    [Fact]
    public void NoneNeverNeedsConfirmation()
    {
        var result = policy.Evaluate(false, false, VerificationState.Verified,
            [SafetyLevel.Discouraged], RecommendedAction.None, true);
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
