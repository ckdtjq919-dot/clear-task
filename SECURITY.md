# 보안 정책 (Security Policy)

ClearTask는 시스템 프로세스를 분석하고 제어하는 Windows 도구이므로 **안전성과 보안 무결성**을 최우선으로 설계합니다.

---

## 핵심 보안 설계 원칙

1. **100% 오프라인 · Local-First**:
   - 기본 동작에서 실행 중인 프로세스 목록, 파일 경로, 사용자명, 커맨드라인을 외부 서버로 전송하지 않습니다.
   - Authenticode 서명 검증은 `WTD_CACHE_ONLY_URL_RETRIEVAL | WTD_REVOCATION_CHECK_NONE`으로 오프라인 실행되며 외부 네트워크 호출을 발생시키지 않습니다.
2. **파일명 단독 신뢰 금지 (사칭 방지)**:
   - 실행 파일명만 같다고 정상 시스템 프로세스로 인정하지 않습니다. 실행 경로(정규화 + 허용 루트), 디지털 서명(CN·지문·Microsoft 루트 체인), 부모 PID 및 생성 시각, SCM 서비스 매핑을 복합 검증합니다.
3. **종료 제어 Fail-Closed 원칙**:
   - UI의 `CanClose` 표시를 신뢰하지 않으며, 실행 직전 백엔드(`WindowsProcessController`)에서 `ProcessIdentity(PID + CreationTime)`, `IsProcessCritical`(실패 시 차단), 실행 파일 잠금(`imageLock`), 캐시 우회 서명 재검증, DB 정책을 다시 검증합니다.
   - 일반 GUI 앱은 반드시 `WM_CLOSE` 정상 종료를 먼저 시도하며, 강제 종료(`TerminateProcess`)는 1회용 60초 유효 확인 토큰과 명시적 2차 확인이 있을 때만 실행합니다.
   - `Caution` 또는 데이터 손실 위험(`dataLossRisk == true`) 앱은 응답 중인 창(저장 확인 창 대기 가능성)이 감지되면 강제 종료를 차단합니다.

---

## 취약점 제보 방법

보안 취약점(예: 프로세스 사칭 우회, Critical 프로세스 종료 차단 우회, 경로 탈출, 권한 상승 오용 등)을 발견하신 경우:

- 공개 이슈(Issue)에 악용 방법을 바로 올리지 마시고, GitHub 저장소의 **Security → Report a vulnerability (Private Vulnerability Reporting)** 기능을 통해 비공개로 제보해 주세요.
- 재현 환경(Windows 빌드, 권한 수준), 영향 범위, 가능하면 최소 재현 절차를 함께 적어 주시면 빠르게 확인하고 패치하겠습니다.

---

## 면책 안내

ClearTask는 [MIT License](./LICENSE)에 따라 "있는 그대로(AS-IS)" 제공됩니다. 프로세스 종료 전 저장하지 않은 작업물은 항상 먼저 저장해 주세요.
