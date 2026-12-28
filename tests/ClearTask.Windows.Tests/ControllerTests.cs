using ClearTask.Core;
using System.Diagnostics;
using Xunit;
using static ClearTask.Core.ProcessActionOutcome;

namespace ClearTask.Windows.Tests;

public class ControllerTests
{
    private static readonly ProcessIdentity Id = new(7777777, 100);
    private static readonly ProcessActionRequest Close = new(Id, RecommendedAction.Close, false);
    private static readonly ProcessActionRequest Force = Close with { AllowForceTerminateAfterTimeout = true };
    private static readonly ProcessEvidence Good = new("example.exe", @"C:\example.exe",
        new(SignatureState.ValidOfflineRevocationUnchecked, "Example"), ParentState.Unavailable, null, [], false);

    private sealed class Rules : IProcessDatabase, IProcessMatcher
    {
        public SafetyLevel Level = SafetyLevel.Caution;
        public RecommendedAction Action = RecommendedAction.Close;
        public VerificationState State = VerificationState.Verified;
        public int Checks;
        public bool? Risk = false;
        public IReadOnlyList<string> Errors { get; set; } = [];
        public IReadOnlyList<ProcessRule> Find(string name) => [new("test.app", new("테스트"), new("테스트"),
            "utility", "Example", "verified", null, new([name], [], new(true), "none"),
            new(Level, new("테스트"), Action, false, Risk, true))];

        public MatchResult Match(IProcessDatabase database, ProcessEvidence evidence)
        {
            Checks++;
            return new(State, new(Level, Action, true), Find(evidence.ExecutableName), []);
        }
    }

    private sealed class MockTarget : IControlTarget
    {
        public ProcessEvidence Evidence = Good;
        public ProcessActionOutcome? Invalid;
        public bool Exited;
        public int Messages, Forced, Restarts;
        public ProcessActionOutcome? Check() => Invalid;
        public ProcessEvidence Inspect() => Evidence;
        public ProcessActionOutcome? RequestClose(out bool windowless) { windowless = false; Messages++; return null; }
        public ProcessActionOutcome? ForceClose(bool allowResponsive) { Forced++; Exited = true; return null; }
        public Task<bool> WaitAsync(TimeSpan timeout, CancellationToken token) => Task.FromResult(Exited);
        public ProcessActionOutcome RestartExplorer() { Restarts++; return Restarted; }
        public void Dispose() { }
    }

    [Fact]
    public async Task ActionMessagesFollowTheActiveLanguage()
    {
        var rules = new Rules();
        var target = new MockTarget();
        string language = "en";
        var controller = new WindowsProcessController(rules, rules, (_, _) => target, languageProvider: () => language);
        async Task Check(ProcessActionRequest request, ProcessActionOutcome outcome, string en, string ko)
        {
            var result = await controller.ExecuteAsync(request, default);
            Assert.Equal(outcome, result.Outcome);
            Assert.StartsWith(language == "en" ? en : ko, result.Message);
        }

        foreach (var next in new[] { "en", "ko", "en" })
        {
            language = next;
            await Check(Force, BlockedBySafetyPolicy, "Safety checks blocked", "안전 조건을");
            target.Invalid = AccessDenied;
            await Check(Close, AccessDenied, "Access to this process was denied.", "이 프로그램을 제어할 권한이 없습니다.");
            target.Invalid = null;
            target.Exited = true;
            await Check(Close, ClosedGracefully, "The app closed normally.", "프로그램이 정상적으로 종료됐습니다.");
            target.Exited = false;
            await Check(Close, StillRunningNeedsForceConfirm, "The app is still running.", "아직 실행 중입니다.");
            await Check(Force, TerminatedForced, "The app was forcibly closed.", "프로그램을 강제 종료했습니다.");
        }
    }

    [Fact]
    public async Task ErrorUsesLanguageSelectedDuringExecution()
    {
        var rules = new Rules();
        string language = "ko";
        var controller = new WindowsProcessController(rules, rules, (_, _) =>
        {
            language = "en";
            throw new UnauthorizedAccessException();
        }, languageProvider: () => language);
        var result = await controller.ExecuteAsync(Close, default);
        Assert.Equal(AccessDenied, result.Outcome);
        Assert.Equal("Access to this process was denied.", result.Message);
    }

