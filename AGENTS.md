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

### 🟣 Antigravity — 아키텍트 · 기획/문서 · 프로세스 DB · 리뷰어
- **주 담당 경로**:
  - `README.md`, `AGENTS.md`, `docs/**` (기획, 아키텍처 스펙, ADR, 리스크 분석, 사용자 가이드)
  - `data/process-db/**` (프로세스 설명 DB JSON 스키마, Windows 기본 프로세스·인기 앱·한국 보안 프로그램 큐레이션 데이터, 안전 등급 정책)
  - UI/UX 카피라이팅 및 비전문가 친화적 문구 설계
- **주요 책임**:
  - 프로세스 DB 스키마(`schema.json`) 및 안전 등급 판정 규칙 정의
  - Codex가 구현한 코드의 **보안·안전성·UX 관점 리뷰** (사칭 검증 누락, 위험 종료 로직, 프라이버시 이슈 점검)
  - GitHub 이슈·PR 정리, 릴리즈 노트 및 오픈소스 문서 관리

### 🟢 Codex — 코어 구현 · Windows 시스템 API · 빌드/테스트
- **주 담당 경로**:
  - `src/**` (애플리케이션 코어, Windows API 연동, UI 구현, 프로세스 매칭 엔진)
  - `tests/**` (단위 테스트, 매칭/안전등급 판정 테스트, 모킹 테스트)
  - `.github/workflows/**`, 빌드 설정 파일 (`Cargo.toml`, `*.csproj`, `package.json` 등)
- **주요 책임**:
  - 프로젝트 스캐폴딩 및 저부하 Windows 프로세스 수집기 구현 (`NtQuerySystemInformation`, `PDH`, `GetProcessMemoryInfo`, SCM 서비스 매핑 등)
  - 프로세스 메타데이터 검증 구현 (실행 경로, `Authenticode` 디지털 서명, 부모 PID, 커맨드라인 파싱 및 PID+생성시각 기반 캐싱)
  - Antigravity가 정의한 `data/process-db/**` 스키마를 로드·매칭하는 로컬 판별 엔진 구현
  - 안전한 종료 흐름 구현 (`IsProcessCritical` 잠금, `WM_CLOSE` 우선 시도, 응답 없을 때만 확인 후 `TerminateProcess`, `ACCESS_DENIED`/PPL 예외 처리)
  - 빌드 검증, 정적 분석, 자동 테스트 통과 확인

---

## 3. 절대 타협 불가 엔지니어링·안전 규칙 (Non-Negotiable Guardrails)

모든 구현과 데이터 작성은 [docs/POTENTIAL_ISSUES.md](./docs/POTENTIAL_ISSUES.md)의 원칙을 따릅니다.

1. **파일명 단독 매칭 금지 (악성코드 사칭 방지)**
   - `svchost.exe` 같은 시스템 프로세스 이름만으로 "안전/필수 시스템"을 판정하지 않습니다.
   - 반드시 **실행 경로 + 디지털 서명(Authenticode) + 부모 PID**를 함께 검증하고, 불일치 시 경고 상태로 표시합니다.
2. **핵심 시스템 프로세스 종료 잠금**
   - `IsProcessCritical`이 참이거나 🔴 절대 금지 등급 프로세스(`csrss.exe`, `lsass.exe`, `wininit.exe`, `smss.exe` 등)는 UI와 백엔드 양쪽에서 종료 동작을 차단합니다.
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
4. **핸드오프(Handoff) 기록**
   - 큰 단위 작업 완료 시 PR 본문 또는 `docs/HANDOFF.md`에 아래 4가지를 짧게 남깁니다.
     1. 완료한 작업 요약
     2. 변경/추가된 주요 파일 경로
     3. 검증 결과 (실행한 빌드/테스트 명령어와 결과)
     4. 다음 에이전트가 이어서 할 일 또는 확인 요청 사항

---

## 5. 로드맵 및 병렬 작업 계획

### Phase 0 — 기술 스택 및 스키마 확정 (현재 단계)
- **Codex**: Windows 경량 앱 기술 스택 비교 및 1안 추천 (`C# WinUI 3 / WPF` vs `Rust + Tauri`), 폴더 구조 및 개발 환경 요구사항 제안
- **Antigravity**: 사용자 확정 후 `data/process-db/schema.json` 스키마 설계 + 초기 프로세스 DB(Windows 기본 + 한국 보안/런처 주요 항목) 초안 작성

### Phase 1 — MVP 코어 구현 (읽기 전용 모니터링 + 설명 표시)
- **Codex**: 프로세스 열거, CPU/RAM 측정, 경로·서명·서비스(`svchost`) 파싱, 로컬 DB 매칭 엔진, 기본 목록 UI 구현
- **Antigravity**: DB 확장, 4단계 안전 등급 및 "끄면 생기는 일" 한국어 카피 검수, UX/보안 리뷰

### Phase 2 — 안전한 작업 제어 및 요약 대시보드
- **Codex**: `WM_CLOSE` 우선 종료 / Critical 잠금 / `explorer.exe` 재시작 액션 / UAC 선택적 권한 상승 / 앱 단위 그룹화 구현
- **Antigravity**: "지금 PC가 느린 이유 TOP 3" 요약 규칙 설계, 엣지 케이스 QA 시나리오 작성 및 테스트 검증

---

## 6. Codex를 위한 첫 번째 핸드오프 (Start Here)

> **Codex에게**: 이 파일(`AGENTS.md`)과 `README.md`, `docs/POTENTIAL_ISSUES.md`를 읽었다면 아래 1단계부터 시작해 주세요. (사용자 승인 전까지 대규모 스캐폴딩 코드는 아직 커밋하지 말고 제안부터 공유합니다.)

1. **기술 스택 추천안 작성**:
   - Windows 10/11 환경에서 Win32 API 접근성, 경량성(RAM < 80MB), 유지보수성, 오픈소스 기여 용이성 기준으로 **`C# (.NET 8 / WPF 또는 WinUI 3)`** vs **`Rust + Tauri`**(또는 더 나은 대안) 중 추천안 1개와 근거를 제시해 주세요.
2. **초기 디렉토리 구조 및 모듈 경계 제안**:
   - 위 추천 스택 기준으로 `src/`, `tests/`, `data/process-db/`가 어떻게 연결될지 간단한 트리 구조로 제안해 주세요.
3. **Antigravity에 필요한 인터페이스 요구사항 전달**:
   - 프로세스 매칭 엔진을 구현할 때 `data/process-db/schema.json`에 꼭 들어가야 할 필드(예: 경로 glob/정규식, 서명자 CN, 서비스명 매칭 키 등)가 있다면 함께 제안해 주세요.
