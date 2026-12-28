# ClearTask — Codex 첫 번째 핸드오프 제안서

Phase 0 · 기술 스택 및 아키텍처 설계 · 기술 스택 확정 · 조건부 승인 피드백 반영

[협업 가이드](../AGENTS.md) 6번, [프로젝트 목표](../README.md), [리스크 및 대응 전략](POTENTIAL_ISSUES.md)을 기준으로 작성했다. C# + .NET 10 LTS + WPF + Win32 API를 확정하고 Phase 1-A는 읽기 전용으로 진행한다.

> **협업 가이드 변경 반영** — 최초 제안에서는 Codex가 WPF 화면까지 담당했다. 최신 가이드에 따라 Antigravity가 화면과 UX를 담당하고 Codex는 코어와 Windows 연동을 담당한다. 2절에 두 영역 사이의 데이터 전달 계약을 추가했다.

## 1. 기술 스택 추천

**C# + .NET 10 LTS + WPF + Win32 API**를 추천한다. Windows 전용 앱의 첫 목표는 프로세스 정보를 정확히 수집하고, 낮은 부하로 목록을 갱신하고, 종료 영향을 쉽게 설명하는 것이다. C#으로 시스템 연동부터 화면까지 구현하면 두 담당자가 같은 데이터 형식과 빌드 도구를 쓸 수 있다.

