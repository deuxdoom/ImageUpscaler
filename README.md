<h1 align="center"><img src="docs/site/media/app-icon.png" width="42" alt=""> ImageUpscaler</h1>

<p align="center">
  <a href="https://github.com/deuxdoom/ImageUpscaler/releases/latest"><img src="https://img.shields.io/github/v/release/deuxdoom/ImageUpscaler?style=flat-square&amp;label=RELEASE&amp;logo=github&amp;logoColor=white&amp;labelColor=292637&amp;color=8962DA" alt="최신 릴리스 버전"></a>
  <a href="https://github.com/deuxdoom/ImageUpscaler/releases" title="모든 릴리스의 ImageUpscaler.exe 다운로드 합계"><img src="https://img.shields.io/github/downloads/deuxdoom/ImageUpscaler/ImageUpscaler.exe?displayAssetName=false&amp;style=flat-square&amp;label=DOWNLOADS&amp;logo=github&amp;logoColor=white&amp;labelColor=292637&amp;color=D65A9E" alt="모든 릴리스의 EXE 총 다운로드 수"></a>
  <img src="https://img.shields.io/badge/WINDOWS-10%20%2F%2011%20x64-397FC4?style=flat-square&amp;labelColor=292637" alt="Windows 10/11 64비트">
  <a href="LICENSE"><img src="https://img.shields.io/badge/LICENSE-MIT-D65A9E?style=flat-square&amp;labelColor=292637" alt="MIT License"></a>
  <img src="https://img.shields.io/badge/PORTABLE-Single%20EXE-8962DA?style=flat-square&amp;labelColor=292637" alt="단일 EXE 포터블">
  <img src="https://img.shields.io/badge/PROCESSING-Local-397FC4?style=flat-square&amp;labelColor=292637" alt="내 PC에서 이미지 처리">
</p>

<p align="center">
  <img src="https://img.shields.io/badge/LANGUAGE-C%23-8962DA?style=flat-square&amp;labelColor=292637" alt="사용 언어: C#">
  <img src="https://img.shields.io/badge/.NET-8-7455B4?style=flat-square&amp;logo=dotnet&amp;logoColor=white&amp;labelColor=292637" alt=".NET 8">
  <img src="https://img.shields.io/badge/UI-WinForms-397FC4?style=flat-square&amp;labelColor=292637" alt="UI: Windows Forms">
  <img src="https://img.shields.io/badge/RENDERING-SkiaSharp-8962DA?style=flat-square&amp;labelColor=292637" alt="렌더링: SkiaSharp">
  <img src="https://img.shields.io/badge/CODEC-Magick.NET-397FC4?style=flat-square&amp;labelColor=292637" alt="이미지 코덱: Magick.NET">
  <img src="https://img.shields.io/badge/AI-Real--ESRGAN%20NCNN%20Vulkan-7455B4?style=flat-square&amp;labelColor=292637" alt="AI 엔진: Real-ESRGAN NCNN Vulkan">
</p>

<p align="center"><strong>작은 이미지, 더 선명하게.</strong><br>사진·일러스트·투명 이미지·픽셀아트를 내 PC에서 최대 8배로 확대합니다.</p>

![ImageUpscaler](docs/site/media/app-comparison.png)

<p align="center">
  <a href="https://github.com/deuxdoom/ImageUpscaler/releases/latest/download/ImageUpscaler.exe"><img src="https://img.shields.io/badge/%EB%8B%A4%EC%9A%B4%EB%A1%9C%EB%93%9C-D65A9E?style=for-the-badge&amp;logo=github&amp;logoColor=white" alt="ImageUpscaler.exe 다운로드"></a>
  <a href="https://deuxdoom.github.io/ImageUpscaler/"><img src="https://img.shields.io/badge/%EC%86%8C%EA%B0%9C%20%ED%8E%98%EC%9D%B4%EC%A7%80-397FC4?style=for-the-badge" alt="소개 페이지: deuxdoom.github.io/ImageUpscaler/"></a>
  <a href="https://github.com/deuxdoom/ImageUpscaler/blob/main/CHANGELOG.md"><img src="https://img.shields.io/badge/%EB%B3%80%EA%B2%BD%20%EA%B8%B0%EB%A1%9D-7455B4?style=for-the-badge" alt="변경 기록"></a>
</p>

