using System.Globalization;
using ClearTask.App.Infrastructure;
using ClearTask.App.Services;
using ClearTask.Core;

namespace ClearTask.App.ViewModels;

public sealed class ProcessItemViewModel : ObservableObject
{
    private ProcessRow row;
    private IReadOnlyList<ProcessRow> groupMembers;

    public ProcessItemViewModel(string rowKey, ProcessRow row, IReadOnlyList<ProcessRow>? groupMembers = null)
    {
        RowKey = rowKey;
        this.row = row;
        this.groupMembers = groupMembers ?? [row];
    }

    internal string RowKey { get; }
    public ProcessRow Row => row;
    public IReadOnlyList<ProcessRow> GroupMembers => groupMembers;
    public int MemberCount => groupMembers.Count;
    public bool IsGroupRow => groupMembers.Count > 1;
    public string MemberCountBadge => groupMembers.Count > 1
        ? LocalizationManager.T($"{groupMembers.Count}", $"{groupMembers.Count}개")
        : string.Empty;

    public ProcessIdentity? Identity => row.Identity;
    public uint ProcessId => row.ProcessId;
    public string ExecutableName => row.ExecutableName;
    public string DisplayName => row.DisplayName;
    public string? Publisher => row.Publisher;
    public string? Category => row.Category;
    public string? GroupId => row.GroupId;
    public IReadOnlyList<string> Tags => row.Tags;
    public double? CpuPercent => row.CpuPercent;
    public long? PrivateWorkingSetBytes => row.PrivateWorkingSetBytes;
    public long? DiskBytesPerSecond => row.DiskBytesPerSecond;
    public long IoSortKey => row.DiskBytesPerSecond ?? -1L;
    public VerificationState Verification => row.Verification;
    public string VerificationSummary => row.VerificationSummary;
    public SafetyLevel? Level => row.Level;
    public string Description => row.Description;
    public string Impact => row.Impact;
    public RecommendedAction RecommendedAction => row.RecommendedAction;
    public bool CanClose => row.CanClose;

    public string SecondaryLine =>
        IsGroupRow
            ? string.IsNullOrWhiteSpace(row.Description)
                ? LocalizationManager.T($"{MemberCount} grouped processes · {row.ExecutableName}", $"프로세스 {MemberCount}개 묶음 · {row.ExecutableName}")
                : LocalizationManager.T($"{row.Description} · {MemberCount} processes", $"{row.Description} · 프로세스 {MemberCount}개")
            : string.IsNullOrWhiteSpace(row.Description)
                ? $"{row.ExecutableName} · PID {row.ProcessId}"
                : $"{row.Description} · {row.ExecutableName}";

    public string CpuDisplay =>
        row.CpuPercent is { } cpu
            ? string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", cpu)
            : "-";

    public string MemoryDisplay => FormatBytes(row.PrivateWorkingSetBytes);

    public string IoDisplay => FormatTransferRate(row.DiskBytesPerSecond);

    public string SafetyBadgeText => row.Level switch
    {
        SafetyLevel.Safe => LocalizationManager.T("Safe", "안전"),
        SafetyLevel.Caution => LocalizationManager.T("Caution", "주의"),
        SafetyLevel.Discouraged => LocalizationManager.T("Discouraged", "비권장"),
        SafetyLevel.Forbidden => LocalizationManager.T("Forbidden", "절대 금지"),
        _ => LocalizationManager.T("Review", "확인 필요")
    };

    public string TopConsumerMetric =>
        row.DiskBytesPerSecond is >= 102_400L
            ? $"{MemoryDisplay} · CPU {CpuDisplay} · I/O {IoDisplay}"
            : $"{MemoryDisplay} · CPU {CpuDisplay}";

    // 2 GB = 100% calm visual memory gauge for non-technical scanability.
    public double MemoryBarPercent =>
        row.PrivateWorkingSetBytes is > 0
            ? Math.Clamp(row.PrivateWorkingSetBytes.Value / (2d * 1024d * 1024d * 1024d) * 100d, 2d, 100d)
            : 0d;

    public bool IsHighResource =>
        (row.CpuPercent ?? 0d) >= 20d
        || (row.PrivateWorkingSetBytes ?? 0L) >= 512L * 1024L * 1024L
        || (row.DiskBytesPerSecond ?? 0L) >= 10L * 1024L * 1024L;

    public void NotifyThemeChanged() => OnPropertyChanged(nameof(Level));

    public void NotifyLanguageChanged()
    {
        OnPropertyChanged(nameof(MemberCountBadge));
        OnPropertyChanged(nameof(SecondaryLine));
        OnPropertyChanged(nameof(SafetyBadgeText));
    }

    public int SafetySortOrder => row.Level switch
    {
        SafetyLevel.Safe => 0,
        SafetyLevel.Caution => 1,
        null => 2,
        SafetyLevel.Discouraged => 3,
        SafetyLevel.Forbidden => 4,
        _ => 5
    };

