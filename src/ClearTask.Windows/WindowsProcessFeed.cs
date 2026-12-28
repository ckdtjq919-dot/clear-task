using ClearTask.Core;
using System.Runtime.CompilerServices;

namespace ClearTask.Windows;

public sealed class WindowsProcessFeed : IProcessFeed, IProcessDetailProvider
{
    private readonly Func<Frame> read;
    private readonly Func<ProcessIdentity, ImageInfo> inspect;
    private readonly Func<uint, IReadOnlyList<string>?> services;
    private readonly Func<string?, SignatureState> signature;
    private readonly string language;
    private readonly ISafetyPolicy policy = new SafetyPolicy();

    public WindowsProcessFeed(string language = "ko")
        : this(SystemReader.Read, SystemReader.Inspect, ServiceMap.Lookup, Authenticode.Check, language) { }

    internal WindowsProcessFeed(Func<Frame> read, Func<ProcessIdentity, ImageInfo> inspect,
        Func<uint, IReadOnlyList<string>?> services, Func<string?, SignatureState> signature,
        string language = "ko")
    {
        this.read = read;
        this.inspect = inspect;
        this.services = services;
        this.signature = signature;
        this.language = language;
    }

    public async IAsyncEnumerable<ProcessSnapshot> WatchAsync(
        [EnumeratorCancellation] CancellationToken cancellation = default)
    {
        var cache = new Dictionary<ProcessIdentity, ImageInfo>();
        Frame? previous = null;
        long sequence = 0;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        do
        {
            var snapshot = await Task.Run(() =>
            {
                var frame = read();
                var result = Build(frame, previous, cache, ++sequence, cancellation);
                previous = frame;
                return result;
            }, cancellation).ConfigureAwait(false);
            yield return snapshot;
        }
        while (await timer.WaitForNextTickAsync(cancellation).ConfigureAwait(false));
    }

    internal ProcessSnapshot Build(Frame frame, Frame? previous,
        Dictionary<ProcessIdentity, ImageInfo> cache, long sequence, CancellationToken token)
    {
        long interval = frame.Total - (previous?.Total ?? frame.Total);
        double? Percent(long ticks) => interval > 0 && ticks >= 0
            ? Math.Clamp(100d * ticks / interval, 0, 100) : null;
        var summary = new SystemSummary(previous is null ? null :
            Percent(interval - (frame.Idle - previous.Idle)), frame.Memory, frame.Used, frame.Elevated);
        var before = previous?.Processes.Where(p => p.Identity.HasValue)
            .ToDictionary(p => p.Identity!.Value, p => p.CpuTicks);
        var active = new HashSet<ProcessIdentity>();
        var rows = new List<ProcessRow>(frame.Processes.Count);
        foreach (var process in frame.Processes)
        {
            token.ThrowIfCancellationRequested();
            double? cpu = null;
            ImageInfo? image = null;
            if (process.Identity is { } id)
            {
                active.Add(id);
                if (!cache.TryGetValue(id, out image))
                {
                    image = inspect(id);
                    if (image.Path != null || image.AccessDenied) cache[id] = image;
                }
                if (before != null && before.TryGetValue(id, out long last))
                    cpu = Percent(process.CpuTicks - last);
            }

            var verification = image?.AccessDenied == true ? VerificationState.AccessDenied
                : VerificationState.Unknown;
            var decision = policy.Evaluate(image?.Critical, false, verification, [], RecommendedAction.None);
            string message = verification == VerificationState.AccessDenied
                ? ProcessRules.Text(language, "접근 권한 제한", "Access denied")
                : ProcessRules.Text(language, "정보 없음(확인 필요)", "Information unavailable");
            rows.Add(new(process.Identity, process.Pid, process.Name, process.Name, null, null,
                null, [], cpu, process.PrivateBytes, verification, message, decision.Level,
                "", "", decision.RecommendedAction, decision.CanClose));
        }
        foreach (var old in cache.Keys.Where(key => !active.Contains(key)).ToArray())
            cache.Remove(old);
        return new(sequence, DateTimeOffset.UtcNow, summary, rows.AsReadOnly());
    }

    public Task<ProcessDetail?> GetDetailAsync(ProcessIdentity identity) =>
        Task.Run(() => Detail(identity));

    private ProcessDetail? Detail(ProcessIdentity id)
    {
        var frame = read();
        var current = frame.Processes.Find(p => p.Identity == id);
        if (current == null) return null;
        var image = inspect(id);
        if (image.Path == null) return null;
        var parent = frame.Processes.Find(p => p.Pid == current.ParentPid);
        var state = ProcessRules.Parent(current.Created, parent?.Created,
            current.ParentPid != 0 && parent == null);
        var hosted = services(id.ProcessId);
        var trust = signature(image.Path);
        // Service enumeration uses a PID alone. Discard data if that PID changed owners.
        if (!read().Processes.Exists(p => p.Identity == id)) return null;
        return new(id, hosted, [], null, null, false, current.ParentPid, state, trust, image.Critical);
    }
}
