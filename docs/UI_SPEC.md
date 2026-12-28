# ClearTask — WPF 프론트엔드 & UX 설계서 (UI Spec)

> **담당**: Antigravity (`src/ClearTask.App`)  
> **대상 스택**: C# + .NET 10 LTS + WPF (MVVM, 커스텀 경량 `ObservableObject` · `RelayCommand`)  
> **시각 디자인 시스템**: [docs/DESIGN.md](./DESIGN.md)  
> **목표**: 컴퓨터 전문 지식이 없는 Windows 사용자도 3초 안에 "지금 PC가 왜 느린지"와 "이 프로세스를 꺼도 안전한지"를 이해하고 안심하고 제어할 수 있는 화면

---

## 1. 디자인 원칙 (Non-Technical First)

1. **암호문보다 사람 말 우선**: 기본 행의 주 텍스트는 `svchost.exe`가 아니라 **"Windows 업데이트"** 또는 **"Chrome 브라우저"** 같은 쉬운 이름 + 한 줄 역할 설명입니다. 원래 실행 파일명(`ExecutableName`)은 보조 텍스트로 함께 보여줍니다.
2. **공포 유발 금지**: DB에 없는 프로세스를 빨간색 "바이러스 의심"으로 표시하지 않습니다. 중립 회색 **"정보 없음 (확인 필요)"**으로 안내하고, 제작사·경로 불일치 같은 사실만 또렷하게 보여줍니다.
3. **색상 + 아이콘 + 텍스트 3중 전달**: 색약 사용자도 구분할 수 있도록 안전 등급은 항상 색상·아이콘·한국어 라벨을 함께 표시합니다(WCAG AA 대비 준수).
4. **안전 최우선 인터랙션**: `forbidden` 및 Critical 프로세스는 버튼 자체를 잠금(`IsEnabled = false`) 처리하고, `explorer.exe` 등 특수 대상은 "종료" 대신 **"재시작"** 액션으로 안내합니다.
5. **경량 WPF 설계**: 가상화 목록(`VirtualizingStackPanel`, `Recycling`), 변경분 패치, 정적 아이콘 LRU 캐시(`Freeze()`)로 유휴 CPU < 1~2%, RAM < 80MB를 유지합니다.

---

## 2. 화면 레이아웃 구조 (Edge-to-Edge 3-Plane Workbench)

`impeccable` Operate 모드 원칙에 따라 이모지 아이콘과 카드 중첩을 제거하고, 1px 평면 구분선으로 나뉜 3단 네이티브 워크벤치로 구성했습니다([MainWindow.xaml](../src/ClearTask.App/Views/MainWindow.xaml)).

```text
+------------------+-------------------------------------------+---------------------------+
| ClearTask  ●실시간| [검색 (Ctrl+F)]    [앱 단위 묶음] [정렬 v] | Google Chrome 브라우저      |
|------------------|-------------------------------------------| chrome.exe · PID 4120     |
| = 전체 프로세스 9 | 프로세스 · 역할 설명 | CPU | 메모리 | I/O | 안전성 | CPU 7.6% | RAM 1.8GB | I/O |
| v 정리 안전     2 |-------------------------------------------|---------------------------|
| # 한국 보안     2 | Google Chrome [3개] | 7.6% | 1.82 GB | 2.3 | 주의 | 웹 브라우저 설명...        |
| ! 확인 필요     3 | Microsoft Defender  |11.8% | 342 MB  |  -  | 금지 | +-----------------------+ |
|------------------| 카카오톡            | 0.7% | 215 MB  |  0  | 안전 | | 주의 · 끄면 생기는 일  | |
| 시스템 자원       | Windows 탐색기      | 1.4% | 162 MB  | 44K | 주의 | | 탭/작업이 닫힐 수 있음 | |
| CPU 29.8%        | Windows 업데이트    | 3.7% | 148 MB  | 13M | 비권장| +-----------------------+ |
| [30틱 리본 그래프]| ...                                       | 서명·경로·부모 검증 표     |
| 메모리 9.6/16 GB  |                                           |                           |
|------------------|                                           |---------------------------|
| 자원 점유 상위 3  |                                           | [    안전하게 닫기    ]    |
| · Chrome  1.82GB |                                           | (하단 고정 제어 바)        |
| · Update   148MB |                                           |                           |
| · Defender 342MB |                                           |                           |
|------------------|-------------------------------------------|                           |
| 관리자 전환 / 테마| 전체 9개 · 정리 안전 2개 · 갱신 00:37:04   | Ctrl+F·Esc·F5·Alt+D       |
+------------------+-------------------------------------------+---------------------------+
```

