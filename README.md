# ClearTask *(Beta)*

**English** · [한국어 (Korean)](#한국어-korean)

> **A beginner-friendly, open-source Windows Task Manager that explains what each process does in plain language and advises whether it is safe to end.**

Windows' built-in Task Manager surfaces cryptic names like `svchost.exe`, `RuntimeBroker.exe`, and `dwm.exe` with raw numbers.  
**ClearTask** translates running processes into plain-language explanations, verifies process authenticity offline (zero telemetry, zero external network calls), and shows a clear **4-level termination safety rating** alongside **"What happens if closed"** before you take any action.

> **Beta Release (`v0.2.0-beta`)**: Launches in **English by default** with **1-click live `English ↔ 한국어` switching (`Alt+L` or `--lang ko`)**, 57-entry bilingual offline Process DB, 2-step safe close controller, native Windows 11 Light/Dark UI, and **106 automated tests**.

---

## Preview (`--mock` mode)

| Light Mode (Warm Technical Stone) | Dark Mode (Anodized Obsidian) |
|---|---|
| ![ClearTask English Light Mode](./docs/screenshots/cleartask-en-light.png) | ![ClearTask English Dark Mode](./docs/screenshots/cleartask-en-dark.png) |

---

## Key Features

1. **Real-Time Resource Monitoring & Insights**
   - Live per-process **CPU, Private Working Set Memory, and Read/Write I/O** monitoring
   - **Live 30-tick CPU telemetry ribbon** and 1-click **Top 3 resource consumers** jump list in the left navigation rail
   - Toggle between **Group by App** and **Individual Processes**, with 5 sort modes (Highest Memory, Highest CPU, Highest I/O, Safest First, Name)
2. **Plain-Language Explanations & Offline Spoofing Protection**
   - Bilingual offline Process DB (57 core Windows processes, services, common apps, and Korean banking/government security modules)
   - Never trusts filename (`.exe`) alone — cross-checks **install path globs, offline Authenticode signature/signer CN, parent process, and `svchost.exe` hosted Windows services**
   - **Zero external network requests** (100% offline), with automatic `Mismatch` alerts if a binary masquerades under a trusted name
3. **4-Level Safety Rating & 2-Step Safe Process Control**
   - **Safe**: Non-essential app or background helper; closing will not harm Windows → allows graceful close (`WM_CLOSE`)
   - **Caution**: May lose unsaved work or pause a specific feature → confirmation modal required (`explorer.exe` supports **Restart** only)
   - **Discouraged**: Impacts audio, networking, updates, or restarts immediately → locked
   - **Forbidden**: OS-critical processes (`csrss.exe`, `lsass.exe`, `dwm.exe`, Windows Critical flag) → permanently locked in both UI and backend
   - **Review (`Unknown` / Unverified)**: Fail-closed by default — unknown, draft, or `AccessDenied` entries stay locked until verified
   - Always attempts **graceful close (`WM_CLOSE`) first**, re-validates PID, creation timestamp, path, and signature right before execution, and requires a separate acknowledgement checkbox if forced termination is needed
4. **Live Language Switching, Themes & Keyboard Shortcuts**
   - **English-first default** with instant live switching to **Korean (`한국어`)** via the left rail or `Alt+L` (no restart required)
   - Live **Light / Dark theme switching** synced with the native Windows 11 DWM title bar (WCAG 2.2 AA contrast verified)
   - Shortcuts: `Ctrl+F` search · `Esc` clear search/selection · `F5` pause/resume · `Alt+D` theme · `Alt+L` language

---

## Download & Run

### Option 1: Prebuilt Binary (Recommended)
Download `ClearTask-win-x64-self-contained.zip` and `SHA256SUMS.txt` from [GitHub Releases](https://github.com/ckdtjq919-dot/clear-task/releases), extract, and run `ClearTask.exe`.  
No separate `.NET` runtime installation required (Windows 10/11 x64).

### Option 2: Build from Source (.NET 10 LTS · Windows x64)

```powershell
# Build and run all 106 automated tests
dotnet build ClearTask.sln -c Release
dotnet test ClearTask.sln -c Release

# Launch ClearTask in English (default) or Korean
dotnet run --project src/ClearTask.App -c Release
dotnet run --project src/ClearTask.App -c Release -- --lang ko

# Launch in read-only monitoring mode
dotnet run --project src/ClearTask.App -c Release -- --read-only

# Preview UI and 2-step confirmation flow with synthetic mock data
dotnet run --project src/ClearTask.App -c Release -- --mock
```

---

## Documentation & License

- [Roadmap & Future Improvements](./docs/ROADMAP.md)
- [Design System & Visual Principles](./docs/DESIGN.md)
- [WPF Frontend & UX Spec](./docs/UI_SPEC.md) · [Architecture Spec](./docs/CODEX_PHASE_0.md)
- [Potential Risks & Mitigations](./docs/POTENTIAL_ISSUES.md) · [Process DB Guide](./data/process-db/README.md)
- [Contributing](./CONTRIBUTING.md) · [Security Policy](./SECURITY.md) · [MIT License](./LICENSE)

---

## 한국어 (Korean)

[Back to English](#cleartask-beta)

> **비전문가도 한눈에 이해하고 안전하게 제어하는 오픈소스 Windows 작업 관리자 (`v0.2.0-beta`)**

Windows 기본 작업 관리자는 `svchost.exe`, `RuntimeBroker.exe`, `dwm.exe`처럼 일반 사용자가 이해하기 어려운 프로세스 이름과 숫자 위주로 정보를 제공합니다.  
**ClearTask**는 현재 실행 중인 프로세스가 **무슨 역할**로 CPU·메모리·I/O 자원을 점유하고 있는지 쉬운 언어로 번역해 주고, **지금 종료해도 안전한지 4단계 등급과 "끄면 생기는 일"**을 명확히 안내합니다.  
기본 실행 언어는 영문(English)이며, 좌측 하단 **`한국어` 버튼** 또는 단축키 **`Alt+L`**(또는 `--lang ko`)로 재시작 없이 즉시 한국어로 전환할 수 있습니다.

| 라이트 모드 (한국어) | 다크 모드 (한국어) |
|---|---|
| ![ClearTask Korean Light Mode](./docs/screenshots/cleartask-light.png) | ![ClearTask Korean Dark Mode](./docs/screenshots/cleartask-dark.png) |

### 주요 기능
1. **실시간 모니터링 및 리소스 인사이트**: 프로세스별 CPU · Private Working Set 메모리 · 읽기/쓰기 I/O 측정, 좌측 레일 실시간 30틱 CPU 추이 리본 그래프 및 자원 점유 상위 3개 원클릭 이동, 앱 단위 묶어보기/개별 보기 전환
2. **쉬운 역할 번역 & 오프라인 신원 검증**: 영문/한국어 오프라인 프로세스 DB(57개 항목) 기반 설명 제공. 파일명만 보지 않고 실행 경로·오프라인 디지털 서명·부모 프로세스·`svchost.exe` 호스팅 서비스까지 교차 검증하며 외부 네트워크 통신이 전혀 없습니다.
3. **4단계 종료 안전성 가이드 & 2단계 안전 제어**:
   - **안전 (`Safe`)**: 지금 꺼도 시스템 영향이 거의 없는 일반 앱·도우미 → 정상 종료(`WM_CLOSE`) 허용
   - **주의 (`Caution`)**: 저장 안 한 작업 유실 또는 특정 기능 중단 가능 → 영향 확인 모달 후 제한적 제어 (`explorer.exe`는 재시작 전용)
   - **비권장 (`Discouraged`)**: 오디오·네트워크·업데이트 등 주요 기능 영향 또는 자동 재실행 → 종료 잠금
   - **절대 금지 (`Forbidden`)**: 블루스크린·화면 먹통 발생 핵심/Critical 프로세스 → UI·백엔드 이중 영구 잠금
   - **확인 필요 (`Unknown` / 미검증)**: DB 미등록·권한 제한(`AccessDenied`)·초안(`draft`) 항목은 안전 우선 원칙(Fail-Closed)으로 종료 잠금
4. **접근성 & 단축키**: 라이트/다크 모드 실시간 전환(Windows 11 DWM 타이틀바 자동 연동, WCAG 2.2 AA 명암비 검증) · `Ctrl+F` 검색 · `Esc` 초기화 · `F5` 일시정지 · `Alt+D` 테마 · `Alt+L` 언어 전환

### 다운로드 및 빌드
- **실행 파일 다운로드**: [GitHub Releases](https://github.com/ckdtjq919-dot/clear-task/releases)에서 `ClearTask-win-x64-self-contained.zip`을 내려받아 압축 해제 후 `ClearTask.exe` 실행 (`.NET` 별도 설치 불필요 · Windows 10/11 x64)
- **품질 현황**: GitHub Actions Windows CI에서 전 솔루션 0 경고 빌드(`TreatWarningsAsErrors=true`) · DB 무결성 검증 · **106개 자동 테스트** 통과 · [MIT License](./LICENSE)