    public bool IsKoreaSecurity =>
        row.Category is "korea-banking-security" or "korea-government-security"
        || row.Tags.Contains("korea", StringComparer.OrdinalIgnoreCase);

    public bool NeedsAttention =>
        row.Verification is VerificationState.Mismatch or VerificationState.Ambiguous or VerificationState.Unknown or VerificationState.Partial;

    public void UpdateFrom(ProcessRow updated, IReadOnlyList<ProcessRow>? members = null)
    {
        var previous = row;
        int prevCount = groupMembers.Count;
        row = updated;
        groupMembers = members ?? [updated];

        if (prevCount != groupMembers.Count || members is not null)
        {
            OnPropertyChanged(nameof(GroupMembers));
            OnPropertyChanged(nameof(MemberCount));
            OnPropertyChanged(nameof(IsGroupRow));
            OnPropertyChanged(nameof(MemberCountBadge));
            OnPropertyChanged(nameof(SecondaryLine));
        }

        if (previous.DisplayName != updated.DisplayName)
            OnPropertyChanged(nameof(DisplayName));
        if (previous.ExecutableName != updated.ExecutableName || previous.Description != updated.Description)
        {
            OnPropertyChanged(nameof(ExecutableName));
            OnPropertyChanged(nameof(Description));
            OnPropertyChanged(nameof(SecondaryLine));
        }
        if (previous.Publisher != updated.Publisher)
            OnPropertyChanged(nameof(Publisher));
        if (previous.Category != updated.Category)
            OnPropertyChanged(nameof(Category));
        if (previous.CpuPercent != updated.CpuPercent)
        {
            OnPropertyChanged(nameof(CpuPercent));
            OnPropertyChanged(nameof(CpuDisplay));
            OnPropertyChanged(nameof(IsHighResource));
            OnPropertyChanged(nameof(TopConsumerMetric));
        }
        if (previous.PrivateWorkingSetBytes != updated.PrivateWorkingSetBytes)
        {
            OnPropertyChanged(nameof(PrivateWorkingSetBytes));
            OnPropertyChanged(nameof(MemoryDisplay));
            OnPropertyChanged(nameof(MemoryBarPercent));
            OnPropertyChanged(nameof(IsHighResource));
            OnPropertyChanged(nameof(TopConsumerMetric));
        }
        if (previous.DiskBytesPerSecond != updated.DiskBytesPerSecond)
        {
            OnPropertyChanged(nameof(DiskBytesPerSecond));
            OnPropertyChanged(nameof(IoSortKey));
            OnPropertyChanged(nameof(IoDisplay));
            OnPropertyChanged(nameof(IsHighResource));
            OnPropertyChanged(nameof(TopConsumerMetric));
        }
        if (previous.Verification != updated.Verification)
        {
            OnPropertyChanged(nameof(Verification));
            OnPropertyChanged(nameof(NeedsAttention));
        }
        if (previous.VerificationSummary != updated.VerificationSummary)
            OnPropertyChanged(nameof(VerificationSummary));
        if (previous.Level != updated.Level)
        {
            OnPropertyChanged(nameof(Level));
            OnPropertyChanged(nameof(SafetyBadgeText));
            OnPropertyChanged(nameof(SafetySortOrder));
        }
        if (previous.Impact != updated.Impact)
            OnPropertyChanged(nameof(Impact));
        if (previous.RecommendedAction != updated.RecommendedAction)
            OnPropertyChanged(nameof(RecommendedAction));
        if (previous.CanClose != updated.CanClose)
            OnPropertyChanged(nameof(CanClose));
    }

    public static string FormatBytes(long? bytes)
    {
        if (bytes is null or < 0)
            return "-";

        const double kb = 1024d;
        const double mb = kb * 1024d;
        const double gb = mb * 1024d;

        if (bytes >= gb)
            return string.Format(CultureInfo.InvariantCulture, "{0:0.00} GB", bytes / gb);
        if (bytes >= mb)
            return string.Format(CultureInfo.InvariantCulture, "{0:0.0} MB", bytes / mb);
        return string.Format(CultureInfo.InvariantCulture, "{0:0} KB", bytes / kb);
    }

    public static string FormatTransferRate(long? bytesPerSecond)
    {
        if (bytesPerSecond is null or < 0)
            return "-";
        if (bytesPerSecond == 0)
            return "0 B/s";

        const double kb = 1024d;
        const double mb = kb * 1024d;
        const double gb = mb * 1024d;

        if (bytesPerSecond >= gb)
            return string.Format(CultureInfo.InvariantCulture, "{0:0.0} GB/s", bytesPerSecond / gb);
        if (bytesPerSecond >= mb)
            return string.Format(CultureInfo.InvariantCulture, "{0:0.0} MB/s", bytesPerSecond / mb);
        if (bytesPerSecond >= kb)
            return string.Format(CultureInfo.InvariantCulture, "{0:0.0} KB/s", bytesPerSecond / kb);
        return string.Format(CultureInfo.InvariantCulture, "{0} B/s", bytesPerSecond);
    }
}