    [Fact]
    public async Task SafetyIsReevaluatedAndConfirmationCannotBeReplayed()
    {
        var rules = new Rules();
        var target = new MockTarget();
        var controller = new WindowsProcessController(rules, rules, (_, _) => target);
        async Task<ProcessActionOutcome> Run(ProcessActionRequest r) => (await controller.ExecuteAsync(r, default)).Outcome;
        Assert.Equal(BlockedBySafetyPolicy, await Run(Force));
        Assert.Equal(StillRunningNeedsForceConfirm, await Run(Close));
        Assert.Equal(0, target.Forced);
        Assert.Equal(BlockedBySafetyPolicy, await Run(Force with { Identity = new(Id.ProcessId, 101) }));
        target.Evidence = Good with { Signature = new(SignatureState.Invalid) };
        Assert.Equal(BlockedBySafetyPolicy, await Run(Force));
        target.Evidence = Good;
        Assert.Equal(BlockedBySafetyPolicy, await Run(Force));
        Assert.Equal(StillRunningNeedsForceConfirm, await Run(Close));
        rules.Level = SafetyLevel.Forbidden;
        Assert.Equal(BlockedBySafetyPolicy, await Run(Force));
        rules.Level = SafetyLevel.Safe;
        Assert.Equal(StillRunningNeedsForceConfirm, await Run(Close));
        Assert.Equal(TerminatedForced, await Run(Force));
        Assert.Equal(BlockedBySafetyPolicy, await Run(Force));
        Assert.Equal(1, target.Forced);
        Assert.Equal(3, target.Messages);
        Assert.Equal(5, rules.Checks);
    }

    [Fact]
    public async Task UnsafeOrUnverifiedTargetsNeverReceiveMessages()
    {
        var target = new MockTarget();
        var rules = new Rules();
        var controller = new WindowsProcessController(rules, rules, (_, _) => target);
        foreach (var evidence in new[]
        {
            Good with { Critical = true }, Good with { Critical = null },
            Good with { HostedServices = null }, Good with { HostedServices = ["a", "b"] },
            Good with { ExecutableName = "svchost.exe" }, Good with { ExecutableName = "explorer.exe" },
            Good with { Signature = new(SignatureState.Untrusted) }
        })
        {
            target.Evidence = evidence;
            Assert.Equal(BlockedBySafetyPolicy, (await controller.ExecuteAsync(Close, default)).Outcome);
        }
        target.Evidence = Good;
        Assert.Equal(BlockedBySafetyPolicy, (await controller.ExecuteAsync(Close with { Identity = new(4, 1) }, default)).Outcome);
        rules.State = VerificationState.Partial;
        Assert.Equal(BlockedBySafetyPolicy, (await controller.ExecuteAsync(Close, default)).Outcome);
        rules.State = VerificationState.Verified;
        rules.Action = RecommendedAction.None;
        Assert.Equal(BlockedBySafetyPolicy, (await controller.ExecuteAsync(Close, default)).Outcome);
        foreach (var error in new[] { AccessDenied, ProcessExitedOrReused, BlockedBySafetyPolicy })
        {
            target.Invalid = error;
            Assert.Equal(error, (await controller.ExecuteAsync(Close, default)).Outcome);
        }
        Assert.Equal(0, target.Messages + target.Forced);
    }

