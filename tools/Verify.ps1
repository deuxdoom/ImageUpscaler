. "$PSScriptRoot\Environment.ps1"
. "$PSScriptRoot\Invoke-AppTest.ps1"
$Reports = Join-Path $ProjectRoot 'tools\reports'
$PowerShell = Join-Path $PSHOME 'pwsh.exe'

# Each script has its own environment. The app-based suites use Invoke-AppTest internally.
& "$PSScriptRoot\Test.ps1" -Portable
& "$PSScriptRoot\Test-Quality.ps1" -InputPath (Join-Path $TaskTemp 'ui-verification\Batch alpha.png')
& "$PSScriptRoot\Test-PortableLocation.ps1"
foreach ($Name in 'ReleaseNotes','Tooling','PublicDocs','SingleInstance','WindowPlacement') {
    $Slug = ($Name -creplace '([a-z])([A-Z])','$1-$2').ToLowerInvariant()
    $Report = Join-Path $Reports "verification-$Slug.json"
    $Summary = Invoke-AppTest $PowerShell @('-NoProfile','-File',"$PSScriptRoot\Test-$Name.ps1") $Report 240
    Write-Output "$Name passed $($Summary.Passed)"
}
$Node = (Get-Command node -CommandType Application | Select-Object -First 1).Source
$Site = Invoke-AppTest $Node @("$PSScriptRoot\Test-Site.mjs") (Join-Path $Reports 'verification-site.json') 150
Write-Output "Site passed $($Site.Passed)"
& "$PSScriptRoot\Write-VerificationSummary.ps1"
