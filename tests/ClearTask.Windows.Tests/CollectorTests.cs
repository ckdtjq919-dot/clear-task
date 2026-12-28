using ClearTask.Core;
using Xunit;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ClearTask.Windows.Tests;

public class CollectorTests
{
    private static Frame Make(long created, long ticks = 20, long total = 100) =>
        new([new(7, "demo.exe", created, 4, ticks, 1024)], total, total / 2, 2048, 1024, false);

    private sealed class LocalizedRules : IProcessDatabase, IProcessMatcher
    {
        public IReadOnlyList<string> Errors => [];
        public IReadOnlyList<ProcessRule> Find(string name) =>
            [new("test.demo", new("편집기", "Editor"), new("문서 편집", "Edits documents"),
                "utility", "Example", "verified", null, new([name], [], new(true), "none"),
                new(SafetyLevel.Caution, new("작업 손실", "Work may be lost"), RecommendedAction.Close, false, true, true))];

        public MatchResult Match(IProcessDatabase database, ProcessEvidence evidence) =>
            evidence.ExecutableName == "other.exe"
                ? new(VerificationState.Mismatch, new(SafetyLevel.Caution, RecommendedAction.None, true), [], ["path"])
                : new(VerificationState.Verified, new(SafetyLevel.Caution, RecommendedAction.Close, true),
                    Find(evidence.ExecutableName), []);
    }

    [Fact]
    public async Task SnapshotAndDetailFollowLanguageChangesWithCachedImages()
    {
        var frame = Make(1);
        frame.Processes.Add(new(8, "other.exe", 1, 4, 0, 0));
        var rules = new LocalizedRules();
        string language = "en";
        int reads = 0;
        var feed = new WindowsProcessFeed(() => frame, _ => new("demo.exe", false, false),
            _ => [], _ => new(SignatureState.ValidOfflineRevocationUnchecked),
            database: rules, matcher: rules, languageProvider: () => { reads++; return language; });
        Dictionary<ProcessIdentity, ImageInfo> cache = [];
        long sequence = 0;
        foreach (var next in new[] { "en", "ko", "en" })
        {
            language = next;
            bool en = next == "en";
            reads = 0;
            var rows = feed.Build(frame, null, cache, ++sequence, default).Rows;
            Assert.Equal(1, reads);
            Assert.Equal(en ? "Editor" : "편집기", rows[0].DisplayName);
            Assert.Equal(en ? "Edits documents" : "문서 편집", rows[0].Description);
            Assert.Equal(en ? "Work may be lost" : "작업 손실", rows[0].Impact);
            Assert.Equal(en ? "Valid offline (revocation unchecked)" : "서명 유효(오프라인/폐기 미확인)",
                rows[0].VerificationSummary);
            Assert.Equal(en ? "Identity mismatch" : "식별 정보 불일치", rows[1].VerificationSummary);
            var detail = await feed.GetDetailAsync(new(8, 1));
            Assert.NotNull(detail);
            Assert.Equal(en ? "The file is outside its expected installation folder." :
                "실행 파일이 알려진 설치 위치와 다른 곳에 있습니다.", Assert.Single(detail.MismatchReasons));
            Assert.Equal(2, reads);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void EmptyProviderUsesConfiguredLanguage(string? value)
    {
        var feed = new WindowsProcessFeed(() => Make(1), _ => new(null, null, true),
            _ => [], _ => new(SignatureState.Unknown), language: "en", languageProvider: () => value!);
        Assert.Equal("Access denied", Assert.Single(feed.Build(Make(1), null, [], 1, default).Rows).VerificationSummary);
    }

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
        var first = Make(1) with { Timestamp = 0 };
        first.Processes[0] = first.Processes[0] with { ReadBytes = 100, WrittenBytes = 200 };
        var second = Make(1, 30, 200) with { Timestamp = Stopwatch.Frequency * 2 };
        second.Processes[0] = second.Processes[0] with { ReadBytes = 500, WrittenBytes = 800 };
        Assert.Null(feed.Build(first, null, cache, 1, default).Rows.Single().CpuPercent);
        var snapshot = feed.Build(second, first, cache, 2, default);
        Assert.Equal(10d, snapshot.Rows.Single().CpuPercent);
        Assert.Equal(50d, snapshot.Summary.TotalCpuPercent);
        Assert.Equal(1, inspections);
        Assert.Equal(500L, snapshot.Rows.Single().DiskBytesPerSecond);
        var next = Make(2, 50, 300) with { Timestamp = Stopwatch.Frequency * 3 };
        next.Processes[0] = next.Processes[0] with { ReadBytes = 900, WrittenBytes = 1000 };
        var reused = feed.Build(next, second, cache, 3, default);
        Assert.Null(reused.Rows.Single().DiskBytesPerSecond);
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

    [Theory]
    [InlineData(100L, 200L, 500, false, 0L)]
    [InlineData(150L, 250L, 500, false, 200L)]
    [InlineData(150L, 250L, 5000, false, 20L)]
    [InlineData(150L, 250L, 0, false, null)]
    [InlineData(99L, 500L, 500, false, null)]
    [InlineData(500L, 199L, 500, false, null)]
    [InlineData(null, 200L, 500, false, null)]
    [InlineData(100L, null, 500, false, null)]
    [InlineData(100L, 200L, 500, true, null)]
    public void TransferRateDistinguishesIdleFromMissing(long? read, long? write, int ms, bool denied, long? expected)
    {
        var feed = new WindowsProcessFeed(() => Make(1), _ => new(null, null, denied),
            _ => [], _ => new(SignatureState.Unknown));
        var previous = Make(1) with { Timestamp = 0 };
        previous.Processes[0] = previous.Processes[0] with { ReadBytes = 100, WrittenBytes = 200 };
        var current = Make(1) with { Timestamp = Stopwatch.Frequency * ms / 1000 };
        current.Processes[0] = current.Processes[0] with { ReadBytes = read, WrittenBytes = write };
        Assert.Null(feed.Build(previous, null, new(), 1, default).Rows.Single().DiskBytesPerSecond);
        Assert.Equal(expected, feed.Build(current, previous, new(), 2, default).Rows.Single().DiskBytesPerSecond);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong Reads, Writes, Other, ReadBytes, WrittenBytes, OtherBytes;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetProcessIoCounters(nint process, out IoCounters counters);

    [Fact]
    public void NativeX64TransferFieldsAgreeWithDocumentedApi()
    {
        Assert.Equal(8, IntPtr.Size);
        using var process = Process.GetCurrentProcess();
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, new byte[262144]);
            using var stream = File.OpenRead(path);
            stream.ReadExactly(new byte[65536]);
            // Other runtime threads can perform I/O while the snapshot is taken.
            Assert.True(GetProcessIoCounters(process.Handle, out var before));
            var self = SystemReader.Read().Processes.Single(p => p.Pid == process.Id);
            Assert.True(GetProcessIoCounters(process.Handle, out var after));
            Assert.InRange(self.ReadBytes!.Value, (long)before.ReadBytes, (long)after.ReadBytes);
            Assert.InRange(self.WrittenBytes!.Value, (long)before.WrittenBytes, (long)after.WrittenBytes);
            Assert.True(self.ReadBytes >= 65536);
            Assert.True(self.WrittenBytes >= 262144);
        }
        finally { File.Delete(path); }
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
