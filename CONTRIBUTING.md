# ClearTask 기여 가이드 (Contributing)

ClearTask는 비전문가도 이해하고 안전하게 제어할 수 있는 오픈소스 Windows 작업 관리자입니다.  
코드 기여뿐만 아니라 **프로세스 설명 DB(`data/process-db/`) 추가·검증**과 **한국어 UX 문구 개선**도 대환영입니다.

---

## 1. 개발 환경 요구사항

- **OS**: Windows 11 x64 (권장)
- **SDK**: `.NET 10 SDK (x64)` (`global.json` 기준)
- **빌드 & 테스트**:
  ```powershell
  dotnet restore ClearTask.sln
  dotnet build ClearTask.sln -c Release --no-restore
  dotnet test ClearTask.sln -c Release --no-build
  ```
- 모든 프로젝트는 `<Nullable>enable</Nullable>` 및 `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`가 적용됩니다.

---

## 2. 프로세스 설명 DB 기여 방법 (`data/process-db/`)

ClearTask의 핵심 가치는 **"정확하고 안전한 쉬운 설명"**입니다.  
새 프로세스나 한국 보안 모듈을 추가할 때는 아래 원칙을 지켜 주세요.

1. **선언형 JSON만 허용**: `data/process-db/schema.json`(JSON Schema Draft 2020-12)을 통과해야 합니다.
2. **경로 화이트리스트 준수**:
   - 허용 루트: `%SystemRoot%`, `%ProgramFiles%`, `%ProgramFiles(x86)%`, `%ProgramData%`, `%LocalAppData%`, `%AppData%`
   - 디렉터리 이름 안의 단일 `*`(예: `app-*`, `Platform\*`)만 허용하며 `**`, `..`, `\Downloads\`, 파일명 와일드카드(`*.exe`)는 금지합니다.
3. **실환경 서명 검증 (`verified` vs `draft`)**:
   - 실제 Windows PC에서 아래 PowerShell 명령으로 경로와 Authenticode 서명자 CN을 직접 확인한 항목만 `verificationStatus: "verified"`와 `lastVerified: "YYYY-MM-DD"`를 기록합니다.
   ```powershell
   Get-AuthenticodeSignature -FilePath "C:\Path\To\App.exe" | Format-List Status, SignerCertificate
   Get-Service -Name "wuauserv" | Format-List Name, DisplayName, StartType
   ```
   - 실측하지 못한 초안은 `verificationStatus: "draft"`, `lastVerified: null`로 제출해야 합니다.
4. **안전 등급 일관성**:
   - `forbidden`은 반드시 `action: "none"`, `requiresConfirmation: false`
   - `action: "none"`은 반드시 `requiresConfirmation: false`
   - 실행 가능한 `caution`은 반드시 `requiresConfirmation: true`
   - 비전문가가 바로 이해할 수 있는 한국어 `description.ko`와 **"끄면 생기는 일"(`safety.impact.ko`)**을 꼭 작성해 주세요.

---

## 3. 커밋 및 PR 규칙

- 커밋 메시지는 Conventional Commits 형식(`feat:`, `fix:`, `docs:`, `data:`, `test:`, `chore:`)을 사용합니다.
- 모든 PR은 GitHub Actions `ClearTask CI`(`windows-latest` Release 빌드 + DB 무결성 + 전체 단위·성능 테스트) 통과를 필수로 합니다.
- 보안·종료 로직 변경 시 실제 시스템 프로세스를 종료하는 테스트를 작성하지 말고, 모의 객체 또는 `ClearTask.TestWindow`를 사용해 주세요.
