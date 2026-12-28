using System.Runtime.CompilerServices;
using ClearTask.Core;

namespace ClearTask.App.Services;

/// <summary>
/// Mock preview feed and controller (--mock mode) demonstrating all 4 safety levels,
/// svchost hosted services, Korean banking modules, AccessDenied, Mismatch, and 2-step close flow.
/// </summary>
public sealed class MockProcessFeed : IProcessFeed, IProcessDetailProvider, IProcessController
{
    private static readonly long BaseTicks = new DateTime(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc).ToFileTimeUtc();

    private readonly ProcessIdentity chromeId;
    private readonly Dictionary<ProcessIdentity, ProcessDetail> details;
    private readonly List<ProcessRow> seedRows;

    public MockProcessFeed()
    {
        chromeId = new ProcessIdentity(4120, BaseTicks + 10);
        var chromeGpuId = new ProcessIdentity(4188, BaseTicks + 11);
        var chromeTabId = new ProcessIdentity(4312, BaseTicks + 12);
        var defenderId = new ProcessIdentity(2184, BaseTicks + 2);
        var wuauservId = new ProcessIdentity(1560, BaseTicks + 3);
        var kakaotalkId = new ProcessIdentity(6840, BaseTicks + 25);
        var touchEnId = new ProcessIdentity(7312, BaseTicks + 30);
        var explorerId = new ProcessIdentity(3012, BaseTicks + 5);
        var csrssId = new ProcessIdentity(612, BaseTicks + 1);
        var unknownId = new ProcessIdentity(9420, BaseTicks + 40);
        var mismatchId = new ProcessIdentity(11408, BaseTicks + 55);

        seedRows =
        [
            new(chromeId, 4120, "chrome.exe", "Google Chrome 브라우저", "Google LLC", "browser", "app.chrome",
                ["browser", "web"], 4.2, 920L * 1024 * 1024, VerificationState.Verified,
                "서명 유효(오프라인/폐기 미확인)", SafetyLevel.Caution,
                "웹 브라우저입니다. 탭과 확장 프로그램을 많이 열수록 메모리를 많이 씁니다.",
                "열려 있는 Chrome 창과 작성 중이던 웹 페이지 입력 내용이 닫힐 수 있습니다.",
                RecommendedAction.Close, true, 1_850_000L),

            new(chromeGpuId, 4188, "chrome.exe", "Google Chrome 브라우저", "Google LLC", "browser", "app.chrome",
                ["browser", "web"], 2.6, 510L * 1024 * 1024, VerificationState.Verified,
                "서명 유효(오프라인/폐기 미확인)", SafetyLevel.Caution,
                "웹 브라우저입니다. 탭과 확장 프로그램을 많이 열수록 메모리를 많이 씁니다.",
                "열려 있는 Chrome 창과 작성 중이던 웹 페이지 입력 내용이 닫힐 수 있습니다.",
                RecommendedAction.Close, true, 420_000L),

            new(chromeTabId, 4312, "chrome.exe", "Google Chrome 브라우저", "Google LLC", "browser", "app.chrome",
                ["browser", "web"], 1.9, 430L * 1024 * 1024, VerificationState.Verified,
                "서명 유효(오프라인/폐기 미확인)", SafetyLevel.Caution,
                "웹 브라우저입니다. 탭과 확장 프로그램을 많이 열수록 메모리를 많이 씁니다.",
                "열려 있는 Chrome 창과 작성 중이던 웹 페이지 입력 내용이 닫힐 수 있습니다.",
                RecommendedAction.Close, true, 120_000L),

            new(defenderId, 2184, "MsMpEng.exe", "Microsoft Defender 실시간 백신", "Microsoft Corporation", "windows-security", "windows.defender",
                ["windows", "security", "antivirus"], 11.2, 342L * 1024 * 1024, VerificationState.AccessDenied,
                "접근 권한 제한", SafetyLevel.Forbidden,
                "Windows 기본 백신으로 바이러스와 악성코드를 실시간 검사하고 차단합니다.",
                "Windows 보안 보호(PPL)가 걸려 있어 외부에서 종료할 수 없습니다.",
                RecommendedAction.None, false, null),

            new(wuauservId, 1560, "svchost.exe", "Windows 업데이트", "Microsoft Corporation", "windows-service", "windows.update",
                ["windows", "service", "update"], 3.1, 148L * 1024 * 1024, VerificationState.Verified,
                "서명·경로·서비스 검증 완료", SafetyLevel.Discouraged,
                "Windows 보안 패치와 기능 업데이트를 확인하고 다운로드·설치합니다.",
                "진행 중인 Windows 업데이트 다운로드나 설치가 중단될 수 있습니다.",
                RecommendedAction.None, false, 14_200_000L),

            new(kakaotalkId, 6840, "KakaoTalk.exe", "카카오톡", "Kakao Corp.", "communication", "app.kakaotalk",
                ["messenger", "korea", "tray"], 0.8, 215L * 1024 * 1024, VerificationState.Verified,
                "서명·경로 검증 완료", SafetyLevel.Safe,
                "PC용 카카오톡 메신저입니다. 창을 닫아도 트레이에 상주하며 메시지를 수신합니다.",
                "카카오톡이 종료되어 PC 알림을 받지 않게 됩니다. 전송 중인 파일이 있다면 중단됩니다.",
                RecommendedAction.Close, true, 0L),

            new(touchEnId, 7312, "TouchEn_nxKey.exe", "TouchEn nxKey (키보드 보안)", "RaonSecure Co., Ltd.", "korea-banking-security", "korea.touchen-nxkey",
                ["korea", "banking", "keyboard-security"], 0.4, 48L * 1024 * 1024, VerificationState.Partial,
                "초안(draft) 규칙 — 참고 설명", SafetyLevel.Safe,
                "국내 은행·카드·관공서 사이트의 키보드 입력 보호를 위해 설치되는 보안 모듈입니다.",
                "금융·관공서 사이트를 이용 중이 아니라면 꺼도 무방합니다.",
                RecommendedAction.Close, false, 0L),

            new(explorerId, 3012, "explorer.exe", "Windows 탐색기 (바탕화면·작업표시줄)", "Microsoft Corporation", "windows-system", "windows.desktop",
                ["windows", "system", "shell"], 1.2, 162L * 1024 * 1024, VerificationState.Verified,
                "서명·경로 검증 완료", SafetyLevel.Caution,
                "바탕화면 아이콘, 시작 메뉴, 작업표시줄, 폴더 창을 보여주는 기본 화면 프로그램입니다.",
                "재시작하면 작업표시줄과 열린 폴더 창이 잠시 사라졌다가 몇 초 뒤 다시 나타납니다.",
                RecommendedAction.Restart, true, 45_000L),

            new(csrssId, 612, "csrss.exe", "Windows 클라이언트 서버 런타임", "Microsoft Corporation", "windows-core", "windows.core",
                ["windows", "core", "critical"], 0.2, 11L * 1024 * 1024, VerificationState.Verified,
                "핵심 시스템 프로세스", SafetyLevel.Forbidden,
                "Windows 화면 창, 콘솔, 핵심 스레드를 유지하는 운영체제 필수 구성 요소입니다.",
                "종료하면 Windows가 즉시 멈추고 블루스크린이 발생합니다.",
                RecommendedAction.None, false, 0L),

            new(unknownId, 9420, "MyCustomHelper.exe", "MyCustomHelper.exe", null, null, null,
                [], 0.3, 29L * 1024 * 1024, VerificationState.Unknown,
                "정보 없음(확인 필요)", null,
                "",
                "",
                RecommendedAction.None, false, null),

            new(mismatchId, 11408, "svchost.exe", "svchost.exe (경로·서명 불일치)", null, null, null,
                ["mismatch-demo"], 4.8, 86L * 1024 * 1024, VerificationState.Mismatch,
                "경로·서명 불일치 경고", null,
                "정상 시스템 파일 이름(svchost.exe)과 같지만 실행 경로와 디지털 서명이 일치하지 않습니다.",
                "정상 Windows 서비스 호스트가 아닐 수 있으므로 실행 위치를 먼저 확인하세요.",
                RecommendedAction.None, false, 2_400_000L)
        ];

        details = new()
        {
            [chromeId] = new ProcessDetail(
                Identity: chromeId,
                Verification: VerificationState.Verified,
                HostedServices: [],
                MismatchReasons: [],
                AutoRestart: false,
                DataLossRisk: true,
                RequiresConfirmation: true,
                ParentProcessId: 3012,
                Parent: ParentState.Present,
                Signature: SignatureState.ValidOfflineRevocationUnchecked,
                SignerCommonName: "Google LLC",
                DisplayPath: @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                IsCritical: false),

            [chromeGpuId] = new ProcessDetail(
                Identity: chromeGpuId,
                Verification: VerificationState.Verified,
                HostedServices: [],
                MismatchReasons: [],
                AutoRestart: true,
                DataLossRisk: false,
                RequiresConfirmation: true,
                ParentProcessId: 4120,
                Parent: ParentState.Present,
                Signature: SignatureState.ValidOfflineRevocationUnchecked,
                SignerCommonName: "Google LLC",
                DisplayPath: @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                IsCritical: false),

            [chromeTabId] = new ProcessDetail(
                Identity: chromeTabId,
                Verification: VerificationState.Verified,
                HostedServices: [],
                MismatchReasons: [],
                AutoRestart: false,
                DataLossRisk: true,
                RequiresConfirmation: true,
                ParentProcessId: 4120,
                Parent: ParentState.Present,
                Signature: SignatureState.ValidOfflineRevocationUnchecked,
                SignerCommonName: "Google LLC",
                DisplayPath: @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                IsCritical: false),

            [defenderId] = new ProcessDetail(
                Identity: defenderId,
                Verification: VerificationState.AccessDenied,
                HostedServices: null,
                MismatchReasons: [],
                AutoRestart: true,
                DataLossRisk: false,
                RequiresConfirmation: false,
                ParentProcessId: 720,
                Parent: ParentState.Present,
                Signature: SignatureState.Unknown,
                SignerCommonName: "Microsoft Corporation",
                DisplayPath: null,
                IsCritical: null),

            [wuauservId] = new ProcessDetail(
                Identity: wuauservId,
                Verification: VerificationState.Verified,
                HostedServices: ["wuauserv", "UsoSvc"],
                MismatchReasons: [],
                AutoRestart: true,
                DataLossRisk: false,
                RequiresConfirmation: false,
                ParentProcessId: 720,
                Parent: ParentState.Present,
                Signature: SignatureState.ValidOfflineRevocationUnchecked,
                SignerCommonName: "Microsoft Windows",
                DisplayPath: @"C:\Windows\System32\svchost.exe",
                IsCritical: false),

            [kakaotalkId] = new ProcessDetail(
                Identity: kakaotalkId,
                Verification: VerificationState.Verified,
                HostedServices: [],
                MismatchReasons: [],
                AutoRestart: false,
                DataLossRisk: false,
                RequiresConfirmation: false,
                ParentProcessId: 3012,
                Parent: ParentState.Present,
                Signature: SignatureState.ValidOfflineRevocationUnchecked,
                SignerCommonName: "Kakao Corp.",
                DisplayPath: @"C:\Program Files (x86)\Kakao\KakaoTalk\KakaoTalk.exe",
                IsCritical: false),

            [touchEnId] = new ProcessDetail(
                Identity: touchEnId,
                Verification: VerificationState.Partial,
                HostedServices: [],
                MismatchReasons: [],
                AutoRestart: null,
                DataLossRisk: false,
                RequiresConfirmation: false,
                ParentProcessId: 720,
                Parent: ParentState.Present,
                Signature: SignatureState.ValidOfflineRevocationUnchecked,
                SignerCommonName: "RaonSecure Co., Ltd.",
                DisplayPath: @"C:\Program Files (x86)\RaonSecure\TouchEn nxKey\TouchEn_nxKey.exe",
                IsCritical: false),

            [explorerId] = new ProcessDetail(
                Identity: explorerId,
                Verification: VerificationState.Verified,
                HostedServices: [],
                MismatchReasons: [],
                AutoRestart: true,
                DataLossRisk: false,
                RequiresConfirmation: true,
                ParentProcessId: 2800,
                Parent: ParentState.Exited,
                Signature: SignatureState.ValidOfflineRevocationUnchecked,
                SignerCommonName: "Microsoft Windows",
                DisplayPath: @"C:\Windows\explorer.exe",
                IsCritical: false),

            [csrssId] = new ProcessDetail(
                Identity: csrssId,
                Verification: VerificationState.Verified,
                HostedServices: [],
                MismatchReasons: [],
                AutoRestart: false,
                DataLossRisk: true,
                RequiresConfirmation: false,
                ParentProcessId: 440,
                Parent: ParentState.Exited,
                Signature: SignatureState.ValidOfflineRevocationUnchecked,
                SignerCommonName: "Microsoft Windows",
                DisplayPath: @"C:\Windows\System32\csrss.exe",
                IsCritical: true),

            [unknownId] = new ProcessDetail(
                Identity: unknownId,
                Verification: VerificationState.Unknown,
                HostedServices: [],
                MismatchReasons: [],
                AutoRestart: null,
                DataLossRisk: null,
                RequiresConfirmation: false,
                ParentProcessId: 3012,
                Parent: ParentState.Present,
                Signature: SignatureState.Unsigned,
                SignerCommonName: null,
                DisplayPath: @"%USERPROFILE%\Apps\MyCustomHelper\MyCustomHelper.exe",
                IsCritical: false),

            [mismatchId] = new ProcessDetail(
                Identity: mismatchId,
                Verification: VerificationState.Mismatch,
                HostedServices: [],
                MismatchReasons:
                [
                    "실행 경로 불일치: C:\\Windows\\System32\\svchost.exe가 아님",
                    "디지털 서명 없음 (Microsoft Windows 서명 누락)",
                    "부모 프로세스 불일치: services.exe에서 실행되지 않음"
                ],
                AutoRestart: null,
                DataLossRisk: null,
                RequiresConfirmation: false,
                ParentProcessId: 3012,
                Parent: ParentState.Present,
                Signature: SignatureState.Unsigned,
                SignerCommonName: null,
                DisplayPath: @"%USERPROFILE%\Downloads\svchost.exe",
                IsCritical: false)
        };
    }

