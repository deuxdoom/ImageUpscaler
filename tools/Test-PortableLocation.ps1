. "$PSScriptRoot\Environment.ps1"
. "$PSScriptRoot\Invoke-AppTest.ps1"
$LocationWork = Assert-WorkspacePath (Join-Path $TaskTemp 'drive-verification') $TaskTemp
New-Item -ItemType Directory -Force -Path $LocationWork | Out-Null
$Letter = @('R','S','T','U','V','W') | Where-Object { -not (Test-Path "${_}:\") } | Select-Object -First 1
if (-not $Letter) { throw 'No unused drive letter for portable test' }
$Mapped = $false
try {
    Copy-Item -LiteralPath "$ProjectRoot\dist\ImageUpscaler.exe" -Destination $LocationWork
    & subst "${Letter}:" $LocationWork
    if ($LASTEXITCODE -ne 0) { throw 'Drive mapping failed' }
    $Mapped = $true
    $env:IMAGEUPSCALER_TEST_DRIVE = "${Letter}:\"
    Remove-Item Env:IMAGEUPSCALER_ROOT,Env:IMAGEUPSCALER_TEMP,Env:IMAGEUPSCALER_STATE -ErrorAction SilentlyContinue
    $Report = Join-Path $LocationWork 'verification-location.json'
    $Summary = Invoke-AppTest "${Letter}:\ImageUpscaler.exe" @('--portable-smoke') $Report
    Copy-Item -LiteralPath $Report -Destination "$ProjectRoot\tools\reports\verification-location.json"
    if (Get-ChildItem -LiteralPath "$LocationWork\bin\temp" -Directory | Where-Object { $_.Name -match '^(run|job)-' }) { throw 'Portable temporary directory leaked' }
    Write-Output "Portable on ${Letter}: $($Summary.Passed) passed, bin beside EXE"
}
finally {
    Remove-Item Env:IMAGEUPSCALER_TEST_DRIVE -ErrorAction SilentlyContinue
    if ($Mapped) { & subst "${Letter}:" /D }
    . "$PSScriptRoot\Environment.ps1"
    Remove-WorkspaceItem $LocationWork $TaskTemp
}
