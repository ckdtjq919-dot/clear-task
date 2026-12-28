using System.Diagnostics;
using ClearTask.Core;
using ClearTask.ProcessDb;
using ClearTask.Windows;
using Xunit;
using Xunit.Abstractions;

namespace ClearTask.Performance.Tests;

// Synthetic Release regression budgets, not end-to-end UI or machine resource limits.
public sealed class PerformanceTests(ITestOutputHelper output)
{
    private const int Count = 600;
    private const int Runs = 21;
    private static readonly ProcessDatabase Db = ProcessDatabase.Load(Path.Combine(AppContext.BaseDirectory, "process-db"));
    private static readonly ProcessMatcher Matcher = new();
    private static readonly SignatureInfo Microsoft = new(SignatureState.ValidOfflineRevocationUnchecked,
        "Microsoft Windows", IsMicrosoftSigned: true);
    private static readonly ProcessEvidence Browser = new("chrome.exe",
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Google\Chrome\Application\chrome.exe"),
        new(SignatureState.ValidOfflineRevocationUnchecked, "Google LLC"), ParentState.Unavailable, null, [], false);
    private static readonly ProcessEvidence Service = new("svchost.exe",
        Path.Combine(Environment.SystemDirectory, "svchost.exe"), Microsoft,
        ParentState.Present, "services.exe", ["wuauserv", "Dnscache"], false);

    private static Frame Snapshot(int tick)
    {
        List<Sample> rows = [new(100, "services.exe", 1, 0, 0, 4096)];
        for (uint i = 1; i <= Count; i++)
        {
            var name = (i % 3) switch { 0 => Service.ExecutableName, 1 => Browser.ExecutableName, _ => "example.exe" };
            rows.Add(new(3000 + i, name, 500 + i, 100, 1000 + tick, 1_048_576,
                ReadBytes: 1000 + 4096L * tick, WrittenBytes: 500 + 2048L * tick));
        }
        return new(rows, 10_000 + tick * 2000, 2000 + tick * 1000, 1L << 34, 1L << 33, false, tick * Stopwatch.Frequency);
    }

    [Fact]
    public void BuildWarmSnapshot()
    {
        Assert.Empty(Db.Errors);
        var previous = Snapshot(0);
        var current = Snapshot(1);
        var feed = new WindowsProcessFeed(() => current,
            id => new((id.ProcessId % 3) switch { 0 => Service.Path, 1 => Browser.Path, _ => null }, false, false),
            _ => Service.HostedServices, path => path == Browser.Path ? Browser.Signature : Microsoft,
            database: Db, matcher: Matcher);
        Dictionary<ProcessIdentity, ImageInfo> cache = [];
        ProcessSnapshot Build(int sequence) => feed.Build(current, previous, cache, sequence, default);
        for (int i = 0; i < 5; i++) Build(i);
        double[] ms = new double[Runs];
        long[] allocated = new long[Runs];
        for (int i = 0; i < Runs; i++)
        {
            long start = Stopwatch.GetTimestamp();
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            var snapshot = Build(i + 5);
            allocated[i] = GC.GetAllocatedBytesForCurrentThread() - bytes;
            ms[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            Assert.Equal(Count + 1, snapshot.Rows.Count);
            Assert.Equal(Count, snapshot.Rows.Count(r => r.DiskBytesPerSecond == 6144));
            Assert.Equal(400, snapshot.Rows.Count(r => r.Verification == VerificationState.Verified));
        }
        Array.Sort(ms);
        Array.Sort(allocated);
        output.WriteLine($"Build rows={Count + 1}, median={ms[Runs / 2]:F2} ms, p95={ms[19]:F2} ms, median allocation={allocated[Runs / 2]} bytes");
        Assert.True(ms[Runs / 2] < 100, "Median Build exceeded 100 ms.");
        Assert.True(allocated[Runs / 2] < 8 * 1024 * 1024, "Median allocation exceeded 8 MiB per snapshot.");
    }

    [Fact]
    public async Task LiveFeedPrivateWorkingSetStaysBounded()
    {
        // Observe this test host after warm-up. Private working set is resident private
        // memory, not private commit or the total memory of all enumerated processes.
        var feed = new WindowsProcessFeed();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await using var cursor = feed.WatchAsync(timeout.Token).GetAsyncEnumerator();
        Assert.True(await cursor.MoveNextAsync());
        var first = cursor.Current;
        var self = Assert.Single(first.Rows, r => r.ProcessId == Environment.ProcessId);
        Assert.NotNull(self.Identity);
        long baseline = self.PrivateWorkingSetBytes!.Value;
        Assert.True(baseline > 0);
        long peak = baseline;
        long sequence = first.Sequence;
        var elapsed = Stopwatch.StartNew();
        do
        {
            Assert.True(await cursor.MoveNextAsync());
            var snapshot = cursor.Current;
            Assert.True(snapshot.Sequence > sequence);
            sequence = snapshot.Sequence;
            var row = Assert.Single(snapshot.Rows, r => r.Identity == self.Identity);
            Assert.True(row.PrivateWorkingSetBytes > 0);
            Assert.True(row.DiskBytesPerSecond >= 0);
            peak = Math.Max(peak, row.PrivateWorkingSetBytes.Value);
        }
        while (elapsed.Elapsed < TimeSpan.FromSeconds(5));
        output.WriteLine($"Live feed elapsed={elapsed.Elapsed.TotalSeconds:F2}s, updates={sequence - first.Sequence}, baseline={baseline}, peak={peak}, growth={peak - baseline} bytes");
        Assert.True(sequence - first.Sequence >= 3);
        Assert.True(peak - baseline < 32L * 1024 * 1024, "Test host grew by at least 32 MiB in five seconds.");
    }

    [Fact]
    public void MatcherThroughput()
    {
        Assert.Empty(Db.Errors);
        var inputs = Enumerable.Range(0, Count).Select(i => i % 2 == 0 ? Service : Browser).ToArray();
        foreach (var item in inputs) Matcher.Match(Db, item);
        const int rounds = 10;
        int verified = 0;
        long start = Stopwatch.GetTimestamp();
        for (int round = 0; round < rounds; round++)
        foreach (var item in inputs)
            if (Matcher.Match(Db, item).Verification == VerificationState.Verified) verified++;
        double rate = verified / Stopwatch.GetElapsedTime(start).TotalSeconds;
        output.WriteLine($"Matcher verified={verified}, throughput={rate:F0} matches/s");
        Assert.Equal(Count * rounds, verified);
        Assert.True(rate >= 5000, "Expected at least 5000 matches per second.");
    }

    [Fact]
    public void SignatureHitRateAcrossProcesses()
    {
        string[] files = [typeof(WindowsProcessFeed).Assembly.Location, typeof(ProcessMatcher).Assembly.Location,
            typeof(ProcessIdentity).Assembly.Location];
        int misses = 0;
        var cache = new SignatureCache(_ => { misses++; return Microsoft; });
        for (int i = 0; i < Count; i++)
            Assert.Same(Microsoft, cache.Get(files[i % files.Length]));
        double rate = (Count - misses) / (double)Count;
        output.WriteLine($"SignatureCache lookups={Count}, misses={misses}, hit rate={rate:P2}");
        Assert.Equal(files.Length, misses);
        Assert.True(rate >= 0.99);
    }
}
