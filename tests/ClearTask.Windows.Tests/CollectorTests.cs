using ClearTask.Core;
using Xunit;

namespace ClearTask.Windows.Tests;

public class CollectorTests
{
    private static Frame Make(long created, long ticks = 20, long total = 100) =>
        new([new(7, "demo.exe", created, 4, ticks, 1024)], total, total / 2, 2048, 1024, false);

    [Fact]
    public void PidReuseInvalidatesMetadataAndCpuBaseline()
    {
        int inspections = 0;
        var feed = new WindowsProcessFeed(() => Make(1), _ =>
        {
            inspections++;
            return new("demo.exe", false, false);
        }, _ => [], _ => new(SignatureState.Unknown));
        Dictionary<ProcessIdentity, ImageInfo> cache = [];
        var first = Make(1);
        var second = Make(1, 30, 200);
        Assert.Null(feed.Build(first, null, cache, 1, default).Rows.Single().CpuPercent);
        var snapshot = feed.Build(second, first, cache, 2, default);
        Assert.Equal(10d, snapshot.Rows.Single().CpuPercent);
        Assert.Equal(50d, snapshot.Summary.TotalCpuPercent);
        Assert.Equal(1, inspections);
        var reused = feed.Build(Make(2, 50, 300), second, cache, 3, default);
        Assert.Null(reused.Rows.Single().CpuPercent);
        Assert.Equal(2, inspections);
        Assert.Equal(new ProcessIdentity(7, 2), Assert.Single(cache).Key);
    }

    [Fact]
    public async Task DeniedIsNotMismatchAndDoesNotReadServicesOrSignatures()
    {
        var feed = new WindowsProcessFeed(() => Make(1), _ => new(null, null, true),
            _ => throw new InvalidOperationException(), _ => throw new InvalidOperationException());
        await using var cursor = feed.WatchAsync().GetAsyncEnumerator();
        Assert.True(await cursor.MoveNextAsync());
        var row = Assert.Single(cursor.Current.Rows);
        Assert.Equal(VerificationState.AccessDenied, row.Verification);
        Assert.False(row.CanClose);
        Assert.Null(row.Level);
        Assert.Equal(VerificationState.AccessDenied, (await feed.GetDetailAsync(new(7, 1)))?.Verification);
    }

    [Fact]
    public async Task DiscardsDetailIfPidChangesDuringLookup()
    {
        long created = 1;
        var feed = new WindowsProcessFeed(() => Make(created), _ => new("demo.exe", false, false),
            _ => { created++; return ["demo"]; }, _ => new(SignatureState.Unsigned), alive: id => id.CreationTimeUtcFileTime == created);
        Assert.Null(await feed.GetDetailAsync(new(7, 1)));
    }

    [Fact]
    public async Task DetailIsOnDemandAndDoesNotPromoteIdentity()
    {
        int checks = 0;
        var feed = new WindowsProcessFeed(() => Make(1), _ => new("demo.exe", false, false),
            _ => ["demo"], _ => { checks++; return new(SignatureState.ValidOfflineRevocationUnchecked); });
        var row = Assert.Single(feed.Build(Make(1), null, new(), 1, default).Rows);
        Assert.Equal(0, checks);
        Assert.Equal(VerificationState.Unknown, row.Verification);
        var detail = await feed.GetDetailAsync(new(7, 1));
        Assert.NotNull(detail);
        Assert.Equal("demo", Assert.Single(detail.HostedServices!));
        Assert.Equal(ParentState.Exited, detail.Parent);
        Assert.Equal(1, checks);
        Assert.False(detail.RequiresConfirmation);
    }

    [Fact]
    public void TrustErrorsAreNotConflated()
    {
        Assert.Equal(SignatureState.Invalid, Authenticode.Classify(unchecked((int)0x80096010)));
        Assert.Equal(SignatureState.Untrusted, Authenticode.Classify(unchecked((int)0x800B0109)));
        Assert.Equal(SignatureState.Unknown, Authenticode.Check(null).State);
        Assert.Equal(SignatureState.Unknown, Authenticode.Check(@"\\example.invalid\test.exe").State);
    }

    [Fact]
    public async Task LiveWindowsSnapshotAndDetail()
    {
        var feed = new WindowsProcessFeed();
        await using var cursor = feed.WatchAsync().GetAsyncEnumerator();
        Assert.True(await cursor.MoveNextAsync());
        var first = cursor.Current;
        Assert.True(first.Summary.TotalMemoryBytes > 0);
        Assert.True(first.Summary.UsedMemoryBytes > 0);
        var row = Assert.Single(first.Rows, r => r.ProcessId == Environment.ProcessId);
        Assert.True(row.PrivateWorkingSetBytes > 0);
        Assert.Equal(Path.GetFileName(Environment.ProcessPath), row.ExecutableName, ignoreCase: true);
        var id = row.Identity!.Value;
        Assert.Equal(Environment.ProcessPath, SystemReader.Inspect(id).Path, ignoreCase: true);
        var detail = await feed.GetDetailAsync(id);
        Assert.NotNull(detail);
        Assert.False(detail.IsCritical);
        Assert.NotNull(detail.HostedServices);
        Assert.True(detail.ParentProcessId > 0);
        Assert.True(await cursor.MoveNextAsync());
        Assert.InRange(cursor.Current.Summary.TotalCpuPercent!.Value, 0, 100);
        Assert.InRange(Assert.Single(cursor.Current.Rows, r => r.Identity == id).CpuPercent!.Value, 0, 100);
        Assert.All(first.Rows, r => Assert.False(r.CanClose));
    }

    [Fact]
    public void UnsignedTestAssemblyAndOfflineLabel()
    {
        Assert.Equal(SignatureState.Unsigned, Authenticode.Check(typeof(CollectorTests).Assembly.Location).State);
        Assert.Equal("서명 유효(오프라인/폐기 미확인)",
            ProcessRules.SignatureSummary(Authenticode.Classify(0), "ko"));
    }

    [Fact]
    public void NoCreationTimeNeverUsesCachedIdentity()
    {
        var feed = new WindowsProcessFeed(() => Make(0), _ => throw new InvalidOperationException(),
            _ => [], _ => new(SignatureState.Unknown));
        Dictionary<ProcessIdentity, ImageInfo> cache = new() { [new(7, 1)] = new("old", false, false) };
        var row = Assert.Single(feed.Build(Make(0), Make(1), cache, 2, default).Rows);
        Assert.Null(row.Identity);
        Assert.Empty(cache);
        Assert.Null(row.CpuPercent);
    }

    [Fact]
    public void WindowsSystemBinaryHasTrustedOfflineSignature()
    {
        var info = Authenticode.Check(Path.Combine(Environment.SystemDirectory, "kernel32.dll"));
        Assert.Equal(SignatureState.ValidOfflineRevocationUnchecked, info.State);
        Assert.Equal("Microsoft Windows", info.SignerCommonName);
        Assert.Equal(64, info.Thumbprint?.Length);
        Assert.True(info.IsMicrosoftSigned);
    }

    [Fact]
    public void DisplayPathHidesUserProfile()
    {
        Assert.Equal(@"%USERPROFILE%\App\example.exe",
            WindowsProcessFeed.Mask(@"C:\Users\person\App\example.exe"));
    }
}
