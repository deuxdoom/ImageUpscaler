. "$PSScriptRoot\Environment.ps1"
. "$PSScriptRoot\ReleaseNotes.ps1"
$Fixture = @'
# Changelog

## [1.0.2]
### Added
- New feature.

## [1.0.1] - 2026-09-30
### Fixed
- Prior change.

## [1.0.0] - 2026-09-01
### Added
- First build.
'@
$Result = Format-Changelog $Fixture '1.0.2'
$Dated = Format-Changelog $Fixture.Replace('## [1.0.2]','## [1.0.2] - 2026-10-11') '1.0.2'
$Checks = @(
    [ordered]@{Name='unpublished version is planned; earlier dates preserved';Passed=($Result.Contains('## [1.0.2] - 배포 예정') -and $Result.Contains('## [1.0.1] - 2026-09-30'))}
    [ordered]@{Name='date written before commit/push is preserved';Passed=($Dated.Contains('## [1.0.2] - 2026-10-11') -and -not $Dated.Contains('배포 예정'))}
    [ordered]@{Name='versions separated by horizontal rules';Passed=([regex]::Matches($Result,'(?m)^---$').Count -eq 3)}
    [ordered]@{Name='current and earlier compare links use adjacent versions';Passed=($Result.Contains('compare/1.0.1...1.0.2') -and $Result.Contains('compare/1.0.0...1.0.1'))}
    [ordered]@{Name='first version links its release without invented previous version';Passed=($Result.Contains('[1.0.0]: https://github.com/deuxdoom/ImageUpscaler/releases/tag/1.0.0'))}
    [ordered]@{Name='repeated formatting is stable and contains no checksum block';Passed=((Format-Changelog $Result '1.0.2') -ceq $Result -and -not $Result.Contains('SHA-256 · 빌드 파일'))}
)
$Report = [ordered]@{Passed=@($Checks | Where-Object Passed).Count;Failed=@($Checks | Where-Object { -not $_.Passed }).Count;Checks=$Checks}
$Report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$ProjectRoot\tools\reports\verification-release-notes.json" -Encoding utf8
if ($Report.Failed) { throw 'Release notes verification failed' }
Write-Output "Release notes: $($Report.Passed) passed"
