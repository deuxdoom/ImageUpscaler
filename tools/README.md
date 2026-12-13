# 빌드와 검증

Windows 10/11 x64에서 .NET 8 SDK와 PowerShell 7을 사용한다. 실행기 컴파일에는 Windows의 .NET Framework 4.x C# 컴파일러가 필요하다. 저장소 루트에서 다음 명령을 실행한다.

```powershell
pwsh -NoProfile -File .\tools\Build.ps1
```

첫 빌드는 NuGet 패키지와 [의존성 목록](../build/dependencies.json)에 있는 공식 Real-ESRGAN 엔진·모델을 내려받는다. 엔진과 모델은 크기와 SHA-256을 검사한 뒤 사용한다. 폰트·아이콘은 저장소에 포함한다. [라이선스 안내](../docs/licenses.md)에서 각 구성 요소의 출처를 확인할 수 있다.

## 빌드 결과와 작업 폴더

- 결과 파일은 `dist/ImageUpscaler.exe`와 `dist/SHA256SUMS.txt`다. 실행할 때 인터넷으로 모델을 내려받지 않는다.
- 버전 원본은 [프로젝트 파일](../src/ImageUpscaler.csproj)이다. 빌드는 변경 기록의 링크와 소개 페이지를 갱신하고 로컬 릴리스 초안과 빌드 이력을 작성한다. GitHub에 파일을 전송하지 않는다.
- `Environment.ps1`은 개발용 임시 파일과 캐시를 체크아웃 안의 `.work\ImageUpscaler`에 둔다. 저장소가 드라이브 바로 아래에 있을 때는 같은 드라이브의 `temp\ImageUpscaler`를 사용한다.
- 패키징된 앱을 일반 환경에서 실행하면 설정과 런타임은 [EXE 옆 bin](../docs/portable-updates.md)에 저장된다. 개발 환경을 설정한 셸에서는 테스트용 경로가 우선한다.

## 검증

Git으로 복제한 저장소에서 빌드한 뒤 실행한다. 전체 검사는 Vulkan GPU, Windows 데스크톱 세션, Node.js 22 이상, Chrome을 사용한다. Chrome 설치 경로가 다르면 `CHROME_PATH`를 지정한다. 창 배치와 단일 인스턴스 검사는 별도 복사본을 실행한다.

```powershell
pwsh -NoProfile -File .\tools\Verify.ps1
```

| 검사 | 확인하는 내용 |
| --- | --- |
| `Test.ps1 -Portable` | 이미지 형식·실제 AI 처리, UI, 업데이트 교체 및 복구 등 3개 묶음 |
| `Test-Quality.ps1` | 반투명 PNG를 4모드·3배율로 처리해 원본 해시와 전체 픽셀의 알파 비교 |
| `Test-PortableLocation.ps1` | 임시 드라이브 문자에서 실행하고 EXE 옆 설정·임시 경로 확인 |
| `Test-SingleInstance.ps1`, `Test-WindowPlacement.ps1` | 중복 실행, 트레이 복원, 종료 확인, 마지막 위치와 모니터 변경 |
| `Test-ReleaseNotes.ps1`, `Test-PublicDocs.ps1` | 버전·날짜·태그 링크, 공개 문서와 Git에 포함된 파일 |
| `Test-Tooling.ps1` | 인수·시간 제한·오래된 보고서 무효화와 작업 경로 검사 |
| `Test-Site.mjs` | 오프라인 소개 페이지, 한·영 전환, 반응형 화면, 키보드·터치 비교, 해시 |

`Write-VerificationSummary.ps1`은 현재 빌드 뒤에 실행한 11개 묶음을 `tools/reports/verification-summary.json`으로 집계한다. UI 검사는 실제 화면으로 README의 비교 이미지를 갱신한다. 나머지 검증 파일은 Git에서 제외한다.

## 개별 작업

```powershell
. .\tools\Environment.ps1
.\tools\Test.ps1                         # 개발 빌드 검사
.\tools\Test-Quality.ps1 -InputPath (Join-Path $TaskTemp 'ui-verification\Batch alpha.png')
.\tools\Build-Site.ps1                   # 소개 페이지 생성
node tools/Build-SocialPreview.mjs        # UI 검사 후 소셜 이미지 생성
.\tools\Clean.ps1                        # 검증이 끝난 뒤 임시 산출물 정리
```

`Clean.ps1`은 작업 경계와 링크를 검사하고 NuGet·.NET CLI·개발 bin/obj 캐시를 남긴다. 소개 페이지 폰트와 샘플 제작은 [소개 페이지 원본 안내](../docs/site/README.md)를 참고한다.
