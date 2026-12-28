# ClearTask

> **비전문가도 한눈에 이해하고 안전하게 제어하는 오픈소스 Windows 작업 관리자**

Windows 기본 작업 관리자는 `svchost.exe`, `RuntimeBroker.exe`, `dwm.exe`처럼 일반 사용자가 이해하기 어려운 프로세스 이름과 숫자 위주로 정보를 제공합니다.  
**ClearTask**는 현재 어떤 프로세스가 **무슨 역할**로 시스템 자원(CPU, 메모리, 디스크, 네트워크, GPU)을 점유하고 있는지 쉬운 언어로 번역해 주고, **지금 작업 중지(종료)해도 안전한지** 명확한 기준과 예상 결과를 안내하는 것을 목표로 합니다.

---

## 핵심 목표 (Planned Features)

1. **실시간 리소스 모니터링**
   - CPU, RAM, 디스크, 네트워크, GPU 점유율을 앱 단위 및 개별 프로세스 단위로 확인
   - "지금 PC가 느린 이유 TOP 3" 형태의 사용자 친화적 요약 제공
2. **쉬운 역할 번역 (Process Explanation)**
   - 기술적 실행 파일명 대신 일반인이 이해할 수 있는 역할 설명 제공
   - `svchost.exe` 같은 호스트 프로세스 내부의 실제 Windows 서비스까지 식별
   - 은행·관공서 보안 프로그램, 게임 런처 등 백그라운드 상주 프로그램 특화 안내
3. **4단계 종료 안전성 가이드 (Safe-to-Kill Rating)**
   - 🟢 **안전**: 지금 종료해도 시스템에 문제 없음 (앱만 닫힘 / 백그라운드 도우미 종료)
   - 🟡 **주의**: 저장하지 않은 작업 유실 또는 특정 앱 기능 중단 가능
   - 🟠 **비권장**: 보안·오디오·네트워크 등 주요 기능 영향 또는 즉시 자동 재실행됨
   - 🔴 **절대 금지**: 종료 시 화면 먹통·블루스크린 발생 (종료 버튼 잠금 처리)
   - 모든 항목에 **"끄면 생기는 일"** 한 줄 예고 제공

---

## 문서

- [발생 가능한 문제점 및 기술·기획적 리스크 정리](./docs/POTENTIAL_ISSUES.md)
- [Phase 0 기술 스택 및 아키텍처 설계서](./docs/CODEX_PHASE_0.md)
- [WPF 프론트엔드 & UX 설계서](./docs/UI_SPEC.md)
- [멀티 에이전트 협업 가이드](./AGENTS.md)
- [로컬 프로세스 DB 가이드](./data/process-db/README.md)

---

## 빌드 및 실행 (.NET 10 LTS · Windows x64)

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

## 프로젝트 상태

**MVP 코어 + 오프라인 프로세스 DB(57개 항목) + 안전 제어 컨트롤러 + WPF 프론트엔드 UI**가 `main`에 통합되었으며, GitHub Actions Windows CI에서 자동 빌드·테스트·DB 무결성 검증을 수행합니다.

---

## 라이선스

이 프로젝트는 [MIT License](./LICENSE)를 따릅니다.
