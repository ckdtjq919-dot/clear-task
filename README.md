# ClearTask

> **비전문가도 한눈에 이해하고 안전하게 제어하는 오픈소스 Windows 작업 관리자**

Windows 기본 작업 관리자는 `svchost.exe`, `RuntimeBroker.exe`, `dwm.exe`처럼 일반 사용자가 이해하기 어려운 프로세스 이름과 숫자 위주로 정보를 제공합니다.  
**ClearTask**는 현재 실행 중인 프로세스가 **무슨 역할**로 CPU·메모리·I/O 자원을 점유하고 있는지 쉬운 한국어/영어로 번역해 주고, **지금 종료해도 안전한지 4단계 등급과 "끄면 생기는 일"**을 명확히 안내합니다.

---

## 화면 미리보기 (`--mock` 모드)

| 라이트 모드 (Warm Technical Stone) | 다크 모드 (Anodized Obsidian) |
|---|---|
| ![ClearTask Light Mode](./docs/screenshots/cleartask-light.png) | ![ClearTask Dark Mode](./docs/screenshots/cleartask-dark.png) |

---

## 주요 기능

1. **실시간 모니터링 및 리소스 인사이트**
   - 프로세스별 **CPU · Private Working Set 메모리 · 읽기·쓰기 I/O** 실시간 모니터링
   - 좌측 레일의 **실시간 30틱 CPU 추이 리본 그래프** 및 **자원 점유 상위 3개** 원클릭 점프
   - **앱 단위 묶어보기 / 개별 프로세스 보기** 전환 및 5종 정렬(메모리 · CPU · I/O · 정리 안전 · 이름 순)
2. **쉬운 역할 번역 & 다중 신원 검증 (사칭 방지)**
   - 오프라인 프로세스 DB(57개 핵심 Windows·서비스·일반 앱·한국 금융/관공서 보안 모듈) 기반 역할 설명
   - 파일명(`.exe`)만 보지 않고 **설치 경로 · 오프라인 디지털 서명/서명자(CN) · 부모 프로세스 · `svchost.exe` 호스팅 서비스 목록**을 교차 검증
   - 외부 네트워크 통신 0건(완전 오프라인 동작), 경로/서명 불일치(`Mismatch`) 자동 경고
3. **4단계 종료 안전성 가이드 & 2단계 안전 제어**
   - **안전 (`Safe`)**: 지금 종료해도 시스템 영향이 거의 없는 일반 앱·도우미 → 정상 종료(`WM_CLOSE`) 허용
   - **주의 (`Caution`)**: 저장 안 한 작업 유실 또는 특정 기능 일시 중단 가능 → 영향 확인 모달 후 제한적 제어 (`explorer.exe`는 재시작 전용)
   - **비권장 (`Discouraged`)**: 오디오·네트워크·업데이트 등 주요 기능 영향 또는 자동 재실행 → 종료 잠금
   - **절대 금지 (`Forbidden`)**: 블루스크린(BSOD)·화면 먹통 발생 핵심/Critical 프로세스 → UI·백엔드 이중 영구 잠금
   - **확인 필요 (`Unknown` / 미검증)**: DB 미등록·권한 제한(`AccessDenied`)·초안(`draft`) 항목은 안전 우선 원칙(Fail-Closed)으로 종료 잠금
   - 일반 종료(`WM_CLOSE`)를 우선 시도하고, 응답이 없을 때만 실행 직전 PID·생성 시각·경로·서명을 재검증한 뒤 별도 체크박스 확인을 거쳐 강제 종료
4. **접근성 & 키보드 단축키**
   - 라이트 / 다크 모드 실시간 전환(Windows 11 DWM 타이틀바 자동 동기화, WCAG 2.2 AA 명암비 검증)
   - 단축키: `Ctrl+F` 검색 포커스 · `Esc` 검색/선택 초기화 · `F5` 일시정지/재개 · `Alt+D` 다크 모드 전환

---

## 설치 및 실행

### 방법 1: 사전 빌드된 실행 파일 다운로드 (권장)
[GitHub Releases](https://github.com/ckdtjq919-dot/clear-task/releases)에서 `ClearTask-win-x64-self-contained.zip`을 내려받아 압축을 푼 뒤 `ClearTask.exe`를 실행하세요. (별도 `.NET` 런타임 설치 불필요 · Windows 10/11 x64 지원)

### 방법 2: 소스에서 직접 빌드 (.NET 10 LTS · Windows x64)

```powershell
# 솔루션 전체 빌드 및 테스트
dotnet build ClearTask.sln -c Release
dotnet test ClearTask.sln -c Release

# ClearTask 실행 (실시간 Windows 모니터링 + 안전 제어)
dotnet run --project src/ClearTask.App -c Release

# 읽기 전용 모니터링 모드로 실행
dotnet run --project src/ClearTask.App -c Release -- --read-only

# Mock 데이터로 UI 및 2단계 안전 확인 모달 미리보기
dotnet run --project src/ClearTask.App -c Release -- --mock
```

---

## 문서

- [디자인 시스템 및 시각 원칙](./docs/DESIGN.md)
- [WPF 프론트엔드 & UX 설계서](./docs/UI_SPEC.md)
- [Phase 0 기술 스택 및 아키텍처 설계서](./docs/CODEX_PHASE_0.md)
- [발생 가능한 문제점 및 기술·기획적 리스크 정리](./docs/POTENTIAL_ISSUES.md)
- [로컬 프로세스 DB 가이드](./data/process-db/README.md)
- [기여 가이드](./CONTRIBUTING.md) · [보안 정책](./SECURITY.md)

---

## 프로젝트 상태

- **빌드 & 테스트**: GitHub Actions Windows CI에서 전 솔루션 빌드(`TreatWarningsAsErrors=true`) · 프로세스 DB 무결성 검증 · 100개 자동 테스트 통과
- **오픈소스 라이선스**: [MIT License](./LICENSE)
