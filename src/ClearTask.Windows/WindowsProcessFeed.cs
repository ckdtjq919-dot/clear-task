using ClearTask.Core;
using System.Diagnostics;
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
    private readonly IProcessDatabase? database;
    private readonly IProcessMatcher? matcher;
    private readonly bool batchServices;
    private readonly bool enableActions;
    private readonly ProcessLanguage processLanguage;
    private readonly ISafetyPolicy policy = new SafetyPolicy();

    public WindowsProcessFeed(string language = "ko", Func<TimeSpan>? intervalProvider = null,
        IProcessDatabase? database = null, IProcessMatcher? matcher = null, bool enableActions = false,
        Func<string>? languageProvider = null)
        : this(SystemReader.Read, SystemReader.Inspect, ServiceMap.Lookup, new SignatureCache(Authenticode.Check).Get, language, intervalProvider, SystemReader.StillAlive,
            database, matcher, enableActions, languageProvider) { batchServices = true; }

    internal WindowsProcessFeed(Func<Frame> read, Func<ProcessIdentity, ImageInfo> inspect,
        Func<uint, IReadOnlyList<string>?> services, Func<string?, SignatureInfo> signature,
        string language = "ko", Func<TimeSpan>? intervalProvider = null, Func<ProcessIdentity, bool?>? alive = null,
        IProcessDatabase? database = null, IProcessMatcher? matcher = null, bool enableActions = false,
        Func<string>? languageProvider = null)
    {
        if ((database == null) != (matcher == null))
            throw new ArgumentException("Supply both database and matcher.");
        this.enableActions = enableActions;
        this.database = database;
        this.matcher = matcher;
        this.alive = alive ?? (_ => true);
        interval = intervalProvider ?? (() => TimeSpan.FromSeconds(1));
        this.read = read;
        this.inspect = inspect;
        this.services = services;
        this.signature = signature;
        processLanguage = new(language, languageProvider);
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

    private static long? TransferRate(Sample last, Sample current, double seconds)
    {
        if (seconds <= 0 || last.ReadBytes is not long r0 || current.ReadBytes is not long r1 ||
            last.WrittenBytes is not long w0 || current.WrittenBytes is not long w1 ||
            r0 < 0 || w0 < 0 || r1 < r0 || w1 < w0) return null;

        double rate = ((double)(r1 - r0) + (w1 - w0)) / seconds;
        return rate < (double)long.MaxValue ? (long)rate : null;
    }

    internal ProcessSnapshot Build(Frame frame, Frame? previous,
        Dictionary<ProcessIdentity, ImageInfo> cache, long sequence, CancellationToken token)
    {
        var language = processLanguage.Current;
        long interval = frame.Total - (previous?.Total ?? frame.Total);
        double? Percent(long ticks) => interval > 0 && ticks >= 0
            ? Math.Clamp(100d * ticks / interval, 0, 100) : null;
        var summary = new SystemSummary(previous is null ? null :
            Percent(interval - (frame.Idle - previous.Idle)), frame.Memory, frame.Used, frame.Elevated);
        // CPU time is summed across processors. I/O needs elapsed wall time instead.
        double seconds = previous?.Timestamp is long start && frame.Timestamp is long end && end > start
            ? (end - start) / (double)Stopwatch.Frequency : 0;
        var before = previous?.Processes.Where(p => p.Identity.HasValue)
            .ToDictionary(p => p.Identity!.Value);
        var active = new HashSet<ProcessIdentity>();
        var rows = new List<ProcessRow>(frame.Processes.Count);
        var parents = frame.Processes.ToDictionary(p => p.Pid);
        var serviceMap = new Lazy<Dictionary<uint, List<string>>?>(ServiceMap.ReadAll);
        foreach (var process in frame.Processes)
        {
            token.ThrowIfCancellationRequested();
            double? cpu = null;
            long? disk = null;
            ImageInfo? image = null;
            MatchResult? match = null;
            bool shared = false;
            if (process.Identity is { } id)
            {
                active.Add(id);
                if (!cache.TryGetValue(id, out image))
                {
                    image = inspect(id);
                    if (image.Path != null || image.AccessDenied) cache[id] = image;
                }
                if (database != null && image.Path != null && !image.AccessDenied &&
                    database.Find(process.Name) is { Count: > 0 } candidates)
                {
                    if (batchServices || image.Signature == null)
                        cache[id] = image = image with { Signature = signature(image.Path) };
                    IReadOnlyList<string>? hosted = null;
                    if (candidates.Any(r => r.Match.ServiceNames?.Length > 0) ||
                        process.Name.Equals("svchost.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!batchServices) hosted = services(id.ProcessId);
                        else if (serviceMap.Value is { } map) hosted = map.GetValueOrDefault(id.ProcessId) ?? [];
                    }
                    shared = hosted?.Count > 1;
                    var parent = parents.GetValueOrDefault(process.ParentPid);
                    var state = ProcessRules.Parent(process.Created, parent?.Created,
                        process.ParentPid != 0 && parent == null);
                    match = matcher!.Match(database, new(process.Name, image.Path, image.Signature,
                        state, parent?.Name, hosted, image.Critical));
                }
                if (before != null && before.TryGetValue(id, out var last))
                {
                    cpu = Percent(process.CpuTicks - last.CpuTicks);
                    if (!image.AccessDenied) disk = TransferRate(last, process, seconds);
                }
            }

            var verification = image?.AccessDenied == true ? VerificationState.AccessDenied
                : match?.Verification ?? VerificationState.Unknown;
            var decision = match?.Decision ?? policy.Evaluate(image?.Critical, process.Pid == 4, verification, [], false);
            var primary = verification is VerificationState.Verified or VerificationState.Partial
                ? match?.Rules.FirstOrDefault() : null;
            var impact = primary == null ? "" :
                string.Join(" ", match!.Rules.Select(r => r.Safety.Impact.In(language)).Distinct());
            bool canClose = enableActions && database?.Errors.Count == 0 && process.Identity is { } identity &&
                ActionPolicy.Allows(identity, process.Name, image?.Critical, shared, match, decision.RecommendedAction);
            rows.Add(new(process.Identity, process.Pid, process.Name, primary?.DisplayName.In(language) ?? process.Name,
                primary?.Publisher, primary?.Category, primary?.GroupId, primary?.Tags ?? [],
                cpu, process.PrivateBytes, verification, Summary(verification, language), decision.Level,
                primary?.Description.In(language) ?? "", impact, decision.RecommendedAction, canClose, disk));
        }
        foreach (var old in cache.Keys.Where(key => !active.Contains(key)).ToArray())
            cache.Remove(old);
        return new(sequence, DateTimeOffset.UtcNow, summary, rows.AsReadOnly());
    }

    private static string Summary(VerificationState state, string language) => state switch
    {
        VerificationState.Verified => ProcessRules.SignatureSummary(SignatureState.ValidOfflineRevocationUnchecked, language),
        VerificationState.Partial => ProcessRules.Text(language, "일부 정보만 확인", "Partially verified"),
        VerificationState.AccessDenied => ProcessRules.Text(language, "접근 권한 제한", "Access denied"),
        VerificationState.Mismatch => ProcessRules.Text(language, "식별 정보 불일치", "Identity mismatch"),
        VerificationState.Ambiguous => ProcessRules.Text(language, "규칙 충돌", "Conflicting rules"),
        _ => ProcessRules.Text(language, "정보 없음(확인 필요)", "Information unavailable")
    };

    public Task<ProcessDetail?> GetDetailAsync(ProcessIdentity identity) =>
        Task.Run(() => Detail(identity, processLanguage.Current));

    private ProcessDetail? Detail(ProcessIdentity id, string language)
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
        var result = matcher?.Match(database!, new(current.Name, image.Path, trust, state,
            parent?.Name, hosted, image.Critical));
        var rules = result?.Rules ?? [];
        bool? Combine(Func<ProcessRule, bool?> select) =>
            rules.Any(r => select(r) == true) ? true :
            rules.Count > 0 && rules.All(r => select(r) == false) ? false : null;
        return new(id, hosted, result?.Reasons.Select(code => Explain(code, language)).ToArray() ?? [], Combine(r => r.Safety.AutoRestart),
            Combine(r => r.Safety.DataLossRisk), result?.Decision.RequiresConfirmation ?? false,
            current.ParentPid, state, trust.State, image.Critical, result?.Verification ?? VerificationState.Unknown,
            Mask(image.Path!), trust.SignerCommonName);
    }

    private static string Explain(string code, string language) => code switch
    {
        "path" => ProcessRules.Text(language, "실행 파일이 알려진 설치 위치와 다른 곳에 있습니다.", "The file is outside its expected installation folder."),
        "parent" => ProcessRules.Text(language, "이 프로그램을 시작한 앱이 예상과 다릅니다.", "A different app started this program."),
        "signature" => ProcessRules.Text(language, "파일의 디지털 서명이 없거나 신뢰할 수 없습니다.", "The file has no trusted digital signature."),
        "signer" => ProcessRules.Text(language, "파일에 서명한 회사가 예상과 다릅니다.", "The file was signed by a different publisher."),
        "microsoft-root" => ProcessRules.Text(language, "Microsoft 서명 확인 결과가 예상과 다릅니다.", "The Microsoft signature check did not match the expected result."),
        "thumbprint" => ProcessRules.Text(language, "서명 인증서가 등록된 인증서와 다릅니다.", "The signing certificate differs from the one on record."),
        _ => ProcessRules.Text(language, "프로그램 정보를 확인할 수 없습니다.", "The program could not be identified.")
    };

    internal static string Mask(string path)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (home.Length > 0 && path.StartsWith(home + @"\", StringComparison.OrdinalIgnoreCase))
            return "%USERPROFILE%" + path[home.Length..];
        return System.Text.RegularExpressions.Regex.Replace(path, @"^[A-Za-z]:\\Users\\[^\\]+\\",
            @"%USERPROFILE%\", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }
}