    public async IAsyncEnumerable<ProcessSnapshot> WatchAsync(
        [EnumeratorCancellation] CancellationToken cancellation = default)
    {
        long sequence = 0;
        var rng = new Random(42);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));

        do
        {
            sequence++;
            var rows = seedRows.Select(r =>
            {
                double jitter = (rng.NextDouble() - 0.5) * 1.4;
                double? nextCpu = r.CpuPercent is { } c ? Math.Round(Math.Clamp(c + jitter, 0.0, 100.0), 1) : null;
                return r with { CpuPercent = nextCpu };
            }).ToList();

            double totalCpu = Math.Round(Math.Clamp(rows.Sum(r => r.CpuPercent ?? 0d), 0, 100), 1);
            var summary = new SystemSummary(totalCpu, 16L * 1024 * 1024 * 1024, 9_850L * 1024 * 1024, false);
            yield return new ProcessSnapshot(sequence, DateTimeOffset.UtcNow, summary, rows);
        }
        while (await timer.WaitForNextTickAsync(cancellation).ConfigureAwait(false));
    }

    public Task<ProcessDetail?> GetDetailAsync(ProcessIdentity identity) =>
        Task.FromResult(details.TryGetValue(identity, out var detail) ? detail : null);

    public Task<ProcessActionResult> ExecuteAsync(ProcessActionRequest request, CancellationToken cancellation)
    {
        if (request.Action == RecommendedAction.Restart)
            return Task.FromResult(new ProcessActionResult(ProcessActionOutcome.Restarted, "[Mock] Windows 탐색기를 안전하게 재시작했습니다."));

        if (request.Identity == chromeId && !request.AllowForceTerminateAfterTimeout)
            return Task.FromResult(new ProcessActionResult(ProcessActionOutcome.StillRunningNeedsForceConfirm,
                "[Mock] 아직 실행 중입니다. 저장 창을 확인하고 응답이 없을 때만 강제 종료를 다시 확인하세요."));

        if (request.AllowForceTerminateAfterTimeout)
            return Task.FromResult(new ProcessActionResult(ProcessActionOutcome.TerminatedForced, "[Mock] 2차 확인 후 프로세스를 강제 종료했습니다."));

        return Task.FromResult(new ProcessActionResult(ProcessActionOutcome.ClosedGracefully, "[Mock] WM_CLOSE 신호로 프로그램이 정상 종료되었습니다."));
    }
}
