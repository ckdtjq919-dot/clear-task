using ClearTask.App.ViewModels;
using ClearTask.Core;
using Xunit;
using static ClearTask.App.Tests.ViewModelScenario;

namespace ClearTask.App.Tests;

[Collection(nameof(WpfHost))]
public sealed class MainViewModelStateTests(WpfHost host)
{
    [Fact]
    public Task FirstSnapshotEndsLoading() => host.OnUiThread(async () =>
    {
        using var vm = new ViewModelScenario(Snapshot(1, Row(1))).Create();
        Assert.True(vm.IsInitialLoading);
        await vm.StartAsync();
        Assert.Null(vm.FeedErrorMessage);
        Assert.Single(Visible(vm));
        Assert.False(vm.IsInitialLoading);
    });

    [Fact]
    public Task FeedFailureEndsLoadingWithoutShowingEmptySearch() => host.OnUiThread(async () =>
    {
        var scenario = new ViewModelScenario { FeedFailure = new InvalidOperationException("Test feed offline") };
        using var vm = scenario.Create();
        Assert.True(vm.IsInitialLoading);
        await vm.StartAsync();
        Assert.Contains("Test feed offline", vm.FeedErrorMessage);
        Assert.False(vm.IsInitialLoading);
        Assert.False(vm.HasNoFilteredResults);
    });

    [Fact]
    public Task ResetRestoresRowsExcludedByFilterAndSearch() => host.OnUiThread(async () =>
    {
        using var vm = new ViewModelScenario(Snapshot(1, Row(101), Row(202) with { Tags = ["korea"] })).Create();
        vm.IsGroupedByApp = false;
        await vm.StartAsync();
        vm.ActiveFilter = ProcessQuickFilter.KoreaSecurity;
        Assert.Equal(202u, Assert.Single(Visible(vm)).ProcessId);
        vm.SearchQuery = "101";
        Assert.True(vm.HasNoFilteredResults);
        Assert.Empty(Visible(vm));

        vm.ResetFiltersCommand.Execute(null);
        Assert.Equal(ProcessQuickFilter.All, vm.ActiveFilter);
        Assert.Equal("", vm.SearchQuery);
        Assert.False(vm.HasNoFilteredResults);
        Assert.Equal(2, Visible(vm).Length);
    });

    [Fact]
    public Task EscapeClearsSearchBeforeSelection() => host.OnUiThread(async () =>
    {
        using var vm = new ViewModelScenario(Snapshot(1, Row(1))).Create();
        await vm.StartAsync();
        var row = Assert.Single(Visible(vm));
        vm.SelectedProcess = row;
        vm.SearchQuery = row.DisplayName;
        vm.HandleEscapeCommand.Execute(null);
        Assert.Equal("", vm.SearchQuery);
        Assert.Same(row, vm.SelectedProcess);
        vm.HandleEscapeCommand.Execute(null);
        Assert.Null(vm.SelectedProcess);
        Assert.False(vm.DetailViewModel.HasSelection);
    });

    [Fact]
    public Task CpuHistoryKeepsLastThirtySamplesAndFreezesBothShapes() => host.OnUiThread(() =>
    {
        using var vm = new ViewModelScenario().Create();
        for (int i = 1; i <= 35; i++)
        {
            vm.ApplySnapshot(Snapshot(i, Row(1)));
            var line = vm.CpuHistoryPoints;
            var area = vm.CpuHistoryAreaPoints;
            Assert.True(line.IsFrozen);
            Assert.True(area.IsFrozen);
            // A single sample draws a flat segment. The area adds two baseline endpoints.
            Assert.Equal(Math.Clamp(i, 2, 30), line.Count);
            Assert.Equal(line.Count + 2, area.Count);
            Assert.Equal(line.AsEnumerable(), area.Skip(1).Take(line.Count));
        }
        using var expected = new ViewModelScenario().Create();
        for (int i = 6; i <= 35; i++)
            expected.ApplySnapshot(Snapshot(i, Row(1)));
        Assert.Equal(expected.CpuHistoryPoints.ToArray(), vm.CpuHistoryPoints.ToArray());
        return Task.CompletedTask;
    });

    [Fact]
    public Task CountsAndLiveStatusReflectRowsAndPauseCommand() => host.OnUiThread(async () =>
    {
        using var vm = new ViewModelScenario(Snapshot(1, Row(1),
            Row(2) with { Category = "korea-banking-security" },
            Row(3) with { Tags = ["KOREA"], Verification = VerificationState.Partial },
            Row(4) with { Verification = VerificationState.Mismatch },
            Row(5) with { Verification = VerificationState.Unknown })).Create();
        vm.IsGroupedByApp = false;
        await vm.StartAsync();
        Assert.Equal(2, vm.KoreaSecurityCount);
        Assert.Equal(3, vm.AttentionCount);
        Assert.Equal("Live", vm.LiveStatusText);
        vm.TogglePauseCommand.Execute(null);
        Assert.Equal("Paused", vm.LiveStatusText);
        vm.TogglePauseCommand.Execute(null);
        Assert.Equal("Live", vm.LiveStatusText);
    });
}
