using ClearTask.App.Infrastructure;
using ClearTask.App.Services;
using ClearTask.Core;

namespace ClearTask.App.ViewModels;

public sealed class ProcessDetailViewModel : ObservableObject
{
    private ProcessItemViewModel? item;
    private ProcessDetail? detail;
    private bool isLoading;
    private bool isExecutingAction;
    private string? statusMessage;
    private string? actionStatusMessage;
    private bool actionStatusIsWarning;

    public ProcessItemViewModel? Item
    {
        get => item;
        private set => SetProperty(ref item, value);
    }

    public ProcessDetail? Detail
    {
        get => detail;
        private set => SetProperty(ref detail, value);
    }

    public bool IsLoading
    {
        get => isLoading;
        private set => SetProperty(ref isLoading, value);
    }

    public bool IsExecutingAction
    {
        get => isExecutingAction;
        private set
        {
            if (SetProperty(ref isExecutingAction, value))
                OnPropertyChanged(nameof(IsActionEnabled));
        }
    }

    public string? StatusMessage
    {
        get => statusMessage;
        private set => SetProperty(ref statusMessage, value);
    }

    public string? ActionStatusMessage
    {
        get => actionStatusMessage;
        private set => SetProperty(ref actionStatusMessage, value);
    }

    public bool ActionStatusIsWarning
    {
        get => actionStatusIsWarning;
        private set => SetProperty(ref actionStatusIsWarning, value);
    }

    public bool HasSelection => item is not null;

    public VerificationState EffectiveVerification =>
        detail?.Verification ?? item?.Verification ?? VerificationState.Unknown;

    public bool IsMismatch => EffectiveVerification == VerificationState.Mismatch;
    public bool IsAccessDenied => EffectiveVerification == VerificationState.AccessDenied;

    public string VerificationTitle => EffectiveVerification switch
    {
        VerificationState.Verified => LocalizationManager.T("Signature & path verified", "서명·경로 검증 완료"),
        VerificationState.Partial => LocalizationManager.T("Partially verified", "일부 정보만 확인됨"),
        VerificationState.Mismatch => LocalizationManager.T("Path or signature mismatch warning", "경로 또는 서명 불일치 경고"),
        VerificationState.AccessDenied => LocalizationManager.T("Restricted by Windows security", "Windows 보안 권한으로 제한됨"),
        VerificationState.Ambiguous => LocalizationManager.T("Needs review (rule conflict)", "추가 확인 필요 (규칙 충돌)"),
        _ => LocalizationManager.T("Not in Process DB (Needs Review)", "DB 미등록 프로세스 (확인 필요)")
    };

    public string VerificationGuidance => EffectiveVerification switch
    {
        VerificationState.Verified => LocalizationManager.T(
            "Install location and offline digital signature match ClearTask's verified rule.",
            "실행 위치와 디지털 서명이 ClearTask 기준과 일치합니다."),
        VerificationState.Partial => LocalizationManager.T(
            "Only partial evidence (or a draft rule) matched, so informational guidance is shown.",
            "일부 조건만 확인(또는 초안 규칙)되어 참고 설명만 표시합니다."),
        VerificationState.Mismatch => LocalizationManager.T(
            "Matches a known executable name, but its path, signature, or parent process differs.",
            "정상 프로그램과 이름이 같지만 경로·서명·부모 중 일치하지 않는 항목이 있습니다."),
        VerificationState.AccessDenied => LocalizationManager.T(
            "Standard user privileges cannot read protected path or signature details. Restart as Administrator if needed.",
            "일반 사용자 권한에서는 세부 경로·서명을 읽을 수 없습니다. 필요 시 관리자 권한으로 전환해 확인하세요."),
        VerificationState.Ambiguous => LocalizationManager.T(
            "Multiple rules matched; automatic classification is paused for safety.",
            "여러 규칙이 겹쳐 자동 판별을 보류했습니다."),
        _ => LocalizationManager.T(
            "This process is not registered in ClearTask's offline DB. Check its publisher and install folder before closing.",
            "ClearTask DB에 등록되지 않았습니다. 제작사와 실행 폴더를 직접 확인해 주세요.")
    };

    public string SignatureDisplay => detail is null
        ? "-"
        : ProcessRules.SignatureSummary(detail.Signature, LocalizationManager.CurrentLanguage);

    public string SignerDisplay =>
        !string.IsNullOrWhiteSpace(detail?.SignerCommonName)
            ? detail.SignerCommonName
            : !string.IsNullOrWhiteSpace(item?.Publisher)
                ? item.Publisher
                : LocalizationManager.T("Unavailable", "확인 불가");

    public string DisplayPathText =>
        !string.IsNullOrWhiteSpace(detail?.DisplayPath)
            ? detail.DisplayPath
            : IsAccessDenied
                ? LocalizationManager.T("Hidden due to privilege restrictions", "권한 제한으로 경로 비공개")
                : LocalizationManager.T("Unavailable", "확인 불가");

    public string ParentSummary => detail is null
        ? "-"
        : detail.Parent switch
        {
            ParentState.Present => LocalizationManager.T(
                $"Running (Parent PID {detail.ParentProcessId})",
                $"실행 중 (부모 PID {detail.ParentProcessId})"),
            ParentState.Exited => LocalizationManager.T(
                $"Exited (Previous Parent PID {detail.ParentProcessId})",
                $"종료됨 (이전 부모 PID {detail.ParentProcessId})"),
            ParentState.Reused => LocalizationManager.T(
                "Parent PID reuse detected (excluded from validation)",
                "부모 PID 재사용 감지됨 (검증 제외)"),
            _ => LocalizationManager.T("Unavailable", "확인 불가")
        };

