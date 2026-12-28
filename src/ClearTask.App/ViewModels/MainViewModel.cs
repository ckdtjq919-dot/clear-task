using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using ClearTask.App.Infrastructure;
using ClearTask.App.Services;
using ClearTask.App.Views;
using ClearTask.Core;

namespace ClearTask.App.ViewModels;

public enum ProcessQuickFilter
{
    All,
    SafeToClose,
    KoreaSecurity,
    NeedsAttention
}

public enum ProcessSortMode
{
    MemoryDesc,
    CpuDesc,
    IoDesc,
    SafetyAsc,
    NameAsc
}

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly IProcessFeed feed;
    private readonly IProcessDetailProvider detailProvider;
    private readonly IProcessController? controller;
    private readonly ObservableCollection<ProcessItemViewModel> processes = [];
    private readonly Dictionary<string, ProcessItemViewModel> index = new(StringComparer.Ordinal);
    private readonly ObservableCollection<ProcessItemViewModel> topConsumers = [];
    private readonly Queue<double> cpuSamples = new(32);
    private const int MaxTelemetrySamples = 30;
    private const double SparklineWidth = 184d;
    private const double SparklineHeight = 28d;

    private PointCollection cpuHistoryPoints = new();
    private PointCollection cpuHistoryAreaPoints = new();

    private CancellationTokenSource? feedCts;
    private CancellationTokenSource? detailCts;
    private Func<ActionDialogRequest, bool>? confirmationHandler;
    private long lastSequence;
    private ProcessSnapshot? latestSnapshot;

    private ProcessItemViewModel? selectedProcess;
    private string searchQuery = string.Empty;
    private ProcessQuickFilter activeFilter = ProcessQuickFilter.All;
    private ProcessSortMode sortMode = ProcessSortMode.MemoryDesc;
    private bool isGroupedByApp = true;
    private bool isDarkTheme;
    private string currentLanguage = LocalizationManager.CurrentLanguage;
    private bool isPaused;
    private bool isMinimized;
    private bool isExecutingAction;
    private string totalCpuDisplay = "-";
    private string memorySummaryDisplay = "-";
    private double memoryUsagePercent;
    private bool isElevated;
    private DateTimeOffset? lastCapturedAt;
    private string? feedErrorMessage;
    private string? elevationNoticeMessage;

    public MainViewModel(
        IProcessFeed feed,
        IProcessDetailProvider detailProvider,
        IProcessController? controller = null,
        string modeBadgeText = "Safe Monitor & Control",
        string? initialNotice = null)
    {
        this.feed = feed;
        this.detailProvider = detailProvider;
        this.controller = controller;
        ModeBadgeText = modeBadgeText;
        elevationNoticeMessage = initialNotice;

        ProcessesView = CollectionViewSource.GetDefaultView(processes);
        ProcessesView.Filter = MatchesFilter;
        ApplySort();

        DetailViewModel = new ProcessDetailViewModel();
        TogglePauseCommand = new RelayCommand(TogglePause);
        ToggleThemeCommand = new RelayCommand(ToggleTheme);
        ToggleLanguageCommand = new RelayCommand(ToggleLanguage);
        ToggleGroupingCommand = new RelayCommand(() => IsGroupedByApp = !IsGroupedByApp);
        ExpandGroupCommand = new RelayCommand(ExpandSelectedGroup);
        RequestElevationCommand = new RelayCommand(RequestElevation, () => !IsElevated);
        ExecuteSelectedActionCommand = new RelayCommand(() => _ = ExecuteSelectedActionAsync(), CanExecuteSelectedAction);
        SelectFilterCommand = new RelayCommand(SelectFilter);
        SelectTopConsumerCommand = new RelayCommand(SelectTopConsumer);
        ClearSearchCommand = new RelayCommand(() => SearchQuery = string.Empty);
        ResetFiltersCommand = new RelayCommand(ResetFilters);
        HandleEscapeCommand = new RelayCommand(HandleEscape);
    }

    public event Action<bool>? MinimizedChanged;
    public event Action<string>? LanguageChanged;

    public string ModeBadgeText { get; }
    public ICollectionView ProcessesView { get; }
    public ObservableCollection<ProcessItemViewModel> TopConsumers => topConsumers;
    public ProcessDetailViewModel DetailViewModel { get; }

    public RelayCommand TogglePauseCommand { get; }
    public RelayCommand ToggleThemeCommand { get; }
    public RelayCommand ToggleLanguageCommand { get; }
    public RelayCommand ToggleGroupingCommand { get; }
    public RelayCommand ExpandGroupCommand { get; }
    public RelayCommand RequestElevationCommand { get; }
    public RelayCommand ExecuteSelectedActionCommand { get; }
    public RelayCommand SelectFilterCommand { get; }
    public RelayCommand SelectTopConsumerCommand { get; }
    public RelayCommand ClearSearchCommand { get; }
    public RelayCommand ResetFiltersCommand { get; }
    public RelayCommand HandleEscapeCommand { get; }

    public bool IsDarkTheme
    {
        get => isDarkTheme;
        set
        {
            if (SetProperty(ref isDarkTheme, value))
            {
                Services.ThemeManager.Apply(value);
                OnPropertyChanged(nameof(ThemeToggleLabel));
                foreach (var p in processes)
                    p.NotifyThemeChanged();
                DetailViewModel.RefreshFromItem();
            }
        }
    }

    public string ThemeToggleLabel => isDarkTheme
        ? LocalizationManager.T("Light Mode", "라이트 모드")
        : LocalizationManager.T("Dark Mode", "다크 모드");

    public string CurrentLanguage
    {
        get => currentLanguage;
        set
        {
            string normalized = LocalizationManager.Normalize(value);
            if (SetProperty(ref currentLanguage, normalized))
            {
                LocalizationManager.Apply(normalized);
                LanguageChanged?.Invoke(normalized);
                NotifyLanguageChanged();
            }
        }
    }

    public bool IsKorean => currentLanguage.Equals("ko", StringComparison.OrdinalIgnoreCase);
    public string LanguageToggleLabel => IsKorean ? "English" : "한국어";

    public void SetConfirmationHandler(Func<ActionDialogRequest, bool> handler) =>
        confirmationHandler = handler;

    public bool IsGroupedByApp
    {
        get => isGroupedByApp;
        set
        {
            if (SetProperty(ref isGroupedByApp, value))
            {
                OnPropertyChanged(nameof(GroupingToggleLabel));
                if (latestSnapshot is not null)
                    RebuildDisplayRows(latestSnapshot.Rows);
            }
        }
    }

    public string GroupingToggleLabel => isGroupedByApp
        ? LocalizationManager.T("Group by App", "앱 단위 묶음")
        : LocalizationManager.T("Individual", "개별 프로세스");

    public string? ElevationNoticeMessage
    {
        get => elevationNoticeMessage;
        private set => SetProperty(ref elevationNoticeMessage, value);
    }

    public ProcessItemViewModel? SelectedProcess
    {
        get => selectedProcess;
        set
        {
            if (SetProperty(ref selectedProcess, value))
            {
                ExecuteSelectedActionCommand.RaiseCanExecuteChanged();
                _ = LoadDetailForSelectionAsync(value);
            }
        }
    }

    public string SearchQuery
    {
        get => searchQuery;
        set
        {
            if (SetProperty(ref searchQuery, value))
                RefreshFilterView();
        }
    }

    public ProcessQuickFilter ActiveFilter
    {
        get => activeFilter;
        set
        {
            if (SetProperty(ref activeFilter, value))
            {
                OnPropertyChanged(nameof(IsAllFilter));
                OnPropertyChanged(nameof(IsSafeFilter));
                OnPropertyChanged(nameof(IsKoreaFilter));
                OnPropertyChanged(nameof(IsAttentionFilter));
                RefreshFilterView();
            }
        }
    }

    public bool IsAllFilter => activeFilter == ProcessQuickFilter.All;
    public bool IsSafeFilter => activeFilter == ProcessQuickFilter.SafeToClose;
    public bool IsKoreaFilter => activeFilter == ProcessQuickFilter.KoreaSecurity;
    public bool IsAttentionFilter => activeFilter == ProcessQuickFilter.NeedsAttention;

    public ProcessSortMode SortMode
    {
        get => sortMode;
        set
        {
            if (SetProperty(ref sortMode, value))
                ApplySort();
        }
    }

    public bool IsPaused
    {
        get => isPaused;
        set
        {
            if (SetProperty(ref isPaused, value))
            {
                OnPropertyChanged(nameof(PauseButtonLabel));
                OnPropertyChanged(nameof(LiveStatusText));
            }
        }
    }

    public string PauseButtonLabel => isPaused
        ? LocalizationManager.T("Resume", "모니터링 재개")
        : LocalizationManager.T("Pause", "일시 정지");

    public string LiveStatusText => isPaused
        ? LocalizationManager.T("Paused", "일시 정지")
        : LocalizationManager.T("Live", "실시간");

    public PointCollection CpuHistoryPoints
    {
        get => cpuHistoryPoints;
        private set => SetProperty(ref cpuHistoryPoints, value);
    }

    public PointCollection CpuHistoryAreaPoints
    {
        get => cpuHistoryAreaPoints;
        private set => SetProperty(ref cpuHistoryAreaPoints, value);
    }

    public bool IsMinimized
    {
        get => isMinimized;
        set
        {
            if (SetProperty(ref isMinimized, value))
                MinimizedChanged?.Invoke(value);
        }
    }

    public string TotalCpuDisplay
    {
        get => totalCpuDisplay;
        private set => SetProperty(ref totalCpuDisplay, value);
    }

    public string MemorySummaryDisplay
    {
        get => memorySummaryDisplay;
        private set => SetProperty(ref memorySummaryDisplay, value);
    }

    public double MemoryUsagePercent
    {
        get => memoryUsagePercent;
        private set => SetProperty(ref memoryUsagePercent, value);
    }

    public bool IsElevated
    {
        get => isElevated;
        private set
        {
            if (SetProperty(ref isElevated, value))
            {
                OnPropertyChanged(nameof(ElevationLabel));
                OnPropertyChanged(nameof(CanRequestElevation));
                RequestElevationCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool CanRequestElevation => !isElevated;

    public string ElevationLabel => isElevated
        ? LocalizationManager.T("Running as Administrator", "관리자 권한 실행 중")
        : LocalizationManager.T("Standard User", "일반 사용자 권한");

    public string LastUpdatedDisplay => lastCapturedAt is { } ts
        ? LocalizationManager.T($"Updated {ts.ToLocalTime():HH:mm:ss}", $"갱신 {ts.ToLocalTime():HH:mm:ss}")
        : LocalizationManager.T("Connecting...", "연결 대기 중...");

    public string? FeedErrorMessage
    {
        get => feedErrorMessage;
        private set
        {
            if (SetProperty(ref feedErrorMessage, value))
                OnPropertyChanged(nameof(IsInitialLoading));
        }
    }

    public int TotalCount => processes.Count;
    public int SafeCount => processes.Count(p => p.Level == SafetyLevel.Safe);
    public int KoreaSecurityCount => processes.Count(p => p.IsKoreaSecurity);
    public int AttentionCount => processes.Count(p => p.NeedsAttention);
    public bool IsInitialLoading => processes.Count == 0 && FeedErrorMessage is null;
    public bool HasNoFilteredResults => processes.Count > 0 && ProcessesView.IsEmpty;

    public string CountSummary => LocalizationManager.T(
        $"{TotalCount} processes · {SafeCount} safe",
        $"전체 {TotalCount}개 · 정리 안전 {SafeCount}개");

    public async Task StartAsync()
    {
        Stop();
        feedCts = new CancellationTokenSource();
        var token = feedCts.Token;

        try
        {
            await foreach (var snapshot in feed.WatchAsync(token).ConfigureAwait(false))
            {
                if (token.IsCancellationRequested || isPaused)
                    continue;

                var dispatcher = Application.Current?.Dispatcher;
                if (dispatcher is null)
                    break;

                await dispatcher.InvokeAsync(
                    () => ApplySnapshot(snapshot),
                    System.Windows.Threading.DispatcherPriority.Background,
                    token);
            }
        }
        catch (OperationCanceledException)
        {
            // Expected on shutdown.
        }
        catch (Exception ex)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher is not null)
            {
                await dispatcher.InvokeAsync(() =>
                    FeedErrorMessage = LocalizationManager.T(
                        $"Failed to load monitoring data: {ex.Message}",
                        $"모니터링 데이터를 불러오는 중 오류가 발생했습니다: {ex.Message}"));
            }
        }
    }

    public void Stop()
    {
        feedCts?.Cancel();
        feedCts?.Dispose();
        feedCts = null;

        detailCts?.Cancel();
        detailCts?.Dispose();
        detailCts = null;
    }

    public void Dispose() => Stop();

    internal void ApplySnapshot(ProcessSnapshot snapshot)
    {
        if (snapshot.Sequence <= lastSequence)
            return;

        lastSequence = snapshot.Sequence;
        latestSnapshot = snapshot;
        FeedErrorMessage = null;

        UpdateSystemSummary(snapshot.Summary, snapshot.CapturedAt);
        RebuildDisplayRows(snapshot.Rows);
    }

    private void RebuildDisplayRows(IReadOnlyList<ProcessRow> rawRows)
    {
        var projected = isGroupedByApp ? BuildGroupedRows(rawRows) : rawRows.Select(r => (Key: BuildRowKey(r), Row: r, Members: (IReadOnlyList<ProcessRow>)[r])).ToList();

        HashSet<string> seen = new(projected.Count, StringComparer.Ordinal);
        bool structuralChange = false;

        foreach (var (key, row, members) in projected)
        {
            seen.Add(key);

            if (index.TryGetValue(key, out var existing))
            {
                existing.UpdateFrom(row, members);
            }
            else
            {
                var vm = new ProcessItemViewModel(key, row, members);
                index[key] = vm;
                processes.Add(vm);
                structuralChange = true;
            }
        }

        for (int i = processes.Count - 1; i >= 0; i--)
        {
            var candidate = processes[i];
            if (!seen.Contains(candidate.RowKey))
            {
                index.Remove(candidate.RowKey);
                processes.RemoveAt(i);
                structuralChange = true;
                if (ReferenceEquals(selectedProcess, candidate))
                    SelectedProcess = null;
            }
        }

        if (selectedProcess is not null)
        {
            DetailViewModel.RefreshFromItem();
            ExecuteSelectedActionCommand.RaiseCanExecuteChanged();
        }

        if (structuralChange || topConsumers.Count == 0)
            RefreshFilterView();

        UpdateTopConsumers();
        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(SafeCount));
        OnPropertyChanged(nameof(KoreaSecurityCount));
        OnPropertyChanged(nameof(AttentionCount));
        OnPropertyChanged(nameof(IsInitialLoading));
        OnPropertyChanged(nameof(HasNoFilteredResults));
        OnPropertyChanged(nameof(CountSummary));
    }

    private static List<(string Key, ProcessRow Row, IReadOnlyList<ProcessRow> Members)> BuildGroupedRows(IReadOnlyList<ProcessRow> rawRows)
    {
        List<(string Key, ProcessRow Row, IReadOnlyList<ProcessRow> Members)> result = [];
        Dictionary<string, List<ProcessRow>> groups = new(StringComparer.OrdinalIgnoreCase);

        foreach (var row in rawRows)
        {
            // Never merge Mismatch, AccessDenied, Unknown, or Ambiguous items into a benign app group.
            bool canGroup = row.Verification is VerificationState.Verified or VerificationState.Partial
                && !string.IsNullOrWhiteSpace(row.GroupId);

            if (!canGroup)
            {
                result.Add((BuildRowKey(row), row, [row]));
                continue;
            }

            string groupKey = $"group:{row.GroupId}";
            if (!groups.TryGetValue(groupKey, out var list))
                groups[groupKey] = list = [];
            list.Add(row);
        }

        foreach (var (groupKey, members) in groups)
        {
            if (members.Count == 1)
            {
                var only = members[0];
                result.Add((BuildRowKey(only), only, members));
                continue;
            }

            var primary = members.OrderByDescending(m => m.PrivateWorkingSetBytes ?? 0L).First();
            double? cpuSum = members.Any(m => m.CpuPercent.HasValue)
                ? Math.Clamp(members.Sum(m => m.CpuPercent ?? 0d), 0, 100)
                : null;
            long? memSum = members.Any(m => m.PrivateWorkingSetBytes.HasValue)
                ? members.Sum(m => m.PrivateWorkingSetBytes ?? 0L)
                : null;
            long? ioSum = members.Any(m => m.DiskBytesPerSecond.HasValue)
                ? members.Sum(m => m.DiskBytesPerSecond ?? 0L)
                : null;

            SafetyLevel? strictest = CombineStrictestLevel(members);
            var combined = primary with
            {
                CpuPercent = cpuSum,
                PrivateWorkingSetBytes = memSum,
                DiskBytesPerSecond = ioSum,
                Level = strictest,
                RecommendedAction = RecommendedAction.None,
                CanClose = false
            };

            result.Add((groupKey, combined, members));
        }

        return result;
    }

    private static SafetyLevel? CombineStrictestLevel(IReadOnlyList<ProcessRow> members)
    {
        SafetyLevel? strictest = null;
        bool hasNull = false;
        foreach (var m in members)
        {
            if (m.Level == SafetyLevel.Forbidden)
                return SafetyLevel.Forbidden;
            if (m.Level is null)
                hasNull = true;
            else if (strictest is null || m.Level > strictest)
                strictest = m.Level;
        }
        return hasNull ? null : strictest;
    }

    private void UpdateSystemSummary(SystemSummary summary, DateTimeOffset capturedAt)
    {
        TotalCpuDisplay = summary.TotalCpuPercent is { } cpu
            ? string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", cpu)
            : "-";

        if (summary.TotalCpuPercent is { } sample)
            RecordCpuSample(sample);

        if (summary.TotalMemoryBytes is > 0 && summary.UsedMemoryBytes is >= 0)
        {
            double pct = Math.Clamp(100d * summary.UsedMemoryBytes.Value / summary.TotalMemoryBytes.Value, 0, 100);
            MemoryUsagePercent = pct;
            MemorySummaryDisplay = string.Format(
                CultureInfo.InvariantCulture,
                "{0} / {1} ({2:0}%)",
                ProcessItemViewModel.FormatBytes(summary.UsedMemoryBytes),
                ProcessItemViewModel.FormatBytes(summary.TotalMemoryBytes),
                pct);
        }
        else
        {
            MemoryUsagePercent = 0;
            MemorySummaryDisplay = "-";
        }

        IsElevated = summary.IsElevated;
        lastCapturedAt = capturedAt;
        OnPropertyChanged(nameof(LastUpdatedDisplay));
    }

    private void RecordCpuSample(double cpuPercent)
    {
        double clamped = Math.Clamp(cpuPercent, 0d, 100d);
        if (cpuSamples.Count >= MaxTelemetrySamples)
            cpuSamples.Dequeue();
        cpuSamples.Enqueue(clamped);

        int count = cpuSamples.Count;
        var line = new PointCollection(count + 1);
        var area = new PointCollection(count + 3);

        double step = SparklineWidth / (MaxTelemetrySamples - 1);
        double startX = count == 1 ? SparklineWidth - step : (MaxTelemetrySamples - count) * step;

        area.Add(new Point(startX, SparklineHeight));
        int idx = 0;
        foreach (double v in cpuSamples)
        {
            double x = startX + idx * step;
            double y = SparklineHeight - (v / 100d) * (SparklineHeight - 3d) - 1.5d;
            var pt = new Point(x, y);
            line.Add(pt);
            area.Add(pt);
            idx++;
        }
        if (count == 1)
        {
            var only = line[0];
            var flat = new Point(SparklineWidth, only.Y);
            line.Add(flat);
            area.Add(flat);
        }
        area.Add(new Point(SparklineWidth, SparklineHeight));

        line.Freeze();
        area.Freeze();
        CpuHistoryPoints = line;
        CpuHistoryAreaPoints = area;
    }

    private void UpdateTopConsumers()
    {
        var ranked = processes
            .OrderByDescending(p =>
                (p.PrivateWorkingSetBytes ?? 0L) / (1024d * 1024d)
                + (p.CpuPercent ?? 0d) * 25d
                + (p.DiskBytesPerSecond is > 0 ? (p.DiskBytesPerSecond.Value / (1024d * 1024d)) * 40d : 0d))
            .Take(3)
            .ToList();

        topConsumers.Clear();
        foreach (var item in ranked)
            topConsumers.Add(item);
    }

    private async Task LoadDetailForSelectionAsync(ProcessItemViewModel? item)
    {
        detailCts?.Cancel();
        detailCts?.Dispose();
        detailCts = new CancellationTokenSource();
        var token = detailCts.Token;

        DetailViewModel.BeginLoading(item);

        if (item is null)
            return;

        if (item.Identity is not { } identity)
        {
            DetailViewModel.ApplyDetail(null, LocalizationManager.T(
                "Process creation time is unavailable; details and actions are locked.",
                "프로세스 생성 시각을 확인할 수 없어 상세 조회 및 제어가 잠겨 있습니다."));
            return;
        }

        try
        {
            var detail = await detailProvider.GetDetailAsync(identity).ConfigureAwait(true);
            if (token.IsCancellationRequested || !ReferenceEquals(selectedProcess, item))
                return;

            if (detail is null)
                DetailViewModel.ApplyDetail(null, LocalizationManager.T(
                    "The selected process has exited or its PID was reused.",
                    "선택한 프로세스가 이미 종료되었거나 PID가 변경되었습니다."));
            else
                DetailViewModel.ApplyDetail(detail);
        }
        catch (OperationCanceledException)
        {
            // Selection changed before completion.
        }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested && ReferenceEquals(selectedProcess, item))
                DetailViewModel.ApplyDetail(null, LocalizationManager.T(
                    $"Failed to load details: {ex.Message}",
                    $"상세 정보를 불러오지 못했습니다: {ex.Message}"));
        }
    }

    private bool MatchesFilter(object obj)
    {
        if (obj is not ProcessItemViewModel item)
            return false;

        bool filterOk = activeFilter switch
        {
            ProcessQuickFilter.SafeToClose => item.Level == SafetyLevel.Safe,
            ProcessQuickFilter.KoreaSecurity => item.IsKoreaSecurity,
            ProcessQuickFilter.NeedsAttention => item.NeedsAttention,
            _ => true
        };

        if (!filterOk)
            return false;

        if (string.IsNullOrWhiteSpace(searchQuery))
            return true;

        string q = searchQuery.Trim();
        return item.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase)
            || item.ExecutableName.Contains(q, StringComparison.OrdinalIgnoreCase)
            || item.Description.Contains(q, StringComparison.OrdinalIgnoreCase)
            || (item.Publisher?.Contains(q, StringComparison.OrdinalIgnoreCase) == true)
            || item.Tags.Any(t => t.Contains(q, StringComparison.OrdinalIgnoreCase))
            || item.ProcessId.ToString(CultureInfo.InvariantCulture).Contains(q, StringComparison.Ordinal);
    }

    private void ApplySort()
    {
        using (ProcessesView.DeferRefresh())
        {
            ProcessesView.SortDescriptions.Clear();
            switch (sortMode)
            {
                case ProcessSortMode.CpuDesc:
                    ProcessesView.SortDescriptions.Add(new SortDescription(nameof(ProcessItemViewModel.CpuPercent), ListSortDirection.Descending));
                    break;
                case ProcessSortMode.IoDesc:
                    ProcessesView.SortDescriptions.Add(new SortDescription(nameof(ProcessItemViewModel.IoSortKey), ListSortDirection.Descending));
                    ProcessesView.SortDescriptions.Add(new SortDescription(nameof(ProcessItemViewModel.PrivateWorkingSetBytes), ListSortDirection.Descending));
                    break;
                case ProcessSortMode.SafetyAsc:
                    ProcessesView.SortDescriptions.Add(new SortDescription(nameof(ProcessItemViewModel.SafetySortOrder), ListSortDirection.Ascending));
                    ProcessesView.SortDescriptions.Add(new SortDescription(nameof(ProcessItemViewModel.PrivateWorkingSetBytes), ListSortDirection.Descending));
                    break;
                case ProcessSortMode.NameAsc:
                    ProcessesView.SortDescriptions.Add(new SortDescription(nameof(ProcessItemViewModel.DisplayName), ListSortDirection.Ascending));
                    break;
                default:
                    ProcessesView.SortDescriptions.Add(new SortDescription(nameof(ProcessItemViewModel.PrivateWorkingSetBytes), ListSortDirection.Descending));
                    break;
            }
        }
    }

    private void RefreshFilterView()
    {
        ProcessesView.Refresh();
        OnPropertyChanged(nameof(HasNoFilteredResults));
    }

    private void ToggleTheme() => IsDarkTheme = !IsDarkTheme;

    private void ToggleLanguage() => CurrentLanguage = IsKorean ? "en" : "ko";

    private void NotifyLanguageChanged()
    {
        OnPropertyChanged(nameof(IsKorean));
        OnPropertyChanged(nameof(LanguageToggleLabel));
        OnPropertyChanged(nameof(ThemeToggleLabel));
        OnPropertyChanged(nameof(GroupingToggleLabel));
        OnPropertyChanged(nameof(PauseButtonLabel));
        OnPropertyChanged(nameof(LiveStatusText));
        OnPropertyChanged(nameof(ElevationLabel));
        OnPropertyChanged(nameof(CountSummary));
        OnPropertyChanged(nameof(LastUpdatedDisplay));
        foreach (var p in processes)
            p.NotifyLanguageChanged();
        DetailViewModel.RefreshFromItem();
        if (selectedProcess is not null)
            _ = LoadDetailForSelectionAsync(selectedProcess);
    }

    private void ResetFilters()
    {
        ActiveFilter = ProcessQuickFilter.All;
        SearchQuery = string.Empty;
    }

    private void HandleEscape()
    {
        if (!string.IsNullOrWhiteSpace(SearchQuery))
            SearchQuery = string.Empty;
        else if (SelectedProcess is not null)
            SelectedProcess = null;
    }

    private bool CanExecuteSelectedAction() =>
        controller is not null
        && !isExecutingAction
        && selectedProcess is { CanClose: true, IsGroupRow: false, Identity: not null }
        && selectedProcess.RecommendedAction is RecommendedAction.Close or RecommendedAction.Restart;

    private async Task ExecuteSelectedActionAsync()
    {
        if (controller is null || isExecutingAction || selectedProcess is not { CanClose: true, IsGroupRow: false, Identity: { } id } item)
            return;

        var action = item.RecommendedAction;
        if (action is not (RecommendedAction.Close or RecommendedAction.Restart))
            return;

        var mode = action == RecommendedAction.Restart
            ? ActionDialogMode.RestartExplorer
            : ActionDialogMode.GracefulClose;

        var step1Request = new ActionDialogRequest(
            mode,
            item.DisplayName,
            item.ExecutableName,
            item.ProcessId,
            item.Level,
            item.SafetyBadgeText,
            item.Impact,
            DetailViewModel.Detail?.DataLossRisk,
            DetailViewModel.Detail?.AutoRestart);

        if (confirmationHandler is null || !confirmationHandler(step1Request))
            return;

        isExecutingAction = true;
        ExecuteSelectedActionCommand.RaiseCanExecuteChanged();
        DetailViewModel.SetActionProgress(true, LocalizationManager.T("Verifying safety & executing...", "안전 검증 및 작업 실행 중..."), false);

        try
        {
            var result = await controller.ExecuteAsync(new ProcessActionRequest(id, action, false), CancellationToken.None).ConfigureAwait(true);

            if (result.Outcome == ProcessActionOutcome.StillRunningNeedsForceConfirm && action == RecommendedAction.Close)
            {
                DetailViewModel.SetActionProgress(false, result.Message, true);

                var step2Request = step1Request with
                {
                    Mode = ActionDialogMode.ForceTerminateAfterTimeout,
                    ControllerReason = result.Message
                };
                if (confirmationHandler(step2Request))
                {
                    DetailViewModel.SetActionProgress(true, LocalizationManager.T("Re-verifying process & force terminating...", "동일 프로세스 재검증 및 강제 종료 중..."), true);
                    var forced = await controller.ExecuteAsync(new ProcessActionRequest(id, RecommendedAction.Close, true), CancellationToken.None).ConfigureAwait(true);
                    bool forcedWarn = forced.Outcome is not (ProcessActionOutcome.ClosedGracefully or ProcessActionOutcome.TerminatedForced or ProcessActionOutcome.Restarted);
                    DetailViewModel.SetActionProgress(false, forced.Message, forcedWarn);
                }
                return;
            }

            bool isWarning = result.Outcome is not (ProcessActionOutcome.ClosedGracefully or ProcessActionOutcome.TerminatedForced or ProcessActionOutcome.Restarted);
            DetailViewModel.SetActionProgress(false, result.Message, isWarning);
        }
        catch (Exception ex)
        {
            DetailViewModel.SetActionProgress(false, LocalizationManager.T(
                $"Action failed: {ex.Message}",
                $"작업 실행 중 오류가 발생했습니다: {ex.Message}"), true);
        }
        finally
        {
            isExecutingAction = false;
            ExecuteSelectedActionCommand.RaiseCanExecuteChanged();
        }
    }

    private void TogglePause() => IsPaused = !IsPaused;

    private void ExpandSelectedGroup()
    {
        if (selectedProcess is not { IsGroupRow: true } group)
            return;

        string targetName = group.ExecutableName;
        IsGroupedByApp = false;
        ActiveFilter = ProcessQuickFilter.All;
        SearchQuery = targetName;
    }

    private void RequestElevation()
    {
        if (IsElevated)
            return;

        var confirm = MessageBox.Show(
            LocalizationManager.T(
                "Restart ClearTask as Administrator?\n\nElevated mode lets ClearTask inspect protected Windows security and system processes more accurately.",
                "관리자 권한으로 ClearTask를 다시 시작할까요?\n\n관리자 권한에서는 Windows 보안·시스템 프로세스의 세부 정보를 더 정확하게 확인할 수 있습니다."),
            LocalizationManager.T("ClearTask — Restart as Administrator", "ClearTask — 관리자 권한 전환"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No);

        if (confirm != MessageBoxResult.Yes)
            return;

        var relaunch = Services.ElevationHelper.TryRelaunchElevated();
        switch (relaunch.Status)
        {
            case Services.ElevationRelaunchStatus.Launched:
                Application.Current?.Shutdown();
                break;
            case Services.ElevationRelaunchStatus.CancelledByUser:
                ElevationNoticeMessage = LocalizationManager.T(
                    "Elevation was canceled; continuing with standard user privileges.",
                    "관리자 권한 전환이 취소되어 일반 권한으로 계속 실행합니다.");
                break;
            default:
                ElevationNoticeMessage = LocalizationManager.T(
                    $"Failed to restart as Administrator: {relaunch.ErrorMessage}",
                    $"관리자 권한 전환을 시작하지 못했습니다: {relaunch.ErrorMessage}");
                break;
        }
    }

    private void SelectFilter(object? parameter)
    {
        if (parameter is ProcessQuickFilter filter)
            ActiveFilter = filter;
        else if (parameter is string name && Enum.TryParse<ProcessQuickFilter>(name, out var parsed))
            ActiveFilter = parsed;
    }

    private void SelectTopConsumer(object? parameter)
    {
        if (parameter is ProcessItemViewModel target)
        {
            ActiveFilter = ProcessQuickFilter.All;
            SearchQuery = string.Empty;
            SelectedProcess = target;
        }
    }

    private static string BuildRowKey(ProcessRow row) =>
        row.Identity is { } id
            ? $"{id.ProcessId}:{id.CreationTimeUtcFileTime}"
            : $"pid:{row.ProcessId}:{row.ExecutableName}";
}
