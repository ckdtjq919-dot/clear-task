using ClearTask.Core;
using System.Runtime.CompilerServices;

namespace ClearTask.Windows;

public sealed class WindowsProcessFeed : IProcessFeed, IProcessDetailProvider
{
    private readonly Func<Frame> read;
    private readonly Func<ProcessIdentity, ImageInfo> inspect;
    private readonly Func<uint, IReadOnlyList<string>?> services;
    private readonly Func<string?, SignatureInfo> signature;
    private readonly Func<TimeSpan> interval;
    private readonly Func<ProcessIdentity, bool?> alive;
    private readonly string language;
    private readonly ISafetyPolicy policy = new SafetyPolicy();

    public WindowsProcessFeed(string language = "ko", Func<TimeSpan>? intervalProvider = null)
        : this(SystemReader.Read, SystemReader.Inspect, ServiceMap.Lookup, Authenticode.Check, language, intervalProvider, SystemReader.StillAlive) { }

    internal WindowsProcessFeed(Func<Frame> read, Func<ProcessIdentity, ImageInfo> inspect,
        Func<uint, IReadOnlyList<string>?> services, Func<string?, SignatureInfo> signature,
        string language = "ko", Func<TimeSpan>? intervalProvider = null, Func<ProcessIdentity, bool?>? alive = null)
    {
        this.alive = alive ?? (_ => true);
        interval = intervalProvider ?? (() => TimeSpan.FromSeconds(1));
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
        while (true)
        {
            var snapshot = await Task.Run(() =>
            {
                var frame = read();
                var result = Build(frame, previous, cache, ++sequence, cancellation);
                previous = frame;
                return result;
            }, cancellation).ConfigureAwait(false);
            yield return snapshot;
            var delay = interval();
            if (delay < TimeSpan.FromMilliseconds(100)) delay = TimeSpan.FromMilliseconds(100);
            await Task.Delay(delay, cancellation).ConfigureAwait(false);
        }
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
            var decision = policy.Evaluate(image?.Critical, false, verification, [], false);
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

        var parent = frame.Processes.Find(p => p.Pid == current.ParentPid);
        var state = ProcessRules.Parent(current.Created, parent?.Created,
            current.ParentPid != 0 && parent == null);
        bool restricted = image.AccessDenied || image.Path == null;
        var hosted = restricted ? null : services(id.ProcessId);
        var trust = restricted ? new SignatureInfo(SignatureState.Unknown) : signature(image.Path);
        var live = alive(id);
        if (live == false) return null;
        if (live == null || restricted)
            return new(id, null, [], null, null, false, current.ParentPid, state, SignatureState.Unknown,
                image.Critical, image.AccessDenied || live == null ? VerificationState.AccessDenied :
                VerificationState.Partial, null, null);
        return new(id, hosted, [], null, null, false, current.ParentPid, state, trust.State, image.Critical,
            VerificationState.Unknown, Mask(image.Path!), trust.SignerCommonName);
    }

    internal static string Mask(string path)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (home.Length > 0 && path.StartsWith(home + @"\", StringComparison.OrdinalIgnoreCase))
            return "%USERPROFILE%" + path[home.Length..];
        return System.Text.RegularExpressions.Regex.Replace(path, @"^[A-Za-z]:\\Users\\[^\\]+\\",
            @"%USERPROFILE%\", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }
}
