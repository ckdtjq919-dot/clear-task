# ClearTask Roadmap & Future Improvements

**English** · [한국어 (Korean)](#한국어-korean)

This document tracks planned and candidate improvements beyond **`v0.2.0-beta`** (`106` automated tests, English-first default with live `English ↔ 한국어` switching, and offline multi-signal verification).

---

## 1. High-Impact User Features (`v0.3.0` Candidates)

- **Smart Safe Cleanup Assistant**
  - Surface a checklist dialog proposing only strictly verified, non-essential background candidates (`Verification == Verified` + `Level == Safe` + `DataLossRisk == false`) with estimated reclaimable memory (`MB/GB`).
  - Executes sequential graceful close (`WM_CLOSE`) only—skipping apps waiting on save dialogs—and summarizes freed memory.
  - *Explicit non-goal*: Never use `EmptyWorkingSet` / standby-list flushing tricks that degrade real responsiveness and wear out SSDs.
- **Native Executable Icons (`.exe` Extraction)**
  - Extract and display real application icons in process rows and the inspector using a bounded, `Freeze()`-backed LRU cache with strict Win32 `DestroyIcon` handle cleanup.
- **Process DB Expansion (`57 → 150+` entries)**
  - Add common developer, productivity, gaming, and GPU driver helpers (VS Code, Microsoft Office, Slack, Notion, Steam, Riot/anti-cheat modules, NVIDIA/AMD/Intel helpers).
  - Verify and promote the 4 `draft` Korean banking/government security entries (`AhnLab Safe Transaction`, `TouchEn nxKey`, `Veraport`, `INISAFE CrossWeb EX`) with confirmed thumbprints/CNs, and add `nProtect`, `Delfino`, `AnySign4PC`, `IPinside`, etc.
- **Persisted User Preferences**
  - Save Light/Dark theme, preferred language (`en`/`ko`), grouping toggle, sort order, and window geometry locally under `%LocalAppData%\ClearTask\settings.json` (zero cloud sync, zero telemetry).

## 2. Performance & Footprint Optimizations

- **MatchResult Caching & Decoupled SCM Polling**
  - Cache `ProcessMatcher.Match` results per `(ProcessIdentity, Path, Signature, HostedServices)` and poll `ServiceMap.ReadAll()` every 3–5 seconds instead of every 1 second to reduce active CPU further (from ~0.74% down toward ~0.3–0.5%).
- **Lightweight Framework-Dependent Release Zip**
  - Offer a small `ClearTask-win-x64-framework-dependent.zip` alongside the standalone `self-contained` archive for users who already have `.NET 10 Desktop Runtime` installed.

## 3. Deeper System Insights & Ecosystem

- **Per-Process GPU & Network Metrics**
  - Opt-in GPU engine and network activity counters without increasing default idle overhead.
- **Startup Programs Safe-Disable Guide**
  - Dedicated view explaining which startup items slow down Windows boot and whether disabling them is safe.
- **Code Signing & Package Managers**
  - Authenticode code signing for `ClearTask.exe` (reducing SmartScreen friction) and official `winget` / `scoop` manifests.
- **Contributor DB Verification Helper**
  - Offline CLI utility to inspect a local executable's signer CN, path glob match, and Windows service mapping when authoring new Process DB pull requests.

---

## 한국어 (Korean)

[Back to English](#cleartask-roadmap--future-improvements)

`v0.2.0-beta` 이후 ClearTask를 한 단계 더 발전시킬 수 있는 추후 개선 후보 항목입니다.

### 1. 핵심 기능 확장 (`v0.3.0` 후보)
- **스마트 안전 메모리 정리 (체크리스트형)**: `Verified(신원 검증 완료) + Safe(안전) + DataLossRisk == false` 조건을 모두 통과한 백그라운드 앱만 추려 예상 확보 메모리와 함께 체크리스트로 제안하고, 정상 종료(`WM_CLOSE`)만 순차 실행 *(성능 저하를 유발하는 `EmptyWorkingSet` RAM 비우기 트릭은 영구 배제)*
- **실제 `.exe` 앱 아이콘 표시**: Win32 아이콘 추출 + `.Freeze()` LRU 캐시(핸들 누수 차단)로 목록과 상세 패널에서 앱 구분력 향상
- **오프라인 프로세스 DB 확장 (`57종 → 150종+`)**: VS Code, Office, Slack, Notion, Steam, 게임 안티치트, NVIDIA/AMD/Intel 드라이버 도우미 추가 + 한국 보안 모듈 초안(`draft`) 4종 실측 검증 승격 및 `nProtect`, `Delfino`, `AnySign4PC`, `IPinside` 등 보강
- **사용자 설정 자동 저장**: 마지막 선택한 테마(라이트/다크), 언어(`en`/`ko`), 묶어보기/정렬 기준, 창 크기를 `%LocalAppData%\ClearTask\settings.json`에 로컬 저장

### 2. 성능 및 배포 경량화
- **`MatchResult` 캐싱 및 SCM 조회 주기 완화**: 프로세스 신원·경로·서명·서비스가 변하지 않았으면 매 1초마다 규칙 매칭과 SCM 전체 조회를 반복하지 않고 캐시를 재사용해 활성 CPU 점유율을 추가 절감
- **프레임워크 종속(`framework-dependent`) 경량 배포 병행**: `.NET 10 Desktop Runtime`이 설치된 PC용 소용량 배포판 추가 제공

### 3. 모니터링 확장 및 배포 생태계
- **GPU · 네트워크 프로세스별 지표**: 기본 유휴 부하를 늘리지 않는 선택형(opt-in) GPU/네트워크 모니터링 추가
- **시작 프로그램 안전 관리 뷰**: 부팅을 느리게 하는 시작 프로그램의 역할 설명과 비활성화 안전성 안내
- **코드 서명 및 패키지 매니저 등록**: `ClearTask.exe` 코드 서명(SmartScreen 경고 완화) 및 `winget` / `scoop` 패키지 등록
- **DB 기여자용 오프라인 검증 도우미 CLI**: 신규 프로세스 DB PR 작성 시 로컬 파일의 서명자(CN)·경로 패턴·서비스 매핑을 자동 추출하는 도구
