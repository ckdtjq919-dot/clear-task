using ClearTask.App.ViewModels;
using ClearTask.App.Views;
using ClearTask.Core;
using Xunit;

namespace ClearTask.App.Tests;

public sealed class MainViewModelTests(WpfHost host) : IClassFixture<WpfHost>
{
    private static ProcessRow Row(uint pid) => new(new(pid, 1000 + pid), pid,
        "chrome.exe", "Chrome", "Example Publisher", "browser", "app.chrome", ["browser"],
        2, 1024, VerificationState.Verified, "확인", SafetyLevel.Safe, "웹 브라우저",
        "탭 닫힘", RecommendedAction.Close, true);

    private static ProcessSnapshot Snapshot(long sequence, params ProcessRow[] rows) =>
        new(sequence, DateTimeOffset.UnixEpoch.AddSeconds(sequence), new(sequence, 1000, 500, false), rows);

    private static ProcessItemViewModel[] Visible(MainViewModel vm) =>
        vm.ProcessesView.Cast<ProcessItemViewModel>().ToArray();

    [Fact]
    public Task UnverifiedProcessesCannotJoinTrustedGroupOrEachOther() => host.OnUiThread(async () =>
    {
        VerificationState[] states = [VerificationState.Mismatch, VerificationState.AccessDenied,
            VerificationState.Unknown, VerificationState.Ambiguous];
        var untrusted = states.Select((state, i) => Row((uint)i + 10) with
        {
            Verification = state, CanClose = false, RecommendedAction = RecommendedAction.None,
            CpuPercent = 20, Level = null
        }).ToArray();
        using var vm = new ViewModelScenario(Snapshot(1, [Row(1), Row(2), .. untrusted])).Create();
        vm.IsGroupedByApp = true;
        await vm.StartAsync();
        Assert.Null(vm.FeedErrorMessage);
        var rows = Visible(vm);
        Assert.Equal(5, rows.Length);
        var trusted = Assert.Single(rows, r => r.IsGroupRow);
        Assert.Equal(new uint[] { 1, 2 }, trusted.GroupMembers.Select(r => r.ProcessId).Order());
        Assert.Equal(4d, trusted.CpuPercent);
        foreach (var original in untrusted)
        {
            var single = Assert.Single(rows, r => r.Identity == original.Identity);
            Assert.False(single.IsGroupRow);
            Assert.Equal(original, Assert.Single(single.GroupMembers));
        }
    });

    [Theory]
    [InlineData(SafetyLevel.Safe, SafetyLevel.Safe, SafetyLevel.Safe)]
    [InlineData(SafetyLevel.Safe, SafetyLevel.Caution, SafetyLevel.Caution)]
    [InlineData(SafetyLevel.Discouraged, SafetyLevel.Caution, SafetyLevel.Discouraged)]
    [InlineData(SafetyLevel.Safe, null, null)]
    [InlineData(null, SafetyLevel.Forbidden, SafetyLevel.Forbidden)]
    [InlineData(SafetyLevel.Forbidden, null, SafetyLevel.Forbidden)]
    public Task GroupIsLockedEvenWhenPrimaryIsActionable(SafetyLevel? first, SafetyLevel? second,
        SafetyLevel? expected) => host.OnUiThread(async () =>
    {
        var scenario = new ViewModelScenario(Snapshot(1,
            Row(1) with { Level = first, CpuPercent = 3.5, PrivateWorkingSetBytes = 4096, DiskBytesPerSecond = 800 },
            Row(2) with { Level = second, CpuPercent = 1.5, DiskBytesPerSecond = 300 }));
        using var vm = scenario.Create();
        vm.IsGroupedByApp = true;
        await vm.StartAsync();
        var group = Assert.Single(Visible(vm));
        Assert.True(group.IsGroupRow);
        Assert.Equal(2, group.MemberCount);
        Assert.False(group.CanClose);
        Assert.Equal(RecommendedAction.None, group.RecommendedAction);
        Assert.Equal(expected, group.Level);
        Assert.Equal(5d, group.CpuPercent);
        Assert.Equal(5120L, group.PrivateWorkingSetBytes);
        Assert.Equal(1100L, group.DiskBytesPerSecond);
        vm.SelectedProcess = group;
        Assert.False(vm.ExecuteSelectedActionCommand.CanExecute(null));
        vm.SetConfirmationHandler(_ => true);
        vm.ExecuteSelectedActionCommand.Execute(null);
        Assert.Empty(scenario.Actions);
    });

