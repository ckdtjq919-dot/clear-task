using System.Runtime.CompilerServices;
using ClearTask.Core;

namespace ClearTask.App.Services;

/// <summary>
/// Bilingual (English / Korean) mock preview feed and controller (--mock mode) demonstrating all 4 safety levels,
/// svchost hosted services, Korean banking modules, AccessDenied, Mismatch, and 2-step close flow.
/// </summary>
public sealed class MockProcessFeed : IProcessFeed, IProcessDetailProvider, IProcessController
{
    private static readonly long BaseTicks = new DateTime(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc).ToFileTimeUtc();

    private readonly Func<string> languageProvider;
    private readonly ProcessIdentity chromeId = new(4120, BaseTicks + 10);
    private readonly ProcessIdentity chromeGpuId = new(4188, BaseTicks + 11);
    private readonly ProcessIdentity chromeTabId = new(4312, BaseTicks + 12);
    private readonly ProcessIdentity defenderId = new(2184, BaseTicks + 2);
    private readonly ProcessIdentity wuauservId = new(1560, BaseTicks + 3);
    private readonly ProcessIdentity kakaotalkId = new(6840, BaseTicks + 25);
    private readonly ProcessIdentity touchEnId = new(7312, BaseTicks + 30);
    private readonly ProcessIdentity explorerId = new(3012, BaseTicks + 5);
    private readonly ProcessIdentity csrssId = new(612, BaseTicks + 1);
    private readonly ProcessIdentity unknownId = new(9420, BaseTicks + 40);
    private readonly ProcessIdentity mismatchId = new(11408, BaseTicks + 55);

    public MockProcessFeed(Func<string>? languageProvider = null)
    {
        this.languageProvider = languageProvider ?? (() => LocalizationManager.CurrentLanguage);
    }

    private string Lang => LocalizationManager.Normalize(languageProvider());
    private string T(string en, string ko) => ProcessRules.Text(Lang, ko, en);