<p align="center">
  <a href="#시작하기"><img src="https://img.shields.io/badge/%EC%8B%9C%EC%9E%91%ED%95%98%EA%B8%B0-343044?style=flat-square" alt="시작하기 바로가기"></a>
  <a href="#이미지에-맞는-처리-방식"><img src="https://img.shields.io/badge/%EC%B2%98%EB%A6%AC%20%EB%B0%A9%EC%8B%9D-343044?style=flat-square" alt="처리 방식 바로가기"></a>
  <a href="#시스템-요구-사항"><img src="https://img.shields.io/badge/%EC%8B%9C%EC%8A%A4%ED%85%9C%20%EC%9A%94%EA%B5%AC%20%EC%82%AC%ED%95%AD-343044?style=flat-square" alt="시스템 요구 사항 바로가기"></a>
  <a href="#주의-사항-ai-모드와-그래픽카드"><img src="https://img.shields.io/badge/AI%C2%B7%EA%B7%B8%EB%9E%98%ED%94%BD%EC%B9%B4%EB%93%9C-343044?style=flat-square" alt="AI·그래픽카드 바로가기"></a>
  <a href="#포터블-경로"><img src="https://img.shields.io/badge/%ED%8F%AC%ED%84%B0%EB%B8%94%20%EA%B2%BD%EB%A1%9C-343044?style=flat-square" alt="포터블 경로 바로가기"></a>
  <br>
  <a href="#업데이트"><img src="https://img.shields.io/badge/%EC%97%85%EB%8D%B0%EC%9D%B4%ED%8A%B8-343044?style=flat-square" alt="업데이트 바로가기"></a>
  <a href="#받은-파일-확인"><img src="https://img.shields.io/badge/SHA--256%20%ED%99%95%EC%9D%B8-343044?style=flat-square" alt="SHA-256 확인 바로가기"></a>
  <a href="#이미지-처리-범위"><img src="https://img.shields.io/badge/%EC%9D%B4%EB%AF%B8%EC%A7%80%20%EC%B2%98%EB%A6%AC%20%EB%B2%94%EC%9C%84-343044?style=flat-square" alt="이미지 처리 범위 바로가기"></a>
  <a href="#문서"><img src="https://img.shields.io/badge/%EB%AC%B8%EC%84%9C-343044?style=flat-square" alt="문서 바로가기"></a>
</p>

<a id="introduction"></a>

## 📌 소개

Windows 10/11 64비트용 프레임리스 이미지 업스케일러입니다. 단일 EXE에 모델·코덱·런타임을 포함합니다.
PNG · JPG · WebP · AVIF, 2× · 4× · 8×, 투명도 보존, 일괄 처리와 전후 비교를 지원합니다.