    [Fact]
    public Task GroupIoKeepsMissingDistinctFromIdle() => host.OnUiThread(async () =>
    {
        using var vm = new ViewModelScenario(Snapshot(1, Row(1), Row(2),
            Row(3) with { GroupId = "idle" }, Row(4) with { GroupId = "idle", DiskBytesPerSecond = 0 },
            Row(5) with { GroupId = "busy" }, Row(6) with { GroupId = "busy", DiskBytesPerSecond = 900 })).Create();
        await vm.StartAsync();
        var groups = Visible(vm).ToDictionary(r => r.GroupId!);
        Assert.Null(groups["app.chrome"].DiskBytesPerSecond);
        Assert.Equal(0L, groups["idle"].DiskBytesPerSecond);
        Assert.Equal(900L, groups["busy"].DiskBytesPerSecond);
    });

    [Theory]
    [InlineData(10)]
    [InlineData(9)]
    public Task StaleSnapshotCannotReplaceSummaryOrRows(long incoming) => host.OnUiThread(async () =>
    {
        var fresh = Row(1) with { CanClose = false, RecommendedAction = RecommendedAction.None };
        var stale = Snapshot(incoming, Row(1), Row(2)) with { Summary = new(99, 1000, 900, true) };
        using var vm = new ViewModelScenario(Snapshot(8, Row(3)), Snapshot(10, fresh), stale).Create();
        await vm.StartAsync();
        Assert.Null(vm.FeedErrorMessage);
        Assert.Equal(fresh, Assert.Single(Visible(vm)).Row);
        Assert.Equal(fresh, Assert.Single(vm.TopConsumers).Row);
        Assert.False(vm.IsElevated);
        Assert.Equal("10.0%", vm.TotalCpuDisplay);
        Assert.Equal(50d, vm.MemoryUsagePercent);
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public Task ForceRequiresSeparateConfirmation(bool approveClose, bool approveForce) =>
        host.OnUiThread(async () =>
    {
        var row = Row(42) with { Level = SafetyLevel.Caution };
        var scenario = new ViewModelScenario(Snapshot(1, row));
        using var vm = scenario.Create();
        await vm.StartAsync();
        vm.SelectedProcess = Assert.Single(Visible(vm));
        List<ActionDialogRequest> dialogs = [];
        vm.SetConfirmationHandler(dialog =>
        {
            dialogs.Add(dialog);
            scenario.Events.Add(dialog.Mode.ToString());
            return dialogs.Count == 1 ? approveClose : approveForce;
        });
        Assert.True(vm.ExecuteSelectedActionCommand.CanExecute(null));
        vm.ExecuteSelectedActionCommand.Execute(null);
        Assert.Equal(approveClose ? 2 : 1, dialogs.Count);
        Assert.Equal(ActionDialogMode.GracefulClose, dialogs[0].Mode);
        Assert.Null(dialogs[0].ControllerReason);
        Assert.Equal(row.ProcessId, dialogs[0].ProcessId);
        if (!approveClose)
        {
            Assert.Empty(scenario.Actions);
            return;
        }

        Assert.Equal(dialogs[0] with
        {
            Mode = ActionDialogMode.ForceTerminateAfterTimeout,
            ControllerReason = ViewModelScenario.Reason
        }, dialogs[1]);
        string[] order = ["GracefulClose", "close", "ForceTerminateAfterTimeout", "force"];
        Assert.Equal(order.Take(approveForce ? 4 : 3), scenario.Events);
        var first = new ProcessActionRequest(row.Identity!.Value, RecommendedAction.Close, false);
        Assert.Equal(first, scenario.Actions[0]);
        Assert.Equal(approveForce ? 2 : 1, scenario.Actions.Count);
        if (approveForce)
            Assert.Equal(first with { AllowForceTerminateAfterTimeout = true }, scenario.Actions[1]);
        Assert.False(vm.DetailViewModel.IsExecutingAction);
        Assert.True(vm.ExecuteSelectedActionCommand.CanExecute(null));
    });

    [Fact]
    public Task FiltersAndSearchIntersectAndClear() => host.OnUiThread(async () =>
    {
        using var vm = new ViewModelScenario(Snapshot(1,
            Row(101), Row(202) with { Category = "korea-banking-security", Tags = ["keyboard"], Level = SafetyLevel.Caution },
            Row(303) with { Category = "korea-government-security", Verification = VerificationState.Partial, Level = null },
            Row(404) with { Verification = VerificationState.Mismatch, Level = null },
            Row(505) with { Tags = ["KOREA"], Verification = VerificationState.Unknown, Level = null },
            Row(606) with { Verification = VerificationState.Ambiguous, Level = null })).Create();
        vm.IsGroupedByApp = false;
        await vm.StartAsync();
        uint[] Ids() => Visible(vm).Select(r => r.ProcessId).Order().ToArray();
        vm.ActiveFilter = ProcessQuickFilter.SafeToClose;
        Assert.Equal(new uint[] { 101 }, Ids());
        vm.ActiveFilter = ProcessQuickFilter.KoreaSecurity;
        Assert.Equal(new uint[] { 202, 303, 505 }, Ids());
        vm.SearchQuery = "  KEYboard ";
        Assert.Equal(new uint[] { 202 }, Ids());
        vm.ActiveFilter = ProcessQuickFilter.NeedsAttention;
        Assert.Empty(Visible(vm));
        vm.ClearSearchCommand.Execute(null);
        Assert.Equal(new uint[] { 303, 404, 505, 606 }, Ids());
        vm.SearchQuery = "404";
        Assert.Equal(new uint[] { 404 }, Ids());
    });

    [Theory]
    [InlineData("  REPORT.EXE ")]
    [InlineData("보고서")]
    [InlineData("문서 편집")]
    [InlineData("studio")]
    [InlineData("OFFICE")]
    [InlineData("889")]
    public Task SearchMatchesIndividualFields(string query) => host.OnUiThread(async () =>
    {
        var document = Row(889) with
        {
            ExecutableName = "report.exe", DisplayName = "보고서", Description = "문서 편집 앱",
            Publisher = "Example Studio", Tags = ["office"], GroupId = "app.document"
        };
        using var vm = new ViewModelScenario(Snapshot(1, Row(1), document)).Create();
        await vm.StartAsync();
        vm.SearchQuery = query;
        Assert.Equal(document.Identity, Assert.Single(Visible(vm)).Identity);
        vm.ClearSearchCommand.Execute(null);
        Assert.Equal(2, Visible(vm).Length);
    });

    [Fact]
    public Task IoSortPlacesIdleAboveUnmeasured() => host.OnUiThread(async () =>
    {
        using var vm = new ViewModelScenario(Snapshot(1,
            Row(1) with { PrivateWorkingSetBytes = 9999 }, Row(2) with { DiskBytesPerSecond = 0 }, Row(3) with { DiskBytesPerSecond = 200 },
            Row(4) with { DiskBytesPerSecond = 900 })).Create();
        vm.IsGroupedByApp = false;
        await vm.StartAsync();
        vm.SortMode = ProcessSortMode.IoDesc;
        var sorted = Visible(vm);
        Assert.Equal(new uint[] { 4, 3, 2, 1 }, sorted.Select(r => r.ProcessId));
        Assert.Equal(0L, sorted[2].DiskBytesPerSecond);
        Assert.Null(sorted[3].DiskBytesPerSecond);
        Assert.Equal("0 B/s", sorted[2].IoDisplay);
        Assert.Equal("-", sorted[3].IoDisplay);
        Assert.True(sorted[2].IoSortKey > sorted[3].IoSortKey);
    });
}