가이드에 예시로 제시된 .NET 8 대신 2028년 11월 14일까지 지원되는 [.NET 10 LTS](https://dotnet.microsoft.com/en-us/platform/support/policy)를 제안한다. [공식 OS 지원표](https://github.com/dotnet/core/blob/main/release-notes/10.0/supported-os.md)에 따라 Windows 11 x64를 우선 검증한다. Windows 10은 일부 Enterprise·IoT 버전과 일반 22H2를 구분한다. 일반 22H2는 별도 호환성 시험 대상으로 두며 공식 지원을 약속하지 않는다.

### 1.1 후보 비교

| 기준 | C# + WPF (1순위) | C# + WinUI 3 (2순위) | Rust + Tauri (3순위) |
|---|---|---|---|
| Win32 접근 | LibraryImport와 생성된 바인딩 | WPF와 동일 | Rust Windows 바인딩 |
| 메모리와 CPU | 행 가상화와 변경분 갱신 | 목록 가상화와 변경분 갱신 | Rust 수집기와 WebView2 하위 프로세스 합산 필요 |
| UI | XAML 스타일과 템플릿 | 현대적인 Windows 기본 컨트롤 | 웹 UI 생태계 활용 |
| 코어와 UI 분리 | C# 인터페이스와 불변 DTO | C# 인터페이스와 불변 DTO | 명령·이벤트 IPC로 분리 |
| 기여·디버깅 | 단일 SDK와 언어로 시작 가능 | Windows App SDK 배포 구성 추가 | Rust와 웹 도구 및 IPC 계약 관리 |
| 주요 검증 과제 | RAM 80MB 미만 달성 | 런타임 배포와 메모리 | 웹뷰 포함 총부하와 직렬화 비용 |

이 비교는 설계 판단이며 실측 결과는 아직 없다. [WPF](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/overview/)의 데이터 바인딩과 MVVM을 활용하면 UI 담당자가 수집기 없이 예제 데이터로 화면을 개발할 수 있다. [WinUI 3](https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/)는 기본 디자인이 강점이고, [Tauri](https://v2.tauri.app/reference/webview-versions/)는 웹 UI와 코어를 독립적으로 개발하기 좋다. 현재 범위에서는 한 프로세스 안에서 계약을 분리하는 편이 구현과 디버깅에 유리하다.

### 1.2 개발 환경과 API 후보

- .NET 10 SDK, Visual Studio 또는 VS Code, WPF/XAML, CommunityToolkit.Mvvm
- LibraryImport 또는 Microsoft.Windows.CsWin32, System.Text.Json, xUnit, GitHub Actions
- 일반 사용자 권한으로 실행하고 필요한 작업만 선택적으로 권한을 높인다. 라이선스는 MIT를 유지한다.

| 기능 | API 후보 |
|---|---|
| 프로세스 열거 | NtQuerySystemInformation, 대체 수단으로 Tool Help API |
| CPU와 메모리 | GetProcessTimes, PDH, GetProcessMemoryInfo |
| 경로와 신원 | QueryFullProcessImageNameW, WinVerifyTrust |
| PID별 서비스 | EnumServicesStatusExW |
| 종료 보호와 제어 | IsProcessCritical, WM_CLOSE, TerminateProcess |
| 디스크·네트워크·GPU | ETW, 프로세스 I/O 카운터, PDH GPU Engine |

OS 내부 구조에 의존하는 호출은 Windows 모듈에 격리한다. 미지원 기능이나 권한 부족으로 측정할 수 없는 수치는 0과 구별한다. CPU 계산 기준과 메모리 종류를 툴팁에 표시한다.

### 1.3 성능 목표와 측정

| 지표 | 제안 목표 |
|---|---|
| 유휴 모니터링 CPU | 권장 1% 미만, 상한 2% 미만 |
| Private Working Set | 권장 50MB 이하, 상한 80MB 미만 |
| 갱신 주기 | 기본 1초, 최소화 시 3~5초 |
| 초기 화면 | 2초 이내 |
| 기본 외부 통신 | 0건 |

Release 빌드를 디버거 없이 실행하고 프로세스 200개 이상 환경에서 10분간 CPU 평균·최대와 메모리를 기록한다. 500개 이상 환경에서는 정렬·스크롤 응답성도 확인한다. 수집은 UI 스레드 밖에서 실행하고 WMI 반복 폴링을 피한다. 정적 정보와 아이콘을 캐싱하고 변경된 행만 갱신한다. 목표를 넘으면 메모리와 CPU의 주요 사용처를 먼저 측정한 뒤 수집기 분리를 검토한다.

## 2. 디렉토리와 모듈 경계

```text
clear-task/
├── ClearTask.sln
├── Directory.Build.props
├── Directory.Packages.props
├── global.json
├── README.md
├── AGENTS.md
├── LICENSE
├── src/
│   ├── ClearTask.App/                 # Antigravity · WPF 진입점
│   │   ├── App.xaml
│   │   ├── Views/
│   │   ├── ViewModels/
│   │   ├── Controls/
│   │   ├── Converters/
│   │   ├── Resources/
│   │   └── Themes/
│   ├── ClearTask.Core/                # Codex · 모델, 계약, 정책
│   │   ├── Models/
│   │   ├── Interfaces/
│   │   ├── Enums/
│   │   ├── Policies/
│   │   └── Services/
│   ├── ClearTask.Windows/             # Codex · Win32 구현
│   │   ├── Interop/
│   │   ├── Monitoring/
│   │   ├── Metadata/
│   │   ├── Security/
│   │   ├── Services/
│   │   └── Actions/
│   └── ClearTask.ProcessDb/           # Codex · 로컬 판별 엔진
│       ├── Loading/
│       ├── Matching/
│       ├── Validation/
│       └── Caching/
├── tests/
│   ├── ClearTask.Core.Tests/
│   ├── ClearTask.Windows.Tests/
│   ├── ClearTask.ProcessDb.Tests/
│   ├── ClearTask.App.Tests/
│   ├── ClearTask.Performance.Tests/
│   └── Fixtures/
├── data/process-db/                   # Antigravity
│   ├── schema.json
│   ├── manifest.json
│   ├── windows/                       # system.json, services.json
│   ├── applications/                  # browsers.json, communication.json, launchers.json
│   └── korea/                         # banking-security.json, government.json, game-security.json
├── docs/                              # Antigravity
│   ├── POTENTIAL_ISSUES.md
│   ├── ARCHITECTURE.md
│   ├── HANDOFF.md
│   └── adr/
└── .github/workflows/                 # Codex
    ├── build.yml
    ├── test.yml
    └── validate-process-db.yml
```

### 2.1 의존성

```mermaid
flowchart TD
    App["WPF 진입점"] --> Core["Core · 계약과 정책"]
    App --> Windows["Windows · 수집과 제어"]
    App --> DB["ProcessDb · 로딩과 매칭"]
    Windows --> Core
    DB --> Core
    Windows --> OS["Win32 API"]
    DB --> JSON["data/process-db"]
```

App 진입점에서 구현체를 연결한다. ViewModel은 Core 계약만 사용한다. Core는 WPF, Win32, JSON 파일 형식에 의존하지 않는다. 테스트에서는 모의 수집기와 테스트용 DB를 주입한다.

| 인터페이스 | 책임 |
|---|---|
| IProcessCollector, IResourceMonitor | 프로세스 열거와 자원 사용량 계산 |
| IProcessMetadataProvider, ISignatureVerifier | 경로·제품명·부모 정보 수집과 서명 검증 |
| IServiceResolver | PID별 서비스 조회 |
| IProcessDatabase, IProcessMatcher | DB 검증·로딩과 실제 정보 매칭 |
| ISafetyPolicy | 최종 등급과 허용 동작 결정 |
| IProcessController | 실행 직전 재검증과 승인된 동작 수행 |
| IProcessCache | 정적 메타데이터 재사용 |

### 2.2 코어와 UI의 DTO 계약 초안

Phase 1에서는 같은 프로세스 안에서 불변 DTO를 전달한다. 별도 IPC 서버를 열지 않는다.

```csharp
public enum RecommendedAction { None, Close, Restart }
public enum SafetyLevel { Safe, Caution, Discouraged, Forbidden }
public enum VerificationState { Unknown, Partial, Verified, Mismatch, AccessDenied, Ambiguous }
public enum SignatureState { Unknown, ValidOfflineRevocationUnchecked, Unsigned, Invalid, Untrusted }
public enum ParentState { Unavailable, Present, Exited, Reused }

public readonly record struct ProcessIdentity(uint ProcessId, long CreationTimeUtcFileTime);

public sealed record ProcessRow(
    ProcessIdentity? Identity, uint ProcessId, string ExecutableName, string DisplayName,
    string? Publisher, string? Category, string? GroupId, IReadOnlyList<string> Tags,
    double? CpuPercent, long? PrivateWorkingSetBytes, VerificationState Verification,
    string VerificationSummary, SafetyLevel? Level, string Description, string Impact,
    RecommendedAction RecommendedAction, bool CanClose);

public sealed record ProcessDetail(
    ProcessIdentity Identity, IReadOnlyList<string>? HostedServices,
    IReadOnlyList<string> MismatchReasons, bool? AutoRestart, bool? DataLossRisk,
    bool RequiresConfirmation, uint? ParentProcessId, ParentState Parent,
    SignatureState Signature, bool? IsCritical);

public sealed record SystemSummary(
    double? TotalCpuPercent, long? TotalMemoryBytes, long? UsedMemoryBytes, bool IsElevated);

public sealed record ProcessSnapshot(
    long Sequence, DateTimeOffset CapturedAt, SystemSummary Summary,
    IReadOnlyList<ProcessRow> Rows);

public interface IProcessFeed
{
    IAsyncEnumerable<ProcessSnapshot> WatchAsync(CancellationToken cancellation);
}

public interface IProcessDetailProvider
{
    Task<ProcessDetail?> GetDetailAsync(ProcessIdentity identity);
}
```

- 목록에는 ProcessRow와 상단 대시보드용 Summary만 전달한다. 행을 클릭하면 GetDetailAsync로 상세 정보를 조회한다. 대상이 종료됐거나 PID가 재사용되었거나 확인할 수 없으면 null을 반환한다. HostedServices의 null은 조회 실패, 빈 목록은 서비스 없음을 의미한다.
- UI는 언어 설정을 전달한다. Core가 ko/en 문자열을 선택하며 영어 번역이 없으면 한국어를 사용한다. UI 자체의 버튼과 레이블은 UI에서 번역한다.
- 수집 → PID와 생성 시각 확인 → 캐시 조회 → 경로·서명·부모 및 서비스 검증 → DB 매칭 → 정책 적용 → 화면 갱신 순으로 처리한다.
- UI는 최신 Sequence만 반영한다. Identity가 없으면 이전 PID 캐시를 사용하지 않고 제어를 잠근다. 측정값과 등급의 null은 미확정을 뜻한다.
- Phase 1의 CanClose는 항상 false다. UI에는 원본 명령행과 민감한 경로를 전달하지 않는다.
- Phase 2에서 권한 상승용 별도 프로세스가 필요하면 버전, 요청 ID, ProcessIdentity, 허용된 동작을 담은 요청과 결과 코드, 사유를 담은 응답을 정의한다. 수신 측은 호출자와 대상, 정책을 재검증한다. UI의 CanClose 값은 권한을 부여하지 않는다.

## 3. 프로세스 DB 스키마 요구사항

Antigravity에 JSON Schema Draft 2020-12 기반 `schema.json`과 스키마·데이터 버전을 기록하는 `manifest.json`을 제안한다. 데이터는 선언형 JSON으로 제한하고 실행 명령이나 스크립트는 허용하지 않는다. 번역 객체는 한국어(ko) 필수, 영어(en) 선택이다.

### 3.1 필드 계약

| 필드 | 타입 | 필수 여부와 의미 |
|---|---|---|
| id | string | 필수, 전체 파일에서 고유하고 안정적인 ID |
| displayName, description | 번역 객체 | 필수, 표시 이름과 쉬운 역할 설명 |
| category, publisher | enum, string | 필수, 분류와 표시용 제작사 |
| tags, groupId | string[], string | 선택, 검색과 앱 그룹화 |
| references | string[] | 선택, 공식 문서 등 검증 근거 |
| lastVerified | date | 필수, 실제 검증 완료일 |
| match.executableNames | string[] | 필수, 후보 실행 파일명 |
| match.pathGlobs | string[] | 필수, 허용 실행 경로 |
| match.signature.required | boolean | 필수, 서명 요구 여부 |
| match.signature.signerCNs | string[] | 서명 필수일 때 허용 서명자 목록 |
| match.signature.certificateThumbprints | string[] | 선택, 검증된 인증서 지문 제한을 위한 확장 필드 |
| match.signature.isMicrosoftSigned | boolean | 선택, Microsoft 서명 정책 검증 결과에 대한 조건. CN 문자열로 추정하지 않는다 |
| match.parentExecutables | string[] | 시스템 핵심 규칙에서 필수, 예상 부모 |
| match.serviceNames | string[] | 서비스별 규칙에서 필수, SCM 내부 이름 |
| match.productNames | string[] | 선택, 제품명 보조 조건 |
| match.commandLineTokens | string[] | 선택, 호스트 구분용 고정 인자 |
| match.minWindowsBuild, match.maxWindowsBuild | integer | 선택, 적용할 Windows 빌드 범위 |
| safety.level | enum | 필수, 종료 안전 등급 |
| safety.impact | 번역 객체 | 필수, 끄면 생기는 일을 한 문장으로 표시 |
| safety.action | enum | 필수, 권장 동작 후보 none, close, restart |
| safety.autoRestart, safety.dataLossRisk | boolean 또는 null | 필수, 자동 재실행과 데이터 손실 가능성. 미확인은 null |
| safety.requiresConfirmation | boolean | 필수, 재확인 요구 여부 |

| level | 표시 | 기본 정책 |
|---|---|---|
| safe | 🟢 안전 | 정상 종료 우선 |
| caution | 🟡 주의 | 영향 안내와 재확인 |
| discouraged | 🟠 비권장 | 종료 자제 안내 |
| forbidden | 🔴 절대 금지 | UI와 백엔드 모두 차단 |

미등록 상태는 등급을 비워 두고 **정보 없음(확인 필요)**으로 표시한다. 서명 요구가 없는 규칙은 역할 설명을 보조할 수 있지만 검증된 신원이나 안전한 종료를 보장하지 않는다.

action이 none이면 requiresConfirmation과 CanClose는 모두 false다. forbidden은 반드시 none이다. restart는 직접 종료를 허용하지 않는다. close도 Phase 1에서는 CanClose가 항상 false다. 데이터 검증 시 none과 true의 조합은 거부한다.

### 3.2 Windows Update 서비스 예시

아래 값은 형식 설명용이다. 날짜도 예시이며 실제 등록 전 Windows 빌드별 서명자와 서비스 구성을 검증하고 검증일을 기록한다.

```json
{
  "id": "windows.service.wuauserv",
  "displayName": {
    "ko": "Windows 업데이트",
    "en": "Windows Update"
  },
  "description": {
    "ko": "Windows 업데이트를 확인하고 설치하는 서비스입니다.",
    "en": "Checks for and installs Windows updates."
  },
  "category": "windows-service",
  "publisher": "Microsoft Corporation",
  "groupId": "windows.update",
  "tags": ["windows", "system", "update", "service"],
  "match": {
    "executableNames": ["svchost.exe"],
    "pathGlobs": ["%SystemRoot%\\System32\\svchost.exe"],
    "signature": {
      "required": true,
      "signerCNs": ["Microsoft Windows"]
    },
    "parentExecutables": ["services.exe"],
    "serviceNames": ["wuauserv"]
  },
  "safety": {
    "level": "discouraged",
    "impact": {
      "ko": "업데이트 다운로드나 설치가 중단될 수 있으며, 함께 실행 중인 다른 서비스도 영향을 받을 수 있습니다.",
      "en": "Updates may be interrupted and other hosted services may be affected."
    },
    "action": "none",
    "autoRestart": null,
    "dataLossRisk": null,
    "requiresConfirmation": false
  },
  "lastVerified": "2026-12-28"
}
```

### 3.3 매칭 규칙과 검증 상태

1. 파일명은 후보 검색에만 쓴다. 필드 안의 후보는 OR, 서로 다른 필수 조건은 AND로 평가한다. 보조 조건 점수로 필수 검증 실패를 상쇄하지 않는다.
2. 경로를 정규화하고 허용된 환경 변수만 확장한다. 초기에는 제한된 glob만 지원하며 임의 정규식과 무제한 와일드카드는 제외한다.
3. Authenticode 신뢰 검증과 허용 서명자 확인을 함께 수행한다. 카탈로그 서명도 지원한다. [WinVerifyTrust의 오프라인 설정](https://learn.microsoft.com/en-us/windows/win32/api/wintrust/ns-wintrust-wintrust_data)에 따라 WTD_CACHE_ONLY_URL_RETRIEVAL과 WTD_REVOCATION_CHECK_NONE을 함께 적용하고 fdwRevocationChecks는 WTD_REVOKE_NONE으로 둔다. 로컬 신뢰 체인과 파일 무결성을 검증하되 온라인 폐기 조회는 생략한다. 성공 시 **서명 유효(오프라인/폐기 미확인)** 로 표시한다. CRL/OCSP 캐시 부재만으로 Partial로 내리지 않는다. 신뢰 체인 구성 실패, 변조, 미서명, 조회 불가는 구분한다. 서명 성공만으로 프로세스 신원을 확정하지 않는다.
4. 부모 PID, 생성 시각, 부모 신원을 확인한다. 서비스 규칙은 SCM 내부 이름을 대조한다. 제품명과 명령행은 역할 구분에만 활용하고 민감한 인자를 기록하지 않는다.
5. 경로·서명·부모 관계가 확인된 svchost.exe에는 실제 서비스를 표시한다. 다운로드 폴더에서 실행되면 경로 차이를 알리고, 조회 권한이 없으면 권한 제한을 안내한다.

**경로 규칙** — 허용하는 루트는 `%SystemRoot%`, `%ProgramFiles%`, `%ProgramFiles(x86)%`, `%ProgramData%`, `%LocalAppData%`, `%AppData%`뿐이다. 신뢰할 수 있는 OS 경로로 확장한 뒤 정규화하고 루트 이탈과 임의 사용자 다운로드 경로를 금지한다. 디렉터리 이름 안에서만 `*`를 허용한다. 예를 들어 `%LocalAppData%\Discord\app-*\Discord.exe`와 `%ProgramFiles%\WindowsApps\*\App.exe`에서 별표는 경로 구분자를 넘지 않는다. 재귀 `**`, 파일명 와일드카드, 정규식은 허용하지 않는다.

**부모 예외** — parentExecutables는 services.exe 등을 부모로 요구하는 핵심 시스템 규칙에서만 필수다. 부모가 종료됐거나 parentCreationTime > childCreationTime이면 기존 부모를 검증할 수 없으므로 Mismatch로 판정하지 않는다. 핵심 규칙은 Partial로 두고 제어를 잠근다. 일반 앱은 부모 정보를 보조 자료로만 사용하며 부재나 재사용만으로 등급을 낮추지 않는다.

| 런타임 상태 | 표시와 처리 |
|---|---|
| Verified | 필수 정보 확인, 설명과 등급 표시 |
| Partial | 일부 정보만 확인, 제한된 설명 |
| Mismatch | 불일치한 항목을 구체적으로 안내 |
| Unknown | 정보 없음(확인 필요) |
| AccessDenied | 권한 제한 안내 |
| Ambiguous | 규칙 충돌, 추가 확인 필요 |

## 4. 안전 정책 우선순위

운영체제 보호와 코어의 종료 잠금이 DB의 권장 동작보다 우선한다. 관리자 권한에서도 동일하다.

```mermaid
flowchart TD
    A["사용자 종료 요청"] --> B{"PID와 생성 시각 일치?"}
    B -->|아니오| X["종료 차단"]
    B -->|예| C{"Critical 여부 확인"}
    C -->|Critical 또는 확인 실패| X
    C -->|일반| D{"핵심 보호 대상 또는 forbidden?"}
    D -->|예| X
    D -->|아니오| E{"신원과 종료 정책 확인"}
    E -->|불충분| X
    E -->|허용된 GUI 앱| F["영향 안내 후 WM_CLOSE"]
    F --> G{"응답 없음 확인?"}
    G -->|아니오| H["정상 종료 또는 사용자 응답 대기"]
    G -->|예| I["강제 종료 재확인"]
    I -->|승인| J["동일 대상과 정책 재검증"]
    I -->|취소| X
    J -->|통과| K["TerminateProcess"]
    J -->|실패| X
```

- IsProcessCritical이 참이거나 확인에 실패하면 차단한다. 핵심 보호 대상과 forbidden은 UI와 백엔드 양쪽에서 잠근다.
- 저장 확인 창을 기다리는 앱을 응답 없음으로 간주하지 않는다. ACCESS_DENIED와 보호 프로세스는 권한 제한을 안내한다. explorer.exe는 별도의 재시작 동작을 검토한다.
- 하나의 PID에 여러 서비스가 있으면 가장 엄격한 정책을 적용한다. safe, caution, forbidden이 함께 있으면 forbidden이다. 일부 서비스가 미확인이면 안전으로 표시하지 않는다. 공유 호스트 직접 종료는 기본 제한한다.

## 5. 자동 테스트 및 검증 계획

| 시나리오 | 기대 결과 |
|---|---|
| 정상 시스템 프로세스 | 역할과 안전 등급 일치 |
| 동일 파일명과 다른 경로, 잘못된 서명, 비정상 부모 | 신원 확정 거부 및 원인 안내 |
| PID 재사용 | 이전 캐시 폐기, 오래된 종료 요청 거부 |
| 미등록 또는 접근 거부 | 중립적인 정보 없음과 권한 제한 구분 |
| Critical 대상의 DB 등급이 safe | 종료 차단 |
| 서비스 여러 개가 PID 공유 | 가장 엄격한 정책 유지 |
| 손상된 JSON | 해당 데이터 격리, 제어 제한 |
| 중복 ID, 스키마 오류, 모순된 안전 정책 | CI 검증 실패 |
| 인터넷 차단 | 기본 기능 정상 동작, 외부 요청 없음 |
| 프로세스 500개 이상 | CPU·메모리와 UI 응답성 측정 |

실제 핵심 시스템 프로세스는 종료하지 않는다. 모의 객체와 전용 테스트 프로세스를 사용한다.

## 6. 개발 로드맵

| 단계 | Codex | Antigravity |
|---|---|---|
| Phase 0 | 기술 스택, 모듈 및 계약 제안 | 제안 검증, 스키마와 초기 DB 설계 |
| Phase 1-A | 솔루션, Win32 수집기, CPU·RAM | 기본 화면과 Windows 프로세스 DB |
| Phase 1-B | 서명, 서비스 매핑, DB 매칭 | 한국 보안 프로그램 DB와 상세 화면 |
| Phase 1-C | 읽기 전용 데이터 공급과 계약 테스트 | WPF 목록, 검색, 설명 및 등급 검수 |
| Phase 1-D | 성능 측정, 테스트, CI | 보안·UX 및 측정 결과 검증 |
| Phase 2 | 안전 종료, 재시작, 권한 상승, 앱 그룹화 | 확인 모달, 요약 대시보드와 위험 시나리오 검증 |
| Phase 3 제안 | GPU·디스크·네트워크 확장 및 최적화 | 설명 DB 확장 및 배포 문서 |

## 7. Antigravity 검토 요청

- **제안 범위** — C#과 WPF 기반 4개 프로젝트, 읽기 전용 MVP, 로컬 판별 엔진과 안전 정책을 제안한다.
- **변경 파일** — `docs/CODEX_PHASE_0.md` 한 파일이다. 앱 코드와 DB는 포함하지 않는다.
- **검증 범위** — 문서 안의 JSON 예시를 구문 검사한다. 구현 전이므로 빌드, 단위 테스트, 성능 측정은 이후 단계에서 수행한다.
- **합의할 사항** — UI 데이터 계약과 권한 경계, 경로 패턴, 서명자와 부모 검증, 공유 서비스 등급 합산, 스키마 버전 호환성을 검토한다. 합의 후 Antigravity가 스키마와 초기 데이터를 작성하고 Codex가 해당 계약을 기준으로 코어를 구현한다.
