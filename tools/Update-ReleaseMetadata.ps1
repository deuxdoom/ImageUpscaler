param([Parameter(Mandatory=$true)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version)
. "$PSScriptRoot\Environment.ps1"
$Exe = Join-Path $ProjectRoot 'dist\ImageUpscaler.exe'
$Sha256 = (Get-FileHash -LiteralPath $Exe -Algorithm SHA256).Hash.ToUpperInvariant()
if ((Get-Item -LiteralPath $Exe).VersionInfo.FileVersion -ne "$Version.0") { throw 'EXE version does not match project version' }
$Utf8 = [Text.UTF8Encoding]::new($false)
. "$PSScriptRoot\ReleaseNotes.ps1"
$ChangelogPath = Join-Path $ProjectRoot 'CHANGELOG.md'
$Changelog = Get-Content -LiteralPath $ChangelogPath -Raw
$Changelog = Format-Changelog $Changelog $Version
[IO.File]::WriteAllText($ChangelogPath,$Changelog,$Utf8)
$ReleasePath = Join-Path $ProjectRoot 'RELEASE.md'
$Release = if (Test-Path -LiteralPath $ReleasePath) {
    Get-Content -LiteralPath $ReleasePath -Raw
} else {
    # A source checkout has no local release draft.
    @'
## 🚀 What's New in 0.0.0

### ✨ 새 기능

이번 버전의 개선 사항은 변경 기록에서 확인할 수 있습니다.

---

**🔐 SHA-256** `ImageUpscaler.exe`
```text
```

**🔍 Full Changelog** [CHANGELOG.md](https://github.com/deuxdoom/ImageUpscaler/blob/0.0.0/CHANGELOG.md)
'@
}
$Release = [regex]::Replace($Release,'(?m)^## 🚀 What''s New in \d+\.\d+\.\d+',"## 🚀 What's New in $Version")
$Release = [regex]::Replace($Release,'(?s)(\*\*🔐 SHA-256\*\* `ImageUpscaler\.exe`\s*```(?:text)?\s*).*?(```)',('${1}' + $Sha256 + "`n" + '${2}'))
$Release = [regex]::Replace($Release,'/blob/v?\d+\.\d+\.\d+/CHANGELOG\.md',"/blob/$Version/CHANGELOG.md")
if (-not $Release.Contains($Sha256)) { throw 'RELEASE.md is missing its SHA-256 block' }
[IO.File]::WriteAllText($ReleasePath,$Release,$Utf8)
$HistoryPath = Join-Path $ProjectRoot 'build\releases.json'
$Builds = @()
if (Test-Path -LiteralPath $HistoryPath) { $Builds = @((Get-Content -LiteralPath $HistoryPath -Raw | ConvertFrom-Json).builds) }
$Entry = [ordered]@{version=$Version;builtAtUtc=[DateTime]::UtcNow.ToString('o');file='ImageUpscaler.exe';sizeBytes=(Get-Item -LiteralPath $Exe).Length;sha256=$Sha256;status='local-build'}
# Same-version rebuilds also retain earlier hashes; published tags are not created here.
if (-not ($Builds | Where-Object { $_.version -eq $Version -and $_.sha256 -eq $Sha256 })) { $Builds += $Entry }
[IO.File]::WriteAllText($HistoryPath,([ordered]@{schemaVersion=1;builds=$Builds} | ConvertTo-Json -Depth 6),$Utf8)
Write-Output "Release metadata: v$Version / SHA-256 $Sha256"