- **좌측 레일 (`NavigationRail.xaml`)**: 4종 필터 내비게이션(실시간 카운트), 30틱 CPU 추이 리본 그래프, 메모리 바, 자원 점유 상위 3 원클릭 점프, 권한 전환·라이트/다크 전환·일시정지
- **중앙 워크스페이스 (`ProcessWorkspace.xaml`)**: 통합 검색·묶기·정렬 툴바, 가상화 목록(`Recycling`, 2px 메모리 비율 바, 16×16 벡터 안전성 배지), 초기 로딩/빈 검색 결과 복구 상태, 하단 상태 바
- **우측 인스펙터 (`ProcessDetailPanel.xaml`)**: 헤더·인라인 3지표·역할 설명·안전성 판정("끄면 생기는 일")·하위 프로세스/호스팅 서비스·서명/경로/부모 검증 표 + **하단 고정 제어 바**
- **키보드 단축키 & 테마**: `Ctrl+F`(검색 포커스), `Esc`(검색/선택 초기화), `F5`(일시정지/재개), `Alt+D`(라이트/다크 전환 + Windows 11 DWM 타이틀바 자동 동기화)

---

## 3. 4단계 안전 등급 및 검증 상태 시각 체계

### 3-1. 안전 등급 배지 (`SafetyLevel?`)

| Enum 값 | 배지 라벨 | 시각 톤 | 의미 및 기본 버튼 정책 |
|---|---|---|---|
| `safe` | 🟢 안전 | Soft Green (`#E7F6EC` / `#146C2E`) | 지금 꺼도 PC 안정성에 영향 없음 (Phase 2: 안전 종료 허용) |
| `caution` | 🟡 주의 | Soft Amber (`#FEF7E0` / `#8A5300`) | 저장 안 한 작업 유실 또는 특정 기능 중단 (영향 안내 + 확인 모달) |
| `discouraged` | 🟠 비권장 | Soft Orange (`#FDEEE6` / `#A63A00`) | 보안·업데이트·오디오 영향 또는 즉시 자동 재실행 (`action == "none"`이면 종료 잠금) |
| `forbidden` | 🔴 절대 금지 | Soft Red (`#FCE8E6` / `#A50E0E`) | 종료 시 화면 먹통·블루스크린 발생 (**UI·백엔드 이중 잠금**) |
| `null` | ⚪ 확인 필요 | Neutral Gray (`#F1F3F4` / `#444746`) | DB 미등록 또는 검증 미완료 — 중립 안내, 단정적 위험 표현 금지 |

### 3-2. 신원 검증 상태 (`VerificationState`) 및 서명 신뢰 상태 (`SignatureState`)

Core는 **프로세스 규칙 검증 상태(`VerificationState`)**와 **암호학적 서명 신뢰 상태(`SignatureState`)**를 두 개의 Enum으로 분리해 제공합니다.

| `VerificationState` | 상세 패널 배지 | 사용자 안내 문구 |
|---|---|---|
| `Verified` | 서명·경로 확인됨 | 정상 경로와 디지털 서명이 확인된 프로그램입니다. |
| `Partial` | 일부 정보만 확인 | 일부 항목만 확인(또는 `draft` 규칙)되어 제한된 설명을 표시합니다. |
| `Mismatch` | ⚠️ 경로/서명 불일치 | 정상 시스템/앱 이름과 같지만 **{불일치 사유}**가 다릅니다. 종료 전 확인이 필요합니다. |
| `Unknown` | 정보 없음 | ClearTask DB에 등록되지 않은 프로세스입니다. 제작사와 실행 위치를 확인해 보세요. |
| `AccessDenied` | 🔒 권한 제한 | Windows 보안 정책상 일반 권한에서는 세부 정보를 읽을 수 없습니다. |
| `Ambiguous` | 추가 확인 필요 | 여러 규칙과 겹쳐 정확한 판별이 어렵습니다. |

| `SignatureState` (상세 패널) | 한국어 표시 | 의미 |
|---|---|---|
| `ValidOfflineRevocationUnchecked` | 서명 유효(오프라인/폐기 미확인) | 로컬 신뢰 체인·무결성 확인 완료 (외부 통신 0건) |
| `Unsigned` | 서명 없음 | 디지털 서명이 없는 실행 파일 |
| `Invalid` | ⚠️ 서명 무결성 오류 | 파일 변조 또는 다이제스트 불일치 |
| `Untrusted` | ⚠️ 신뢰할 수 없는 서명 | 신뢰 루트 체인 검증 실패 |
| `Unknown` | 서명 확인 불가 | 권한 제한·네트워크 경로 등으로 조회 불가 |

---

## 4. Core ↔ UI 데이터 계약 매핑 (`ClearTask.Core` ↔ `ClearTask.App`)

ViewModel은 오직 `ClearTask.Core`의 불변 DTO와 인터페이스만 참조합니다 (`ClearTask.Windows`, `ClearTask.ProcessDb` 직접 참조 금지).

### 4-1. 실시간 스트림 (`IProcessFeed`)
- `ProcessSnapshot`:
  - `Sequence`, `CapturedAt` — 최신 시퀀스보다 오래된 스냅샷 폐기
  - `SystemSummary`: `TotalCpuPercent`, `TotalMemoryBytes`, `UsedMemoryBytes`, `IsElevated` → Zone 1 헤더 및 관리자 권한 전환 배지 바인딩
  - `Rows` (`IReadOnlyList<ProcessRow>`):
    - 식별: `Identity` (`ProcessIdentity?`), `ProcessId`
    - 표시: `DisplayName`, `ExecutableName`, `Publisher`, `Category`, `GroupId`, `Tags`
    - 수치: `CpuPercent` (`null`이면 `-` 표시 + 툴팁으로 "권한/미지원으로 측정 불가" 안내), `PrivateWorkingSetBytes`
    - 상태: `Verification`, `VerificationSummary`, `Level`, `Description`, `Impact`, `RecommendedAction`, `CanClose`

