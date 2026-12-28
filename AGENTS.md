# AGENTS.md — ClearTask 멀티 에이전트 협업 가이드

이 문서는 **ClearTask** 저장소에서 **Antigravity(Gemini)**와 **Codex**가 역할을 나누어 충돌 없이 협업하기 위한 공식 가이드입니다.  
작업을 시작하기 전에 반드시 [README.md](./README.md)와 [docs/POTENTIAL_ISSUES.md](./docs/POTENTIAL_ISSUES.md)를 함께 확인하세요.

---

## 1. 프로젝트 핵심 목표

**ClearTask**는 비전문가도 이해하고 안전하게 제어할 수 있는 오픈소스 Windows 작업 관리자입니다.

1. **실시간 리소스 모니터링**: CPU, 메모리, 디스크, 네트워크, GPU 점유율을 앱 단위 그룹화 및 개별 프로세스 단위로 표시
2. **쉬운 역할 번역**: 실행 파일명 대신 일반 사용자가 이해할 수 있는 역할 설명 제공 (`svchost.exe` 내부 서비스, 한국 은행/관공서 보안 모듈 포함)
3. **4단계 종료 안전성 가이드**: 🟢 안전 / 🟡 주의 / 🟠 비권장 / 🔴 절대 금지 등급과 **"끄면 생기는 일"** 사전 예고 제공

---

## 2. 역할 분담 (Role Split & File Ownership)

파일 충돌을 방지하기 위해 두 에이전트는 아래와 같이 **주 담당 영역(Ownership)**을 나눕니다.  
상대 에이전트의 주 담당 디렉토리를 수정해야 할 경우, 직접 덮어쓰지 말고 브랜치/PR 또는 핸드오프 메모로 제안을 남깁니다.

### 🟣 Antigravity — 아키텍트 · 프론트엔드/UI · 프로세스 DB · 상시 검증자(Verifier)
- **확정 기술 스택**: **C# + .NET 10 LTS + WPF + Win32 API**
- **주 담당 경로**:
  - `README.md`, `AGENTS.md`, `docs/**` (기획, 아키텍처 스펙, UI 스펙, ADR, 리스크 분석, 사용자 가이드)
  - `data/process-db/**` (프로세스 설명 DB JSON 스키마 `schema.json`, `manifest.json`, Windows 기본 프로세스·인기 앱·한국 보안 프로그램 큐레이션 데이터, 안전 등급 정책)
  - `src/ClearTask.App/**` (WPF 프론트엔드 진입점, Views, ViewModels, Controls, Converters, Themes, Resources)
- **주요 책임**:
  - 비전문가 친화적 WPF 프론트엔드/UI 설계·구현 및 한국어 UX 카피라이팅 (`docs/UI_SPEC.md` 기준)
  - 프로세스 DB 스키마(`data/process-db/schema.json`) 및 4단계 안전 등급 판정 정책 정의
  - **Codex(GPT) 산출물 상시 검증(Verification Gate)**: Codex의 설계 제안, 코드 변경, Windows API 구현, 안전 종료 로직, 테스트 결과를 매 단계마다 보안·안전성·경량성·스펙 일치 관점에서 검증 및 피드백
  - GitHub 이슈·PR 정리, 릴리즈 노트 및 오픈소스 문서 관리

### 🟢 Codex — 코어/백엔드 엔진 · Windows 시스템 API · 빌드/테스트
- **주 담당 경로**:
  - 솔루션/빌드 루트 설정 (`ClearTask.sln`, `Directory.Build.props`, `Directory.Packages.props`, `global.json`)
  - `src/ClearTask.Core/**` (2-Tier 불변 DTO `ProcessRow`/`ProcessDetail`/`SystemSummary`, 인터페이스 `IProcessFeed`/`IProcessDetailProvider`, Enum, 안전 정책)
  - `src/ClearTask.Windows/**` (저부하 Win32 수집기, CPU/RAM 측정, 경로·부모 PID·SCM 서비스 조회, 오프라인 Authenticode 검증, 안전 종료 제어)
  - `src/ClearTask.ProcessDb/**` (`data/process-db/**` 스키마 검증·로딩·매칭·캐싱 엔진)
  - `tests/**` (코어 엔진, 매칭, 안전 등급 판정, 종료 정책 단위·통합·성능 테스트)
  - `.github/workflows/**` (빌드, 테스트, 프로세스 DB 검증 CI)
