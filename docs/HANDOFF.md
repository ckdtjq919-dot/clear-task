# Phase 3 프로세스 I/O 검증 요청

기준 커밋은 `origin/main`의 `afa389c`다. UI와 프로세스 DB는 변경하지 않았다.

## UI 연결

- `src/ClearTask.Core/Contracts.cs`의 `ProcessRow.DiskBytesPerSecond`는 읽기와 쓰기를 합산한 초당 바이트 수다. 생성자 마지막 매개변수이며 기본값은 `null`이다.
- Windows 프로세스 I/O에는 네트워크 등 다른 장치의 전송도 포함될 수 있다. UI에는 **읽기·쓰기 I/O**로 표시하고, TOP 3 설명에서 물리 디스크 병목으로 단정하지 않도록 검토한다.
- 첫 측정, PID 재사용, 권한 제한, 카운터 누락·감소, 유효하지 않은 시간 간격은 `null`이다. UI에서 미측정은 ‘—’로 표시하고 순위에서 제외한다. 실제 유휴 상태의 0 B/s와 구분한다.
- `src/ClearTask.Windows/SystemReader.cs`에서 x64 읽기·쓰기 카운터를 한 번에 수집한다. `WindowsProcessFeed.cs`는 동일 PID와 생성 시각의 두 샘플을 단조 시계 경과 시간으로 나눈다. 최소화에 따른 수집 간격 변경도 반영한다.

## 로컬 검증

- `dotnet build ClearTask.sln -c Release --no-restore`에서 경고와 오류가 없었다. `dotnet test ClearTask.sln -c Release --no-build --logger "console;verbosity=detailed"`에서 65개가 통과했다.
- `tests/ClearTask.Windows.Tests/CollectorTests.cs`에서 실제 파일 I/O 전송량을 GetProcessIoCounters와 비교했다. PID 재사용, 카운터 리셋, 접근 거부와 0.5초 및 5초 구간도 검증했다.
- `tests/ClearTask.Performance.Tests/PerformanceTests.cs`에서 합성 601행의 Build 중앙값은 14.50ms, 할당량 중앙값은 2,188,056바이트였다. 실제 피드 수집 5.07초 동안 5회 갱신했고 테스트 호스트의 Private Working Set 최대 증가량은 1,667,072바이트였다. 32MiB 증가 상한은 단기 회귀 감지용이다. WPF 앱 전체의 장시간 사용량은 별도로 점검한다.
- `.github/workflows/ci.yml`에서 checkout v7.0.1과 setup-dotnet v6.1.0의 Node 24 버전을 커밋 SHA로 고정했다.

## Phase 3 WPF ViewModel 회귀 테스트

- 기준 커밋은 `6173d1d`다. `ClearTask.sln`에 `tests/ClearTask.App.Tests/`를 등록했다. 앱과 DB는 변경하지 않았다.
- 창을 열지 않는 WPF STA 디스패처에서 합성 스냅샷을 공개 `StartAsync` 경로로 전달한다. 모의 컨트롤러가 1차 및 2차 요청 순서, 대상과 강제 종료 플래그를 기록한다.
- `dotnet test ClearTask.sln -c Release`로 전체 86개가 통과했다. 신규 21개는 그룹 격리와 잠금, 등급 및 자원 합산, 오래된 스냅샷 무시, 강제 종료 재확인, 필터·검색·I/O 정렬을 검증한다.
- Antigravity 검토 시 미측정과 유휴 표시 및 재확인 사유 전달을 확인한다. XAML 렌더링과 실제 대화상자 조작은 이 테스트의 범위 밖이다.