    private List<ProcessRow> BuildRows() =>
    [
        new(chromeId, 4120, "chrome.exe", T("Google Chrome", "Google Chrome 브라우저"), "Google LLC", "browser", "app.chrome",
            ["browser", "web"], 4.2, 920L * 1024 * 1024, VerificationState.Verified,
            ProcessRules.SignatureSummary(SignatureState.ValidOfflineRevocationUnchecked, Lang), SafetyLevel.Caution,
            T("Web browser. Memory usage grows with open tabs and extensions.", "웹 브라우저입니다. 탭과 확장 프로그램을 많이 열수록 메모리를 많이 씁니다."),
            T("Open Chrome windows and unsaved web form inputs may be closed.", "열려 있는 Chrome 창과 작성 중이던 웹 페이지 입력 내용이 닫힐 수 있습니다."),
            RecommendedAction.Close, true, 1_850_000L),

        new(chromeGpuId, 4188, "chrome.exe", T("Google Chrome", "Google Chrome 브라우저"), "Google LLC", "browser", "app.chrome",
            ["browser", "web"], 2.6, 510L * 1024 * 1024, VerificationState.Verified,
            ProcessRules.SignatureSummary(SignatureState.ValidOfflineRevocationUnchecked, Lang), SafetyLevel.Caution,
            T("Web browser. Memory usage grows with open tabs and extensions.", "웹 브라우저입니다. 탭과 확장 프로그램을 많이 열수록 메모리를 많이 씁니다."),
            T("Open Chrome windows and unsaved web form inputs may be closed.", "열려 있는 Chrome 창과 작성 중이던 웹 페이지 입력 내용이 닫힐 수 있습니다."),
            RecommendedAction.Close, true, 420_000L),

        new(chromeTabId, 4312, "chrome.exe", T("Google Chrome", "Google Chrome 브라우저"), "Google LLC", "browser", "app.chrome",
            ["browser", "web"], 1.9, 430L * 1024 * 1024, VerificationState.Verified,
            ProcessRules.SignatureSummary(SignatureState.ValidOfflineRevocationUnchecked, Lang), SafetyLevel.Caution,
            T("Web browser. Memory usage grows with open tabs and extensions.", "웹 브라우저입니다. 탭과 확장 프로그램을 많이 열수록 메모리를 많이 씁니다."),
            T("Open Chrome windows and unsaved web form inputs may be closed.", "열려 있는 Chrome 창과 작성 중이던 웹 페이지 입력 내용이 닫힐 수 있습니다."),
            RecommendedAction.Close, true, 120_000L),

        new(defenderId, 2184, "MsMpEng.exe", T("Microsoft Defender Antivirus", "Microsoft Defender 실시간 백신"), "Microsoft Corporation", "windows-security", "windows.defender",
            ["windows", "security", "antivirus"], 11.2, 342L * 1024 * 1024, VerificationState.AccessDenied,
            T("Restricted access", "접근 권한 제한"), SafetyLevel.Forbidden,
            T("Built-in Windows antivirus scanning and blocking malware in real time.", "Windows 기본 백신으로 바이러스와 악성코드를 실시간 검사하고 차단합니다."),
            T("Protected by Windows security (PPL) and cannot be terminated externally.", "Windows 보안 보호(PPL)가 걸려 있어 외부에서 종료할 수 없습니다."),
            RecommendedAction.None, false, null),

        new(wuauservId, 1560, "svchost.exe", T("Windows Update", "Windows 업데이트"), "Microsoft Corporation", "windows-service", "windows.update",
            ["windows", "service", "update"], 3.1, 148L * 1024 * 1024, VerificationState.Verified,
            T("Signature, path & service verified", "서명·경로·서비스 검증 완료"), SafetyLevel.Discouraged,
            T("Checks, downloads, and installs Windows security patches and updates.", "Windows 보안 패치와 기능 업데이트를 확인하고 다운로드·설치합니다."),
            T("An active Windows Update download or installation may be interrupted.", "진행 중인 Windows 업데이트 다운로드나 설치가 중단될 수 있습니다."),
            RecommendedAction.None, false, 14_200_000L),

        new(kakaotalkId, 6840, "KakaoTalk.exe", T("KakaoTalk", "카카오톡"), "Kakao Corp.", "communication", "app.kakaotalk",
            ["messenger", "korea", "tray"], 0.8, 215L * 1024 * 1024, VerificationState.Verified,
            T("Signature & path verified", "서명·경로 검증 완료"), SafetyLevel.Safe,
            T("Desktop messenger app that stays in the system tray to receive messages.", "PC용 카카오톡 메신저입니다. 창을 닫아도 트레이에 상주하며 메시지를 수신합니다."),
            T("Closes KakaoTalk and pauses PC notifications. Active file transfers will stop.", "카카오톡이 종료되어 PC 알림을 받지 않게 됩니다. 전송 중인 파일이 있다면 중단됩니다."),
            RecommendedAction.Close, true, 0L),

        new(touchEnId, 7312, "TouchEn_nxKey.exe", T("TouchEn nxKey (Keyboard Security)", "TouchEn nxKey (키보드 보안)"), "RaonSecure Co., Ltd.", "korea-banking-security", "korea.touchen-nxkey",
            ["korea", "banking", "keyboard-security"], 0.4, 48L * 1024 * 1024, VerificationState.Partial,
            T("Draft rule — informational", "초안(draft) 규칙 — 참고 설명"), SafetyLevel.Safe,
            T("Korean banking/government keyboard security agent running in the background.", "국내 은행·카드·관공서 사이트의 키보드 입력 보호를 위해 설치되는 보안 모듈입니다."),
            T("Safe to close when not actively using Korean banking or government websites.", "금융·관공서 사이트를 이용 중이 아니라면 꺼도 무방합니다."),
            RecommendedAction.Close, false, 0L),

        new(explorerId, 3012, "explorer.exe", T("Windows Explorer (Desktop & Taskbar)", "Windows 탐색기 (바탕화면·작업표시줄)"), "Microsoft Corporation", "windows-system", "windows.desktop",
            ["windows", "system", "shell"], 1.2, 162L * 1024 * 1024, VerificationState.Verified,
            T("Signature & path verified", "서명·경로 검증 완료"), SafetyLevel.Caution,
            T("Provides the Windows desktop, Start menu, taskbar, and File Explorer windows.", "바탕화면 아이콘, 시작 메뉴, 작업표시줄, 폴더 창을 보여주는 기본 화면 프로그램입니다."),
            T("Restarting briefly hides the taskbar and open folders for 2–3 seconds before reloading.", "재시작하면 작업표시줄과 열린 폴더 창이 잠시 사라졌다가 몇 초 뒤 다시 나타납니다."),
            RecommendedAction.Restart, true, 45_000L),

        new(csrssId, 612, "csrss.exe", T("Client Server Runtime Process", "Windows 클라이언트 서버 런타임"), "Microsoft Corporation", "windows-core", "windows.core",
            ["windows", "core", "critical"], 0.2, 11L * 1024 * 1024, VerificationState.Verified,
            T("Core OS process", "핵심 시스템 프로세스"), SafetyLevel.Forbidden,
            T("Essential Windows subsystem maintaining consoles, windows, and critical threads.", "Windows 화면 창, 콘솔, 핵심 스레드를 유지하는 운영체제 필수 구성 요소입니다."),
            T("Terminating immediately freezes Windows and triggers a blue screen (BSOD).", "종료하면 Windows가 즉시 멈추고 블루스크린이 발생합니다."),
            RecommendedAction.None, false, 0L),

        new(unknownId, 9420, "MyCustomHelper.exe", "MyCustomHelper.exe", null, null, null,
            [], 0.3, 29L * 1024 * 1024, VerificationState.Unknown,
            T("Not in Process DB", "정보 없음(확인 필요)"), null,
            "",
            "",
            RecommendedAction.None, false, null),

        new(mismatchId, 11408, "svchost.exe", T("svchost.exe (Path & Signature Mismatch)", "svchost.exe (경로·서명 불일치)"), null, null, null,
            ["mismatch-demo"], 4.8, 86L * 1024 * 1024, VerificationState.Mismatch,
            T("Path & signature mismatch", "경로·서명 불일치 경고"), null,
            T("Shares the system name svchost.exe, but its file path and digital signature do not match.", "정상 시스템 파일 이름(svchost.exe)과 같지만 실행 경로와 디지털 서명이 일치하지 않습니다."),
            T("May not be a legitimate Windows service host. Inspect its location carefully.", "정상 Windows 서비스 호스트가 아닐 수 있으므로 실행 위치를 먼저 확인하세요."),
            RecommendedAction.None, false, 2_400_000L)
    ];