- **주요 책임**:
  - 코어/백엔드와 WPF UI가 깔끔하게 분리되도록 2-Tier DTO 계약 구현 (ViewModel은 `ClearTask.Core` 계약만 참조)
  - 저부하 Windows 프로세스 수집기 구현 (`NtQuerySystemInformation`, `PDH`, `GetProcessMemoryInfo`, `EnumServicesStatusExW` 등)
  - 프로세스 메타데이터 검증 구현 (`ProcessIdentity(PID + CreationTimeUtcFileTime)`, 실행 경로 Glob, 오프라인 `Authenticode` 서명, 부모 PID, 커맨드라인 파싱 및 캐싱)
  - `data/process-db/schema.json` 계약을 로드·매칭하는 로컬 판별 엔진 구현
  - 안전한 종료 흐름 구현 (`IsProcessCritical` Fail-Closed 잠금, `WM_CLOSE` 우선 시도, 응답 없을 때만 재확인 후 `TerminateProcess`, `ACCESS_DENIED`/PPL 예외 처리)
  - 빌드 검증, 정적 분석, 자동 테스트 통과 확인 후 **Antigravity 검증용 핸드오프 제공**

---

## 3. 절대 타협 불가 엔지니어링·안전 규칙 (Non-Negotiable Guardrails)

모든 구현과 데이터 작성은 [docs/POTENTIAL_ISSUES.md](./docs/POTENTIAL_ISSUES.md)의 원칙을 따릅니다.

1. **파일명 단독 매칭 금지 (악성코드 사칭 방지)**
   - `svchost.exe` 같은 시스템 프로세스 이름만으로 "안전/필수 시스템"을 판정하지 않습니다.
   - 반드시 **실행 경로 + 디지털 서명(Authenticode) + (핵심 시스템 규칙의 경우) 부모 PID**를 함께 검증하고, 불일치 시 `Mismatch` 경고와 불일치 사유를 표시합니다.
   - 오프라인 서명 검증 시 로컬 신뢰 체인과 파일 변조는 검증하되 온라인 CRL/OCSP 조회만 생략하여, 정상 서명 서드파티 앱이 대거 `Partial`로 떨어지지 않도록 **"서명 유효(오프라인/폐기 미확인)"** 상태를 정확히 구분합니다.
2. **안전 등급 통일 및 핵심 시스템 프로세스 종료 잠금**
   - 안전 등급 enum은 전 계층(DB·Core·UI)에서 **`safe` / `caution` / `discouraged` / `forbidden`** 4단계로 통일합니다. (미등록은 `null` → "정보 없음(확인 필요)")
   - `IsProcessCritical`이 참이거나 확인에 실패한 경우, 또는 `forbidden` 등급(`csrss.exe`, `lsass.exe`, `wininit.exe`, `smss.exe` 등)은 UI와 백엔드 양쪽에서 종료 동작을 차단합니다.
   - `action == "none"`인 항목은 종료 불가(`CanClose = false`)이며 `requiresConfirmation`과 모순되지 않도록 스키마와 CI에서 일관성을 검증합니다.
   - 일반 GUI 앱 종료는 반드시 `WM_CLOSE`를 먼저 시도하고, 응답 없음 시에만 사용자 재확인 후 `TerminateProcess`를 호출합니다.
3. **경량성 원칙 (리소스 역설 방지)**
   - Electron 같은 무거운 런타임 번들은 지양합니다.
   - 목표 기준: 유휴 모니터링 시 **CPU < 1~2%, RAM < 50~80MB**.
   - WMI 반복 폴링 대신 저부하 Win32 API를 사용하고, 정적 메타데이터(아이콘·서명·파일 설명)는 캐싱합니다.
4. **Local-First & 프라이버시 보호**
   - 기본 동작은 100% 오프라인으로 완결되어야 합니다.
   - 외부 API/AI 조회 기능을 추후 도입하더라도 반드시 사용자 명시적 Opt-in 후 개별 항목만 전송하며, `%USERPROFILE%` 경로 및 커맨드라인 민감 인자는 마스킹합니다.
5. **중립적이고 안심되는 UX**
   - DB에 없는 프로세스를 "바이러스/위험"으로 단정하지 않고 **"정보 없음(확인 필요)"**으로 중립 표기합니다.

