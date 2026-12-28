## 변경 요약

- 무엇을 변경했고 왜 필요한지 간단히 적어 주세요.

## 변경 영역

- [ ] 코어 / Windows API (`ClearTask.Core`, `ClearTask.Windows`, `ClearTask.ProcessDb`)
- [ ] WPF 프론트엔드 / UI (`ClearTask.App`)
- [ ] 프로세스 설명 DB (`data/process-db/**`)
- [ ] 문서 / CI (`docs/**`, `.github/**`)

## 검증 체크리스트

- [ ] `dotnet build ClearTask.sln -c Release` 경고 0건 통과
- [ ] `dotnet test ClearTask.sln -c Release` (DB 무결성·성능 테스트 포함) 통과
- [ ] 파일명 단독 매칭 금지 / `IsProcessCritical` Fail-Closed / Local-First 프라이버시 원칙 준수
- [ ] (DB 변경 시) 실제 Windows 환경에서 경로·Authenticode 서명자 CN 확인 완료 (미확인 항목은 `draft` + `lastVerified: null` 표기)
