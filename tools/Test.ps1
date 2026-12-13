param([switch]$Portable)
. "$PSScriptRoot\Environment.ps1"
. "$PSScriptRoot\Invoke-AppTest.ps1"
$env:IMAGEUPSCALER_ROOT = $ProjectRoot
if ($Portable) {
    $Executable = Join-Path $ProjectRoot 'dist\ImageUpscaler.exe'
    $Suffix = '-portable'
} else {
    $Executable = Join-Path $TaskTemp 'bin\net8.0-windows\win-x64\ImageUpscaler.App.exe'
    $Suffix = ''
}
foreach ($Mode in @('--self-test','--ui-smoke','--updater-test')) {
    $ReportName = switch ($Mode) { '--self-test' { "verification$Suffix.json" } '--ui-smoke' { "verification-ui$Suffix.json" } '--updater-test' { "verification-updater$Suffix.json" } }
    $Report = Join-Path $ProjectRoot "tools\reports\$ReportName"
    $Summary = Invoke-AppTest $Executable @($Mode,$Report) $Report
    Write-Output "$ReportName : $($Summary.Passed) passed / $($Summary.Failed) failed"
}
if (Get-ChildItem -LiteralPath $TaskTemp -Directory | Where-Object { $_.Name -match '^(run|job)-' }) { throw 'Execution temporary directory leaked' }
$LongFiles = Get-ChildItem "$ProjectRoot\src","$ProjectRoot\tools" -Recurse -File | Where-Object { $_.Extension -in '.cs','.ps1' } | Where-Object { (Get-Content -LiteralPath $_.FullName).Count -ge 1000 }
if ($LongFiles) { throw "Source line limit exceeded: $($LongFiles.FullName)" }