[**1.0.2**](https://github.com/deuxdoom/ImageUpscaler/releases/tag/1.0.2)에서는 한 번에 500장이 넘는 이미지도 추가할 수 있습니다. 반투명 이미지의 비교 화면을 바로잡았고, 재처리를 취소해도 아직 시작하지 않은 카드에서 이전 결과를 열 수 있습니다.
이 버전부터 [앱 소스](src)와 [빌드·검증 도구](tools/README.md)를 [MIT 라이선스](LICENSE)로 공개합니다.

<a id="requirements"></a>

<a id="시스템-요구-사항"></a>

## 💻 시스템 요구 사항

- Windows 10/11 x64, EXE 옆에 `bin` 폴더를 생성할 수 있는 저장 위치.
- 사진 AI·이미지 AI: Vulkan을 지원하는 그래픽카드와 최신 그래픽 드라이버. 원본 보존·픽셀아트는 그래픽카드 없이 사용합니다.
- 이미지 처리는 로컬에서 이루어지며, 인터넷은 업데이트 확인·다운로드에 사용합니다.
- 언어: Windows 표시 언어가 한국어면 한국어로, 그 밖의 언어면 영어로 표시합니다.
  환경 변수 `IMAGEUPSCALER_LANG`을 `ko` 또는 `en`으로 지정하면 언어를 고정할 수 있습니다.

<a id="features"></a>

<a id="이미지에-맞는-처리-방식"></a>

## ✨ 주요 기능

| 모드 | 처리 | 출력 이름 예 |
|---|---|---|
| 사진 AI | Real-ESRGAN x4plus / Upscayl Standard와 동일 가중치 | `sample-photo-ai-4x.png` |
| 이미지 AI | x4plus-anime 6B / Upscayl Digital Art와 동일 가중치 | `sample-image-ai-4x.png` |
| 원본 보존 | 선형 색공간 Lanczos | `sample-faithful-4x.png` |
| 픽셀아트 | 정수 배율 Nearest neighbor | `sample-pixel-art-4x.png` |

중복 이름은 `sample-image-ai-4x-2.png`, `…-3.png`로 번호를 붙입니다.
AI 모드는 그래픽카드(Vulkan)를 사용합니다. 원본 보존과 픽셀아트는 그래픽카드 없이 동작합니다. 아래 [주의 사항](#주의-사항-ai-모드와-그래픽카드)을 먼저 확인하세요.
AI는 실제 4× 추론 후 2×는 축소하고, 8×는 2× 결과에 4× 처리를 한 번 더 적용합니다. 실패를 보간 결과로 대체하지 않습니다.
8×는 결과가 4,800만 픽셀 이하여야 하므로 약 75만 픽셀(예: 1000 × 750) 이하의 이미지에 사용할 수 있습니다.

<a id="usage"></a>

<a id="시작하기"></a>

## 🚀 다운로드 및 실행

1. [Windows용 EXE](https://github.com/deuxdoom/ImageUpscaler/releases/latest/download/ImageUpscaler.exe)를 내려받아 파일을 저장할 수 있는 폴더에서 실행합니다.
2. 이미지를 끌어놓고 배율·처리 방식·저장 형식을 고릅니다.
3. 업스케일을 시작하고 비교선을 움직여 결과를 확인합니다.

실행에는 `ImageUpscaler.exe` 하나만 필요합니다. 릴리스의 `SHA256SUMS.txt`는 [다운로드 파일 검증](#받은-파일-확인)에 사용하고, `Source code` 압축 파일은 직접 빌드할 때 사용합니다.
기본 결과 폴더는 EXE 옆 `output`, 다른 폴더도 선택 가능합니다. 원본과 기존 결과를 덮어쓰지 않습니다.
목록 카드의 `X`를 누르면 그 이미지만 목록에서 뺍니다. `Ctrl`+클릭·`Shift`+클릭·`Ctrl+A`로 여러 장을 선택한 뒤
상단 휴지통이나 `Delete`를 누르면 선택한 이미지만 뺍니다. 디스크의 원본·결과 파일은 지우지 않습니다.

**전체 / 선택 / 미완료**로 처리 대상을 정합니다. 미완료는 대기·실패·취소 항목만 처리합니다. 재처리를 취소해도 아직 시작하지 않은 완료 카드에서 이전 결과를 열 수 있습니다.
여러 장을 추가하는 중 **추가 중지** 또는 `Esc`를 누르면 현재 이미지까지 확인하고 멈춥니다.
처리 대상에 투명 JPG나 크기 제한에 걸리는 이미지가 있으면 **카드 보기**로 첫 문제를 찾아 저장 형식·배율·처리 방식을 바꾸세요.
처리 개수와 경과 시간이 표시되며, 한 장 이상 완료되면 실제 처리 시간을 바탕으로 예상 남은 시간을 표시합니다. 이미지마다 소요 시간이 달라 추정치는 바뀔 수 있습니다.
**결과 파일 찾기**는 선택한 이미지의 실제 저장 파일을 탐색기에서 보여 줍니다. **비교 초기화**는 비교선·확대·이동을 함께 되돌립니다.

| 키와 마우스 | 동작 |
| --- | --- |
| `Ctrl+O`, `Esc` | 파일 추가, 추가 또는 처리 중지 |
| `↑/↓`, `Shift+↑/↓` | 앞뒤 카드 이동, 범위 선택 |
| `Home/End`, `Page Up/Down` | 처음·끝으로 이동, 한 화면씩 이동 |
| `←/→`, 비교선 드래그 | 원본과 결과의 비교 위치 변경 |
| 휠, 확대 후 드래그 | 포인터를 중심으로 확대·축소, 이미지 이동 |
| `Tab`, `Shift+Tab`, `Enter`, `F11` | 버튼 이동, 역방향 이동, 실행, 창 최대화·복원 |

최소화(`_`)하면 트레이로 내려가며 알림을 표시하고, 트레이 아이콘을 더블 클릭하면 복원합니다.
처음 실행하면 화면 가운데에서 열리고, 이후에는 마지막으로 닫은 위치·크기·최대화 상태로 열립니다.
연결이 끊긴 모니터에 있던 위치라면 다시 가운데에서 엽니다.
창의 `X`를 누르면 종료할지 먼저 확인합니다. 트레이 메뉴의 종료는 바로 끝냅니다.
같은 폴더의 프로그램은 한 번만 실행됩니다. 다시 실행하면 새 창 대신 열려 있는 창(트레이에 있어도)을 앞으로 가져옵니다.
상단 버전 배지를 누르면 GitHub 저장소를 엽니다. 트레이의 GitHub 옥토콘 메뉴에서도 바로 이동할 수 있습니다.

<a id="cautions"></a>

<a id="주의-사항-ai-모드와-그래픽카드"></a>

## ⚠️ 주의 사항

### AI 모드와 그래픽카드

> [!IMPORTANT]
> **사진 AI·이미지 AI는 그래픽카드로 계산합니다.** 그래픽카드나 드라이버가 준비되지 않은 PC에서는 AI 모드가 동작하지 않습니다.
>
> 앱은 시작할 때 Vulkan을 쓸 수 있는지 자동으로 확인합니다. 쓸 수 없으면 두 AI 모드에 "그래픽카드(Vulkan)가 없어 사용할 수 없음"을
> 표시해 선택을 막고, 처리 방식을 **원본 보존**으로 바꿉니다. 드라이버를 설치한 뒤 다시 실행하면 원래 선택한 AI 모드로 돌아옵니다.

**Vulkan이란?** 그래픽카드로 계산을 처리하는 표준 기술입니다. 따로 설치하는 프로그램이 아니며, 그래픽카드 드라이버에 함께 들어 있습니다.

- **대부분의 PC는 그대로 사용할 수 있습니다.** NVIDIA GeForce GTX 600 시리즈 이후, AMD Radeon HD 7000 시리즈 이후,
  Intel 6세대 Core 이후의 내장 그래픽이라면 대체로 Vulkan을 지원합니다.
- **내 그래픽카드 확인:** `Ctrl+Shift+Esc`로 작업 관리자를 열고 **성능** 탭의 **GPU** 항목에서 이름을 확인합니다.
  GPU 항목이 없거나 이름이 "Microsoft 기본 디스플레이 어댑터"로 보이면 그래픽 드라이버가 설치되지 않은 상태입니다.
- **드라이버는 최신으로:** NVIDIA·AMD·Intel 공식 사이트에서 내 그래픽카드용 드라이버를 설치하거나 Windows 업데이트를 실행합니다.
- **동작하지 않을 수 있는 환경:** 원격 데스크톱으로 접속한 PC, 가상 머신, 아주 오래된 PC는 Vulkan을 쓰지 못할 수 있습니다.
- **처리 속도:** 내장 그래픽이나 오래된 그래픽카드는 처리 시간이 오래 걸릴 수 있습니다. 큰 이미지일수록 시간이 더 걸립니다.

AI 모드가 켜져 있는데도 "AI 처리에 실패했습니다. Vulkan GPU/드라이버를 확인하거나 원본 보존 모드를 선택해 주세요."라는 알림이 나오면
그래픽 드라이버를 업데이트한 뒤 다시 시도하세요. 그래도 안 되면 **원본 보존**이나 **픽셀아트** 모드를 사용하세요.
이 두 모드는 그래픽카드 없이 동작합니다. AI가 실패해도 다른 방식의 결과로 몰래 바꿔 저장하지 않습니다.

<a id="folders"></a>

<a id="포터블-경로"></a>

## 📁 폴더 구성

```text
ImageUpscaler.exe
bin/
  settings.json       # 배율·모드·형식·결과 폴더·업데이트 옵션·창 위치
  temp/
    run-…/            # 런타임/모델 추출, 종료 후 삭제
    job-…/            # 이미지 중간 파일, 완료/취소 후 삭제
    update-…/         # 업데이트 임시/백업/helper, 성공 후 삭제
output/               # 기본 결과 폴더
```

`bin`은 **EXE 바로 옆**에 위치합니다. 런타임·모델·코덱·폰트·라이선스를 EXE에 포함합니다.
별도 설치/런타임 다운로드는 필요하지 않습니다. 실행기는 Windows 기본 .NET Framework 4.8을 사용합니다.
EXE가 있는 폴더에 `bin`을 만들 수 있어야 합니다. 설정은 종료할 때 저장하고 손상된 JSON은 기본값으로 복구합니다.

<a id="updates"></a>

<a id="업데이트"></a>

## 🔄 업데이트

[deuxdoom/ImageUpscaler](https://github.com/deuxdoom/ImageUpscaler)의 정식 릴리스를 시작 시 확인하고 유휴 상태에서 자동 설치합니다.
상단 버튼/트레이 메뉴로 직접 확인할 수도 있습니다. GitHub asset `sha256` digest를 우선 확인하고,
없으면 같은 릴리스의 `SHA256SUMS.txt`에서 `ImageUpscaler.exe`를 읽습니다. 검증값이 없거나 다르면 교체하지 않습니다.
업데이트를 취소하면 이미지 처리가 끝난 뒤에도 다운로드가 다시 시작되지 않습니다. 다시 받으려면 **업데이트**를 누르세요.
새 앱의 시작을 확인한 뒤 이전 EXE를 삭제하고 완료창은 5초 뒤 닫힙니다. 시작에 실패하면 이전 EXE를 복구합니다.
직접 교체할 때는 [설정을 유지하며 수동 업데이트하기](docs/portable-updates.md#manual-update)를 참고하세요.
`bin/settings.json`의 `CheckUpdates`/`AutoInstallUpdates`를 `false`로 지정하면 해당 자동 동작을 끕니다.
초안과 사전 릴리스는 업데이트 대상에서 제외하며, 정식 릴리스의 `ImageUpscaler.exe`만 내려받습니다.

<a id="verification"></a>

<a id="받은-파일-확인"></a>

## 🔐 다운로드 파일 검증

[같은 릴리스](https://github.com/deuxdoom/ImageUpscaler/releases/latest)의 `ImageUpscaler.exe`와 `SHA256SUMS.txt`를 한 폴더에 저장한 뒤, 그 폴더에서 PowerShell을 열고 실행합니다.

```powershell
$expected = ((Get-Content -LiteralPath .\SHA256SUMS.txt -Raw).Trim() -split '\s+')[0]
$actual = (Get-FileHash -LiteralPath .\ImageUpscaler.exe -Algorithm SHA256).Hash
$actual -eq $expected
```

`True`가 나오면 두 값이 일치합니다. `False`가 나오면 실행을 멈추고 두 파일을 같은 릴리스에서 다시 받으세요. 직접 빌드한 EXE는 빌드 환경에 따라 해시가 달라질 수 있습니다.

<a id="processing-scope"></a>

<a id="이미지-처리-범위"></a>

## 🖼 이미지 처리 범위

PNG, JPG/JPEG, WebP, AVIF, BMP, TIF/TIFF 정지 이미지를 읽습니다. EXIF 방향과 ICC 프로필을 적용해 **8bit sRGB**로 출력합니다.
PNG·WebP는 무손실로 저장하고 AVIF는 고품질 4:4:4 설정을 사용합니다. WebP는 한 변이 16,383px를 넘으면 PNG로 바꾸거나 배율을 낮추세요.
HDR/16bit 정밀도 보존과 애니메이션/다중 페이지는 지원하지 않습니다. 투명 입력의 JPG 저장은 거부합니다.
alpha는 AI로 생성하지 않고 별도로 확대합니다. 48M 출력/내부 처리 픽셀 제한, 스테이징 검증,
큰 RGB 손상 감지, 취소 시 자식 프로세스/임시 파일 정리를 적용했습니다.
AI는 디테일을 추정하며, 손상 검사가 모든 지각적 품질 문제를 판별한다는 보장은 아닙니다.

<a id="documentation"></a>

<a id="문서"></a>

## 📚 문서

[알고리즘 안내](docs/algorithms.md) · [포터블/업데이트](docs/portable-updates.md) · [라이선스](docs/licenses.md) · [라이선스 전문](licenses)

### 소스에서 빌드하기

Windows x64에서 .NET 8 SDK와 PowerShell 7을 설치한 뒤 저장소 루트에서 실행합니다.

```powershell
pwsh -NoProfile -File .\tools\Build.ps1
```

첫 실행 시 NuGet 패키지와 공식 AI 엔진·모델을 내려받습니다. 엔진과 모델의 크기·SHA-256을 [의존성 목록](build/dependencies.json)과 대조한 뒤 `dist/ImageUpscaler.exe`를 만듭니다. [검증 절차와 개발 환경](tools/README.md)을 참고하세요.

<a id="support"></a>

## 🤝 문의 및 지원

- **버그 제보 및 기능 제안:** [GitHub Issues](https://github.com/deuxdoom/ImageUpscaler/issues)
- **버전별 변경 내용:** [변경 기록](CHANGELOG.md) · [전체 릴리스](https://github.com/deuxdoom/ImageUpscaler/releases)

<a id="license"></a>

## 📜 라이선스 및 저작권

Copyright © 2026 deuxdoom. 1.0.2부터 자체 코드와 도구에는 [MIT 라이선스](LICENSE)를 적용합니다.

### 제3자 구성 요소

외부 라이브러리·모델·글꼴·아이콘에는 각각의 라이선스가 적용됩니다. 출처는 [라이선스 안내](docs/licenses.md), 전문은 [licenses](licenses)에 정리되어 있습니다.