    public IReadOnlyList<string> HostedServices => detail?.HostedServices ?? [];
    public bool HasHostedServices => detail?.HostedServices is { Count: > 0 };

    public bool IsGroupSelection => item?.IsGroupRow == true;
    public IReadOnlyList<string> GroupMemberSummaries =>
        item is { IsGroupRow: true }
            ? item.GroupMembers
                .OrderByDescending(m => m.PrivateWorkingSetBytes ?? 0L)
                .Select(m => $"{m.ExecutableName} (PID {m.ProcessId}) · {ProcessItemViewModel.FormatBytes(m.PrivateWorkingSetBytes)} · CPU {(m.CpuPercent is { } c ? $"{c:0.0}%" : "-")} · I/O {ProcessItemViewModel.FormatTransferRate(m.DiskBytesPerSecond)}")
                .ToArray()
            : [];

    public IReadOnlyList<string> MismatchReasons => detail?.MismatchReasons ?? [];
    public bool HasMismatchReasons => detail?.MismatchReasons is { Count: > 0 };

    public string ImpactText =>
        !string.IsNullOrWhiteSpace(item?.Impact)
            ? item.Impact
            : LocalizationManager.T(
                "No impact note is registered. Save any open work before closing.",
                "등록된 영향 안내가 없습니다. 작업 중인 파일이 있다면 종료 전에 먼저 저장하세요.");

    public string RiskChipsText
    {
        get
        {
            if (detail is null)
                return string.Empty;

            List<string> chips = [];
            if (detail.IsCritical == true)
                chips.Add(LocalizationManager.T("Windows Critical Process", "Windows 핵심(Critical)"));
            if (detail.DataLossRisk == true)
                chips.Add(LocalizationManager.T("May lose unsaved work", "저장 안 한 작업 유실 가능"));
            if (detail.AutoRestart == true)
                chips.Add(LocalizationManager.T("Auto-restarts if closed", "종료 시 자동 재실행됨"));
            return string.Join(" · ", chips);
        }
    }

    public string ActionButtonLabel
    {
        get
        {
            if (item is null)
                return LocalizationManager.T("Action Unavailable", "작업 제어 불가");
            if (isExecutingAction)
                return LocalizationManager.T("Verifying & executing...", "안전 검증 및 실행 중...");
            if (item.IsGroupRow)
                return LocalizationManager.T("Expand group to control", "개별 펼치기 후 제어 가능");
            if (item.Level == SafetyLevel.Forbidden || detail?.IsCritical == true || item.RecommendedAction == RecommendedAction.None)
                return LocalizationManager.T("Locked for Safety", "종료 잠금됨");
            if (!item.CanClose)
                return LocalizationManager.T("Disabled (Read-only / Unverified)", "제어 비활성 (읽기 전용/미검증)");
            return item.RecommendedAction == RecommendedAction.Restart
                ? LocalizationManager.T("Restart Explorer", "탐색기 재시작")
                : LocalizationManager.T("Close Safely", "안전하게 닫기");
        }
    }

    public bool IsActionEnabled => !isExecutingAction && item is { CanClose: true, IsGroupRow: false, Identity: not null };
    public bool IsRestartAction => IsActionEnabled && item?.RecommendedAction == RecommendedAction.Restart;
    public bool IsCloseAction => IsActionEnabled && item?.RecommendedAction == RecommendedAction.Close;

    public void BeginLoading(ProcessItemViewModel? selected)
    {
        Item = selected;
        Detail = null;
        StatusMessage = null;
        ActionStatusMessage = null;
        ActionStatusIsWarning = false;
        IsLoading = selected?.Identity is not null;
        NotifyAllComputed();
    }

    public void SetActionProgress(bool executing, string? message = null, bool isWarning = false)
    {
        IsExecutingAction = executing;
        ActionStatusMessage = message;
        ActionStatusIsWarning = isWarning;
        OnPropertyChanged(nameof(ActionButtonLabel));
        OnPropertyChanged(nameof(IsActionEnabled));
        OnPropertyChanged(nameof(IsRestartAction));
        OnPropertyChanged(nameof(IsCloseAction));
    }

    public void ApplyDetail(ProcessDetail? loaded, string? fallbackMessage = null)
    {
        Detail = loaded;
        IsLoading = false;
        StatusMessage = fallbackMessage;
        NotifyAllComputed();
    }

    public void RefreshFromItem() => NotifyAllComputed();

    private void NotifyAllComputed()
    {
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(EffectiveVerification));
        OnPropertyChanged(nameof(IsMismatch));
        OnPropertyChanged(nameof(IsAccessDenied));
        OnPropertyChanged(nameof(VerificationTitle));
        OnPropertyChanged(nameof(VerificationGuidance));
        OnPropertyChanged(nameof(SignatureDisplay));
        OnPropertyChanged(nameof(SignerDisplay));
        OnPropertyChanged(nameof(DisplayPathText));
        OnPropertyChanged(nameof(ParentSummary));
        OnPropertyChanged(nameof(HostedServices));
        OnPropertyChanged(nameof(HasHostedServices));
        OnPropertyChanged(nameof(IsGroupSelection));
        OnPropertyChanged(nameof(GroupMemberSummaries));
        OnPropertyChanged(nameof(MismatchReasons));
        OnPropertyChanged(nameof(HasMismatchReasons));
        OnPropertyChanged(nameof(ImpactText));
        OnPropertyChanged(nameof(RiskChipsText));
        OnPropertyChanged(nameof(ActionButtonLabel));
        OnPropertyChanged(nameof(IsActionEnabled));
        OnPropertyChanged(nameof(IsRestartAction));
        OnPropertyChanged(nameof(IsCloseAction));
    }
}