### 4-2. 온디맨드 상세 조회 (`IProcessDetailProvider.GetDetailAsync`)
- 사용자가 목록에서 특정 행을 선택할 때만 호출하여 매 틱 메모리 할당을 방지합니다.
- 대상 프로세스가 종료됐거나 PID가 재사용된 경우에만 `null`을 반환합니다. 살아 있는 `AccessDenied` 프로세스는 서비스/서명 조회를 생략한 채 `Verification = AccessDenied`인 `ProcessDetail`을 반환해 권한 제한 안내를 띄웁니다.
- `ProcessDetail`:
  - `Identity` (`ProcessIdentity`), `Verification` (`VerificationState`)
  - `HostedServices` (`IReadOnlyList<string>?`) — `null`은 조회 실패, 빈 목록은 서비스 없음, 항목 존재 시 `svchost.exe` 등에 묶인 실제 Windows SCM 서비스 목록 표시
  - `MismatchReasons` (`IReadOnlyList<string>`) — 경로/서명/부모 중 구체적 불일치 항목
  - `AutoRestart` (`bool?`), `DataLossRisk` (`bool?`), `RequiresConfirmation` (`bool`)
  - `ParentProcessId` (`uint?`), `Parent` (`ParentState`), `IsCritical` (`bool?`)
  - `Signature` (`SignatureState`), `SignerCommonName` (`string?`) — 미등록 프로세스에도 제작사(서명자) 표시
  - `DisplayPath` (`string?`) — `%USERPROFILE%` 등이 마스킹된 안전한 경로 (원본 커맨드라인 미노출)

### 4-3. 로컬라이제이션 책임
- 기본 UI 언어는 한국어(`ko`), 영어(`en`) 폴백을 지원합니다.
- Core/ProcessDb가 현재 선택된 문화권(`CultureCode`, 기본 `"ko"`)에 맞는 `DisplayName`, `Description`, `Impact`를 해석해 DTO로 내려주고, UI 정적 문구(버튼·헤더·툴팁)는 `ClearTask.App/Resources/Strings.ko.xaml`로 관리합니다.

---

## 5. 단계별 UI 구현 계획

### Phase 1 (읽기 전용 MVP — `CanClose = false`)
1. `MockProcessFeed` + `MockProcessDetailProvider`로 Core 구현 전에도 독립 실행 가능한 WPF 셸 구성
2. Zone 1(시스템 요약), Zone 3(검색 + 4종 빠른 필터), Zone 4(가상화 `DataGrid`/`ListView` + 우측 상세 패널) 구현
3. 수치 툴팁 명시: CPU 계산 기준(전체 논리 프로세서 대비 점유율), 메모리 기준(`Private Working Set`)
4. 상세 패널에 **"현재 버전은 읽기 전용 모니터링 모드입니다 (Phase 2에서 안전 종료 지원)"** 안내 표시

### Phase 2 (안전한 제어 및 대시보드)
1. Zone 2 **"지금 PC 자원을 가장 많이 쓰는 항목 TOP 3"** 요약 카드 추가 (단순 숫자 1~3위가 아니라 "정리 가능/백그라운드 작업 중" 문맥 요약 포함)
2. 앱 단위 그룹화 토글 (`GroupId` 기준 합산 점유율 + 펼치기/접기)
3. 안전 종료 확인 모달:
   - 대상 이름 + 안전 등급 + **"끄면 생기는 일"** + 데이터 손실/자동 재실행 경고 뱃지
   - 1차 `WM_CLOSE` 시도 중 상태 표시 → 응답 없음 판정 시에만 2차 강제 종료 확인 버튼 활성화
   - `explorer.exe` 선택 시 "종료" 대신 **"작업표시줄·탐색기 재시작"** 전용 버튼 표시
   - `forbidden` / Critical / `action == "none"` 항목은 버튼 비활성화 + 잠금 사유 툴팁

---

## 6. WPF 성능 & 메모리 가드레일

- 목록 컨트롤은 `VirtualizingStackPanel.IsVirtualizing="True"` 및 `VirtualizationMode="Recycling"`을 강제합니다.
- `ProcessSnapshot` 수신 시 전체 컬렉션을 `Clear()` + 재생성하지 않고, `ProcessIdentity` 키 기반 딕셔너리로 **추가/삭제/수치 변경된 행만 부분 갱신**합니다.
- 창이 최소화되거나 비활성 상태일 때는 `IProcessFeed` 갱신 주기를 3~5초로 완화합니다.
- 모든 `SolidColorBrush`와 아이콘 `BitmapSource`는 `.Freeze()` 처리하여 크로스-스레드 안전성과 메모리 효율을 확보합니다.
