. "$PSScriptRoot\Environment.ps1"
$Reports = @('verification-portable.json','verification-ui-portable.json','verification-updater-portable.json','verification-quality.json','verification-location.json','verification-release-notes.json','verification-site.json','verification-tooling.json','verification-public-docs.json','verification-single-instance.json','verification-window-placement.json')
$Manifest = Get-Content -LiteralPath "$ProjectRoot\build\build-manifest.json" -Raw | ConvertFrom-Json
$BuildTime = [DateTime]::Parse($Manifest.BuiltAtUtc).ToUniversalTime()
$Sha = (Get-FileHash -LiteralPath "$ProjectRoot\dist\ImageUpscaler.exe" -Algorithm SHA256).Hash
if ($Sha -ne $Manifest.Sha256) { throw 'EXE and build manifest differ' }
$Results = foreach ($Name in $Reports) {
    $Path = Join-Path "$ProjectRoot\tools\reports" $Name
    if ((Get-Item -LiteralPath $Path).LastWriteTimeUtc -lt $BuildTime) { throw "Stale verification: $Name" }
    $Report = Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json
    if ($Report.Failed -ne 0 -or $Report.Passed -lt 1) { throw "Failed verification: $Name" }
    [pscustomobject]@{ Report="tools/reports/$Name"; Passed=$Report.Passed; Failed=$Report.Failed }
}
$SourceFiles = Get-ChildItem "$ProjectRoot\src","$ProjectRoot\tools","$ProjectRoot\docs\site" -Recurse -File | Where-Object { $_.Extension -in '.cs','.ps1','.py','.mjs','.js','.css','.html' -and $_.FullName -notmatch '\\(obj|bin)\\' }
$LineCounts = $SourceFiles | ForEach-Object { [pscustomobject]@{ Path=$_.FullName.Substring($ProjectRoot.Length+1).Replace('\','/'); Lines=(Get-Content -LiteralPath $_.FullName).Count } }
$Maximum = $LineCounts | Sort-Object Lines -Descending | Select-Object -First 1
if ($Maximum.Lines -ge 1000) { throw "Source exceeds line limit: $($Maximum.Path)" }
$Quality = Get-Content -LiteralPath "$ProjectRoot\tools\reports\verification-quality.json" -Raw | ConvertFrom-Json
$Alpha = ($Quality.Checks | Where-Object { $null -ne $_.AlphaMaximumError } | Measure-Object AlphaMaximumError -Maximum).Maximum
$Summary = [ordered]@{
    VerifiedAtUtc=[DateTime]::UtcNow.ToString('o'); Version=$Manifest.Version; Exe=$Manifest.PortableFile; SizeBytes=$Manifest.SizeBytes; Sha256=$Sha
    Passed=($Results | Measure-Object Passed -Sum).Sum; Failed=0; Suites=@($Results)
    Quality=[ordered]@{ SourceUnchanged=$Quality.SourceUnchanged; AlphaMaximumError=$Alpha }
    SourceLimit=[ordered]@{ Files=$SourceFiles.Count; MaximumFile=$Maximum.Path; MaximumLines=$Maximum.Lines; LimitExclusive=1000 }
}
$Summary | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$ProjectRoot\tools\reports\verification-summary.json" -Encoding utf8
Write-Output "$($Summary.Passed) checks passed; maximum source $($Maximum.Lines) lines; v$($Manifest.Version) SHA-256 $Sha"
