# ClearTask Process DB

`data/process-db/`는 ClearTask가 로컬에서 100% 오프라인으로 프로세스의 역할과 종료 안전 등급을 판별하기 위해 사용하는 선언형 JSON 데이터베이스입니다.

## 파일 구조

- `schema.json` — JSON Schema Draft 2020-12 기반 검증 규칙
- `manifest.json` — 스키마·데이터 버전, 허용 환경 변수, 데이터셋 로딩 순서
- `windows/system.json` — Windows 핵심·시스템·보안 프로세스 (실환경 검증 완료)
- `windows/services.json` — `svchost.exe` 호스트 내부 Windows SCM 서비스 (실환경 검증 완료)
- `applications/common.json` — 대표 브라우저·메신저·게임 런처 (실환경 검증 완료)
- `korea/banking-security.json` — 한국 금융·관공서 보안 모듈 (`draft` 항목 포함)

## `verified` vs `draft` 정책

- **`verified`**: 실제 Windows 환경에서 실행 경로, Authenticode 서명자 CN, (서비스의 경우) SCM 내부 이름을 직접 확인하고 `lastVerified` 날짜를 기록한 항목입니다.
- **`draft`**: 흔히 쓰이는 프로그램이지만 현재 개발 PC에 설치되어 있지 않아 실제 바이너리 서명 CN·정확한 경로를 아직 실측 검증하지 못한 초안입니다 (`lastVerified: null`). 판별 엔진은 `draft` 항목에 대해 `Verified` 신원 확정이나 자동 종료 허용을 부여하지 않습니다.

## 새 항목 검증 방법 (PowerShell)

```powershell
# 실행 파일의 Authenticode 서명 상태와 서명자(CN) 확인
Get-AuthenticodeSignature -FilePath "C:\Path\To\App.exe" | Format-List Status, SignerCertificate

# Windows 서비스 내부 이름(Name) 확인
Get-Service -Name "wuauserv" | Format-List Name, DisplayName, StartType
```
