. "$PSScriptRoot\Environment.ps1"
$Tracked = @(git -C $ProjectRoot ls-files)
if ($LASTEXITCODE -ne 0 -or $Tracked.Count -eq 0) { throw 'A Git checkout is required for the publication audit.' }
$Allowed = @(
    'README\.md|CHANGELOG\.md|LICENSE|\.gitignore|\.gitattributes|Directory\.Build\.props|NuGet\.Config',
    'build/dependencies\.json|licenses/[^/]+\.txt',
    'src/(?:ImageUpscaler\.csproj|packages\.lock\.json|Platform/app\.manifest|(?:\w+/)*[\w.]+\.cs)',
    'assets/(?:icons/[\w-]+\.svg|branding/(?:app\.ico|(?:app-icon|logo)\.(?:png|svg))|fonts/Pretendard-(?:Regular|SemiBold)\.otf)',
    'tools/(?:[^/]+\.(?:ps1|mjs)|README\.md|Prepare-SiteFonts\.py|social-preview\.html|Testing/[\w.]+\.cs)',
    'docs/(?:README\.md|algorithms\.md|licenses\.md|portable-updates\.md|index\.html|site/(?:README\.md|[\w.-]+\.(?:html|css|js)|fonts/[\w-]+\.woff2|media/[\w-]+\.(?:png|webp|json)))'
) -join '|'
$Unexpected = @($Tracked | Where-Object { $_ -notmatch "^($Allowed)$" })
$Ignored = @(git -C $ProjectRoot ls-files --cached --ignored --exclude-standard)
$Required = @('src/Program.cs','src/ImageUpscaler.csproj','src/packages.lock.json','Directory.Build.props','NuGet.Config',
    'tools/Build.ps1','tools/Prepare.ps1','tools/Testing/SelfTests.cs','build/dependencies.json','LICENSE',
    'assets/branding/app-icon.svg','assets/fonts/Pretendard-Regular.otf','docs/index.html','licenses/Pretendard-OFL.txt')
$Absent = @($Required | Where-Object { $_ -notin $Tracked })
$Missing = @()
$Docs = @($Tracked | Where-Object { $_ -like '*.md' })
foreach ($Path in $Docs) {
    $File = Get-Item -LiteralPath (Join-Path $ProjectRoot $Path)
    foreach ($Match in [regex]::Matches((Get-Content -LiteralPath $File.FullName -Raw), '\[[^\]]*\]\(([^)]+)\)')) {
        $Link = $Match.Groups[1].Value.Trim('<','>')
        if ($Link -match '^(https?://|mailto:|#|data:)') { continue }
        $Target = [IO.Path]::GetFullPath((Join-Path $File.DirectoryName ($Link.Split('#')[0])))
        $Relative = [IO.Path]::GetRelativePath($ProjectRoot, $Target).Replace('\','/').TrimEnd('/')
        if (-not (Test-Path -LiteralPath $Target) -or
            ($Relative -cnotin $Tracked -and -not ($Tracked -clike "$Relative/*"))) { $Missing += "$Path -> $Link" }
    }
}
$Leaks = @()
foreach ($Path in @('dist/ImageUpscaler.exe','vendor/model.bin','build/releases.json','build/build-manifest.json',
        'tools/reports/verification.json','tools/reports/report.png','docs/research.md','local-notes.md','README.md.origin')) {
    git -C $ProjectRoot check-ignore --no-index -q -- $Path
    if ($LASTEXITCODE -ne 0) { $Leaks += $Path }
}
$Checks = @(
    [ordered]@{Name='public Markdown links resolve in Git';Passed=($Missing.Count -eq 0);Detail=$Missing}
    [ordered]@{Name='source checkout includes project, assets, license and tools';Passed=($Absent.Count -eq 0);Detail=$Absent}
    [ordered]@{Name='tracked paths are in the source distribution';Passed=($Unexpected.Count -eq 0);Detail=$Unexpected}
    [ordered]@{Name='ignored files are not tracked';Passed=($Ignored.Count -eq 0);Detail=$Ignored}
    [ordered]@{Name='local notes, binaries and generated reports stay out';Passed=($Leaks.Count -eq 0);Detail=$Leaks}
)
$Summary = [ordered]@{Date=[DateTime]::UtcNow.ToString('o');MarkdownFiles=$Docs.Count;Tracked=$Tracked.Count;Passed=@($Checks | Where-Object Passed).Count;Failed=@($Checks | Where-Object { -not $_.Passed }).Count;Checks=$Checks}
$Summary | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$ProjectRoot\tools\reports\verification-public-docs.json" -Encoding utf8
if ($Summary.Failed) { throw 'Public documentation verification failed' }
Write-Output "Public docs: $($Summary.Passed) passed, $($Docs.Count) Markdown files"
