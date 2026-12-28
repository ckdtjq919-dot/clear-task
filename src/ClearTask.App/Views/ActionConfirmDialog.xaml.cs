using System.Windows;
using System.Windows.Media;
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
        SourceInitialized += (_, _) => Services.WindowChromeHelper.ApplyTitleBarTheme(this, Services.ThemeManager.IsDark);

        ApplyTone(request.Level);
        TargetSummaryText.Text = $"{request.DisplayName} ({request.ExecutableName} · PID {request.ProcessId})";
        SafetyBadgeLabel.Text = request.SafetyBadgeText;
        ImpactBodyText.Text = string.IsNullOrWhiteSpace(request.Impact)
            ? "작업 중인 파일이 있다면 종료 전에 먼저 저장하는 것이 안전합니다."
            : request.Impact;

        List<string> flags = [];
        if (request.DataLossRisk == true)
            flags.Add("저장 안 한 데이터 유실 가능");
        if (request.AutoRestart == true)
            flags.Add("종료 후 자동 재실행될 수 있음");
        RiskFlagsText.Text = string.Join(" · ", flags);
        RiskFlagsText.Visibility = flags.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        switch (request.Mode)
        {
            case ActionDialogMode.RestartExplorer:
                DialogTitleText.Text = "Windows 탐색기를 재시작할까요?";
                GuidanceNoteText.Text = "작업표시줄과 바탕화면이 2~3초 사라졌다가 자동으로 다시 나타납니다. 진행 중인 파일 복사가 있다면 완료 후 실행하세요.";
                ConfirmButton.Content = "탐색기 재시작";
                break;

            case ActionDialogMode.ForceTerminateAfterTimeout:
                DialogTitleText.Text = "정말 강제 종료할까요?";
                GuidanceNoteText.Text = "실행 직전에 프로세스 ID와 생성 시각을 다시 확인해 다른 앱이 잘못 닫히지 않도록 보호합니다.";
                if (!string.IsNullOrWhiteSpace(request.ControllerReason))
                {
                    bool windowlessOrSafe = request.Level == SafetyLevel.Safe && request.DataLossRisk == false;
                    ForceWarningTitleText.Text = windowlessOrSafe
                        ? "백그라운드/트레이 프로그램 강제 종료 확인"
                        : "정상 종료 요청에 응답하지 않았습니다";
                    ForceWarningBodyText.Text = request.ControllerReason;
                }
                ForceWarningPanel.Visibility = Visibility.Visible;
                ConfirmButton.Content = "강제 종료 실행";
                ConfirmButton.IsEnabled = false;
                break;

            default:
                DialogTitleText.Text = "이 프로그램을 안전하게 닫을까요?";
                GuidanceNoteText.Text = "먼저 정상 종료(WM_CLOSE) 신호를 보내 앱이 스스로 저장을 확인하고 닫힐 기회를 줍니다.";
                ConfirmButton.Content = "안전하게 닫기";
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