    [Fact]
    public async Task ExplorerRestartIsRestrictedToVerifiedWindowsShell()
    {
        var target = new MockTarget();
        var rules = new Rules { Action = RecommendedAction.Restart };
        var controller = new WindowsProcessController(rules, rules, (_, _) => target);
        var restart = Close with { Action = RecommendedAction.Restart };
        Assert.Equal(BlockedBySafetyPolicy, (await controller.ExecuteAsync(restart, default)).Outcome);
        target.Evidence = Good with { ExecutableName = "explorer.exe",
            Path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe") };
        Assert.Equal(BlockedBySafetyPolicy, (await controller.ExecuteAsync(restart, default)).Outcome);
        target.Evidence = target.Evidence with { Signature = Good.Signature with { IsMicrosoftSigned = true } };
        Assert.Equal(Restarted, (await controller.ExecuteAsync(restart, default)).Outcome);
        Assert.Equal(1, target.Restarts);
        Assert.Equal(0, target.Messages + target.Forced);
    }

    [Fact]
    public void FeedActionsRequireOptIn()
    {
        var rules = new Rules();
        var frame = new Frame([new(Id.ProcessId, "example.exe", 100, 0, 0, 512)], 100, 20, 1024, 512, false);
        foreach (var enable in new[] { false, true })
        {
            var feed = new WindowsProcessFeed(() => frame, _ => new(Good.Path, false, false),
                _ => [], _ => Good.Signature, database: rules, matcher: rules, enableActions: enable);
            Assert.Equal(enable, feed.Build(frame, null, new(), 1, default).Rows.Single().CanClose);
        }
    }

    // The unsigned test-only binary has no database entry. Substitute only its signer
    // evidence after checking the pinned child path. All window/handle calls are real.
    private sealed class ChildTarget(ProcessIdentity id, bool force, string path) : IControlTarget
    {
        private readonly ControlTarget target = new(id, force);
        public ProcessEvidence Inspect()
        {
            var actual = target.Inspect();
            Assert.Equal(path, actual.Path, ignoreCase: true);
            return actual with { Signature = Good.Signature };
        }
        public ProcessActionOutcome? Check() => target.Check();
        public ProcessActionOutcome? RequestClose(out bool windowless) => target.RequestClose(out windowless);
        public ProcessActionOutcome? ForceClose(bool allowResponsive) => target.ForceClose(allowResponsive);
        public Task<bool> WaitAsync(TimeSpan timeout, CancellationToken token) => target.WaitAsync(timeout, token);
        public ProcessActionOutcome RestartExplorer() => throw new InvalidOperationException();
        public void Dispose() => target.Dispose();
    }

    [Theory]
    [InlineData("normal", SafetyLevel.Caution, true)]
    [InlineData("hung", SafetyLevel.Caution, true)]
    [InlineData("responsive", SafetyLevel.Caution, false)]
    [InlineData("responsive", SafetyLevel.Safe, true)]
    [InlineData("responsive", SafetyLevel.Safe, null)]
    [InlineData("responsive", SafetyLevel.Safe, false)]
    [InlineData("windowless", SafetyLevel.Safe, false)]
    [InlineData("windowless", SafetyLevel.Caution, false)]
    [InlineData("windowless", SafetyLevel.Safe, true)]
    public async Task OnlyDedicatedTestWindowIsClosed(string mode, SafetyLevel level, bool? risk)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "ClearTask.TestWindow.exe");
        using var child = Process.Start(new ProcessStartInfo(path, mode)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
        })!;
        try
        {
            Assert.Equal("ready", await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)));
            var id = new ProcessIdentity((uint)child.Id, child.StartTime.ToFileTimeUtc());
            using (var wrong = new ControlTarget(new(id.ProcessId, id.CreationTimeUtcFileTime + 1), false))
                Assert.Equal(ProcessExitedOrReused, wrong.Check());
            var rules = new Rules { Level = level, Risk = risk };
            bool safe = level == SafetyLevel.Safe && risk == false;
            var controller = new WindowsProcessController(rules, rules, (requested, force) =>
            {
                Assert.Equal(id, requested);
                return new ChildTarget(requested, force, path);
            }, timeout: TimeSpan.FromSeconds(2));
            var result = await controller.ExecuteAsync(Close with { Identity = id }, default);
            if (mode == "windowless" && !safe)
            {
                Assert.Equal(BlockedBySafetyPolicy, result.Outcome);
                Assert.Equal(BlockedBySafetyPolicy, (await controller.ExecuteAsync(Force with { Identity = id }, default)).Outcome);
                Assert.False(child.HasExited);
                return;
            }
            if (mode == "windowless") Assert.Contains("창이 없는", result.Message);
            if (mode == "normal") Assert.Equal(ClosedGracefully, result.Outcome);
            else
            {
                Assert.Equal(StillRunningNeedsForceConfirm, result.Outcome);
                Assert.False(child.HasExited);
                var confirmed = await controller.ExecuteAsync(Force with { Identity = id }, default);
                if (mode == "responsive" && !safe)
                {
                    Assert.Equal(BlockedBySafetyPolicy, confirmed.Outcome);
                    Assert.False(child.HasExited);
                    return;
                }
                Assert.Equal(TerminatedForced, confirmed.Outcome);
            }
            Assert.True(child.HasExited);
        }
        finally
        {
            if (!child.HasExited) child.Kill();
        }
    }
}