    public async IAsyncEnumerable<ProcessSnapshot> WatchAsync(
        [EnumeratorCancellation] CancellationToken cancellation = default)
    {
        long sequence = 0;
        var rng = new Random(42);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));

        do
        {
            sequence++;
            var rows = BuildRows().Select(r =>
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

    public Task<ProcessDetail?> GetDetailAsync(ProcessIdentity identity)
    {
        ProcessDetail? detail = identity switch
        {
            var id when id == chromeId => new(chromeId, [], [], false, true, true, 3012, ParentState.Present,
                SignatureState.ValidOfflineRevocationUnchecked, false, VerificationState.Verified,
                @"C:\Program Files\Google\Chrome\Application\chrome.exe", "Google LLC"),
            var id when id == chromeGpuId => new(chromeGpuId, [], [], true, false, true, 4120, ParentState.Present,
                SignatureState.ValidOfflineRevocationUnchecked, false, VerificationState.Verified,
                @"C:\Program Files\Google\Chrome\Application\chrome.exe", "Google LLC"),
            var id when id == chromeTabId => new(chromeTabId, [], [], false, true, true, 4120, ParentState.Present,
                SignatureState.ValidOfflineRevocationUnchecked, false, VerificationState.Verified,
                @"C:\Program Files\Google\Chrome\Application\chrome.exe", "Google LLC"),
            var id when id == defenderId => new(defenderId, null, [], true, false, false, 720, ParentState.Present,
                SignatureState.Unknown, null, VerificationState.AccessDenied, null, "Microsoft Corporation"),
            var id when id == wuauservId => new(wuauservId, ["wuauserv", "UsoSvc"], [], true, false, false, 720, ParentState.Present,
                SignatureState.ValidOfflineRevocationUnchecked, false, VerificationState.Verified,
                @"C:\Windows\System32\svchost.exe", "Microsoft Windows"),
            var id when id == kakaotalkId => new(kakaotalkId, [], [], false, false, false, 3012, ParentState.Present,
                SignatureState.ValidOfflineRevocationUnchecked, false, VerificationState.Verified,
                @"C:\Program Files (x86)\Kakao\KakaoTalk\KakaoTalk.exe", "Kakao Corp."),
            var id when id == touchEnId => new(touchEnId, [], [], null, false, false, 720, ParentState.Present,
                SignatureState.ValidOfflineRevocationUnchecked, false, VerificationState.Partial,
                @"C:\Program Files (x86)\RaonSecure\TouchEn nxKey\TouchEn_nxKey.exe", "RaonSecure Co., Ltd."),
            var id when id == explorerId => new(explorerId, [], [], true, false, true, 2800, ParentState.Exited,
                SignatureState.ValidOfflineRevocationUnchecked, false, VerificationState.Verified,
                @"C:\Windows\explorer.exe", "Microsoft Windows"),
            var id when id == csrssId => new(csrssId, [], [], false, true, false, 440, ParentState.Exited,
                SignatureState.ValidOfflineRevocationUnchecked, true, VerificationState.Verified,
                @"C:\Windows\System32\csrss.exe", "Microsoft Windows"),
            var id when id == unknownId => new(unknownId, [], [], null, null, false, 3012, ParentState.Present,
                SignatureState.Unsigned, false, VerificationState.Unknown,
                @"%USERPROFILE%\Apps\MyCustomHelper\MyCustomHelper.exe", null),
            var id when id == mismatchId => new(mismatchId, [],
                [
                    T(@"Unexpected path: not under C:\Windows\System32\svchost.exe", @"실행 경로 불일치: C:\Windows\System32\svchost.exe가 아님"),
                    T("Missing Microsoft Windows digital signature", "디지털 서명 없음 (Microsoft Windows 서명 누락)"),
                    T("Unexpected parent: not launched by services.exe", "부모 프로세스 불일치: services.exe에서 실행되지 않음")
                ],
                null, null, false, 3012, ParentState.Present, SignatureState.Unsigned, false,
                VerificationState.Mismatch, @"%USERPROFILE%\Downloads\svchost.exe", null),
            _ => null
        };

        return Task.FromResult(detail);
    }

    public Task<ProcessActionResult> ExecuteAsync(ProcessActionRequest request, CancellationToken cancellation)
    {
        if (request.Action == RecommendedAction.Restart)
            return Task.FromResult(new ProcessActionResult(ProcessActionOutcome.Restarted,
                T("[Mock] Windows Explorer restarted safely.", "[Mock] Windows 탐색기를 안전하게 재시작했습니다.")));

        if (request.Identity == chromeId && !request.AllowForceTerminateAfterTimeout)
            return Task.FromResult(new ProcessActionResult(ProcessActionOutcome.StillRunningNeedsForceConfirm,
                T("[Mock] Still running. Check for save prompts before confirming force termination.",
                  "[Mock] 아직 실행 중입니다. 저장 창을 확인하고 응답이 없을 때만 강제 종료를 다시 확인하세요.")));

        if (request.AllowForceTerminateAfterTimeout)
            return Task.FromResult(new ProcessActionResult(ProcessActionOutcome.TerminatedForced,
                T("[Mock] Force terminated after second confirmation.", "[Mock] 2차 확인 후 프로세스를 강제 종료했습니다.")));

        return Task.FromResult(new ProcessActionResult(ProcessActionOutcome.ClosedGracefully,
            T("[Mock] Closed gracefully via WM_CLOSE.", "[Mock] WM_CLOSE 신호로 프로그램이 정상 종료되었습니다.")));
    }
}