---

## 4. 협업 워크플로우 및 충돌 방지 규칙

1. **작업 전 최신 동기화**
   - 작업 시작 전 항상 원격 `main`과 동기화합니다 (`git pull --rebase origin main`).
2. **브랜치 및 커밋 네이밍**
   - 기능/문서 작업은 가급적 전용 브랜치를 사용합니다.
     - Codex: `feat/codex-<topic>`, `fix/codex-<topic>`, `chore/codex-<topic>`
     - Antigravity: `docs/agy-<topic>`, `data/agy-<topic>`, `spec/agy-<topic>`
   - 커밋 메시지는 Conventional Commits 형식(`feat:`, `fix:`, `docs:`, `data:`, `test:`, `chore:`)을 사용합니다.
3. **인터페이스 계약 우선 (Contract-First)**
   - `data/process-db/schema.json` 등 두 에이전트가 공유하는 스키마/인터페이스를 바꿀 때는 변경 이유와 예시를 먼저 문서화하고 합의한 뒤 구현합니다.
4. **핸드오프(Handoff) 및 상시 검증 게이트**
   - **Codex가 완료한 모든 설계 제안, 코드 변경, 테스트 결과는 Antigravity의 검증을 거쳐 확정합니다.**
   - Codex는 작업 단위 완료 시 PR 본문 또는 `docs/HANDOFF.md`에 아래 4가지를 남겨 검증을 요청합니다.
     1. 완료한 작업 요약
     2. 변경/추가된 주요 파일 경로 및 UI 연동용 인터페이스 변경점
     3. 검증 결과 (실행한 빌드/테스트 명령어와 결과)
     4. Antigravity가 검증·확인해야 할 포인트 또는 남은 이슈

---

## 5. 로드맵 및 병렬 작업 계획

### Phase 0 — 기술 스택 및 스키마 확정 (확정 완료 · 보완 반영 중)
- **확정 스택**: `C# + .NET 10 LTS + WPF + Win32 API`
- **Codex**: `docs/CODEX_PHASE_0.md` 5개 검증 피드백 반영(2-Tier DTO, 오프라인 서명, 경로 Glob, 부모 예외, `action` 일관성)
- **Antigravity**: `data/process-db/schema.json`, `manifest.json`, 초기 프로세스 DB(`windows/`, `applications/`, `korea/`), `docs/UI_SPEC.md` 작성

### Phase 1 — MVP 코어 & UI 구현 (읽기 전용 모니터링 + 설명 표시)
- **Codex**: 솔루션/빌드 설정, `ClearTask.Core` 2-Tier DTO·안전 정책, `ClearTask.Windows` 수집기·서명·서비스 파싱, `ClearTask.ProcessDb` 로컬 매칭 엔진 및 테스트 구현
- **Antigravity**: Codex 코어 구현 검증 + `src/ClearTask.App` WPF 메인 화면·검색/필터·4단계 안전 배지·상세 패널 구현 + 프로세스 DB 확장

### Phase 2 — 안전한 작업 제어 및 요약 대시보드
- **Codex**: `WM_CLOSE` 우선 종료 / Critical 잠금 / `explorer.exe` 재시작 액션 / UAC 선택적 권한 상승 / 앱 단위 그룹화 코어 구현
- **Antigravity**: Codex 종료·권한 로직 보안 검증 + "지금 PC가 느린 이유 TOP 3" 대시보드·안전 종료 확인 모달 UI 구현 + 엣지 케이스 QA

---

## 6. 현재 활성 핸드오프 (Phase 0 마감 → Phase 1-A 착수)

- **Codex**:
  1. `chore/codex-phase-0-proposal`의 `docs/CODEX_PHASE_0.md`에 Antigravity 검증 피드백 5건 반영
  2. `feat/codex-phase-1a-core` 브랜치에서 `ClearTask.sln`, `ClearTask.Core`, `ClearTask.Windows`, 단위 테스트 구현 및 핸드오프
- **Antigravity**:
  1. `data/agy-phase-0-db-and-ui-spec` 브랜치에서 `data/process-db/schema.json` + 초기 검증 DB + `docs/UI_SPEC.md` 작성 및 검증 완료
  2. Codex `feat/codex-phase-1a-core` 검증 통과 즉시 `src/ClearTask.App` WPF UI 구현 착수
