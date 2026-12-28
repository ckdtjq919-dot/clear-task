using System.Windows;
using System.Windows.Media;
using ClearTask.App.Services;
using ClearTask.Core;

namespace ClearTask.App.Views;

public enum ActionDialogMode
{
    GracefulClose,
    RestartExplorer,
    ForceTerminateAfterTimeout
}

public sealed record ActionDialogRequest(
    ActionDialogMode Mode,
    string DisplayName,
    string ExecutableName,
    uint ProcessId,
    SafetyLevel? Level,
    string SafetyBadgeText,
    string Impact,
    bool? DataLossRisk,
    bool? AutoRestart,
    string? ControllerReason = null);

public partial class ActionConfirmDialog : Window
{
    private readonly ActionDialogMode mode;

    public ActionConfirmDialog(ActionDialogRequest request)
    {
        InitializeComponent();
        mode = request.Mode;
        SourceInitialized += (_, _) => WindowChromeHelper.ApplyTitleBarTheme(this, ThemeManager.IsDark);

        ApplyTone(request.Level);
        TargetSummaryText.Text = $"{request.DisplayName} ({request.ExecutableName} · PID {request.ProcessId})";
        SafetyBadgeLabel.Text = request.SafetyBadgeText;
        ImpactBodyText.Text = string.IsNullOrWhiteSpace(request.Impact)
            ? LocalizationManager.T(
                "Save any open work before closing this application.",
                "작업 중인 파일이 있다면 종료 전에 먼저 저장하는 것이 안전합니다.")
            : request.Impact;

        List<string> flags = [];
        if (request.DataLossRisk == true)
            flags.Add(LocalizationManager.T("Unsaved data may be lost", "저장 안 한 데이터 유실 가능"));
        if (request.AutoRestart == true)
            flags.Add(LocalizationManager.T("May auto-restart after closing", "종료 후 자동 재실행될 수 있음"));
        RiskFlagsText.Text = string.Join(" · ", flags);
        RiskFlagsText.Visibility = flags.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        switch (request.Mode)
        {
            case ActionDialogMode.RestartExplorer:
                DialogTitleText.Text = LocalizationManager.T("Restart Windows Explorer?", "Windows 탐색기를 재시작할까요?");
                GuidanceNoteText.Text = LocalizationManager.T(
                    "The taskbar and desktop will briefly disappear for 2–3 seconds and reload automatically. Finish any active file copy before restarting.",
                    "작업표시줄과 바탕화면이 2~3초 사라졌다가 자동으로 다시 나타납니다. 진행 중인 파일 복사가 있다면 완료 후 실행하세요.");
                ConfirmButton.Content = LocalizationManager.T("Restart Explorer", "탐색기 재시작");
                break;

            case ActionDialogMode.ForceTerminateAfterTimeout:
                DialogTitleText.Text = LocalizationManager.T("Force terminate this process?", "정말 강제 종료할까요?");
                GuidanceNoteText.Text = LocalizationManager.T(
                    "ClearTask re-verifies the process ID and creation time right before execution so another app is never closed by mistake.",
                    "실행 직전에 프로세스 ID와 생성 시각을 다시 확인해 다른 앱이 잘못 닫히지 않도록 보호합니다.");
                if (!string.IsNullOrWhiteSpace(request.ControllerReason))
                {
                    bool windowlessOrSafe = request.Level == SafetyLevel.Safe && request.DataLossRisk == false;
                    ForceWarningTitleText.Text = windowlessOrSafe
                        ? LocalizationManager.T("Confirm closing background/tray app", "백그라운드/트레이 프로그램 강제 종료 확인")
                        : LocalizationManager.T("Did not respond to graceful close", "정상 종료 요청에 응답하지 않았습니다");
                    ForceWarningBodyText.Text = request.ControllerReason;
                }
                else
                {
                    ForceWarningTitleText.Text = LocalizationManager.T("Did not respond to graceful close", "정상 종료 요청에 응답하지 않았습니다");
                    ForceWarningBodyText.Text = LocalizationManager.T(
                        "The app may be showing a save prompt. Force terminating discards unsaved documents immediately.",
                        "저장 확인 창을 띄워 두고 기다리는 중일 수 있습니다. 강제 종료하면 저장하지 않은 문서나 작업 내용이 즉시 사라집니다.");
                }
                ForceWarningPanel.Visibility = Visibility.Visible;
                ConfirmButton.Content = LocalizationManager.T("Force Terminate", "강제 종료 실행");
                ConfirmButton.IsEnabled = false;
                break;

            default:
                DialogTitleText.Text = LocalizationManager.T("Close this app safely?", "이 프로그램을 안전하게 닫을까요?");
                GuidanceNoteText.Text = LocalizationManager.T(
                    "Sends a graceful close signal (WM_CLOSE) first so the app can prompt you to save open work.",
                    "먼저 정상 종료(WM_CLOSE) 신호를 보내 앱이 스스로 저장을 확인하고 닫힐 기회를 줍니다.");
                ConfirmButton.Content = LocalizationManager.T("Close Safely", "안전하게 닫기");
                break;
        }
    }

    private void ApplyTone(SafetyLevel? level)
    {
        string prefix = level switch
        {
            SafetyLevel.Safe => "Safe",
            SafetyLevel.Caution => "Caution",
            SafetyLevel.Discouraged => "Discouraged",
            SafetyLevel.Forbidden => "Forbidden",
            _ => "Unknown"
        };

        if (TryFindResource(prefix + "BgBrush") is Brush bg)
            ImpactCardBorder.Background = bg;
        if (TryFindResource(prefix + "BorderBrush") is Brush border)
            ImpactCardBorder.BorderBrush = border;
        if (TryFindResource(prefix + "FgBrush") is Brush fg)
            SafetyBadgeLabel.Foreground = fg;
    }

    private void OnForceAcknowledgeChanged(object sender, RoutedEventArgs e)
    {
        if (mode == ActionDialogMode.ForceTerminateAfterTimeout)
            ConfirmButton.IsEnabled = ForceAcknowledgeCheckBox.IsChecked == true;
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
