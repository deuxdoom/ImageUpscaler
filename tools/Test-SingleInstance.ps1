. "$PSScriptRoot\Environment.ps1"
# Runs a copy of the portable EXE from its own temporary folder, so its single-instance scope never
# touches an ImageUpscaler the user has open. The second launch must only bring the first window back.
Add-Type -Namespace ImageUpscalerTest -Name Window -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool ShowWindow(System.IntPtr window, int command);
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool IsWindowVisible(System.IntPtr window);
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool IsIconic(System.IntPtr window);
'@
$Work = Assert-WorkspacePath (Join-Path $TaskTemp 'single-instance-verification') $TaskTemp
Remove-WorkspaceItem $Work $TaskTemp
New-Item -ItemType Directory -Force -Path (Join-Path $Work 'bin\temp') | Out-Null
$Exe = Join-Path $Work 'ImageUpscaler.exe'
Copy-Item -LiteralPath (Join-Path $ProjectRoot 'dist\ImageUpscaler.exe') -Destination $Exe
Remove-Item Env:IMAGEUPSCALER_ROOT -ErrorAction SilentlyContinue
$env:IMAGEUPSCALER_STATE = Join-Path $Work 'bin'
$env:IMAGEUPSCALER_TEMP = Join-Path $Work 'bin\temp'
# No GitHub traffic during verification.
'{"Upscaling":{"Scale":4,"Mode":"Faithful","Format":"Png","Quality":94,"OutputDirectory":null},"CheckUpdates":false,"AutoInstallUpdates":false}' |
    Set-Content -LiteralPath (Join-Path $env:IMAGEUPSCALER_STATE 'settings.json') -Encoding utf8
$Checks = [Collections.Generic.List[object]]::new()
function Check([string]$Name, [bool]$Passed, [string]$Detail = '') { $Checks.Add([ordered]@{ Name=$Name; Passed=$Passed; Detail=$Detail }) }
function Get-Apps { @(Get-CimInstance Win32_Process -Filter "Name='ImageUpscaler.App.exe'" | Where-Object { $_.ExecutablePath -like "$Work\*" -and $_.CommandLine -notlike '*--vulkan-probe*' }) }
function Get-Runs { @(Get-ChildItem -LiteralPath $env:IMAGEUPSCALER_TEMP -Directory -Filter 'run-*') }
$First = $null
try {
    $First = Start-Process -FilePath $Exe -WindowStyle Hidden -PassThru
    $Window = [IntPtr]::Zero
    for ($Deadline = [DateTime]::UtcNow.AddSeconds(60); [DateTime]::UtcNow -lt $Deadline -and $Window -eq [IntPtr]::Zero; Start-Sleep -Milliseconds 100) {
        $App = Get-Apps | Select-Object -First 1
        if ($App) { $Window = (Get-Process -Id $App.ProcessId).MainWindowHandle }
    }
    Check 'first launch shows the main window' ($Window -ne [IntPtr]::Zero)
    [void][ImageUpscalerTest.Window]::ShowWindow($Window, 0)
    Start-Sleep -Milliseconds 300
    Check 'first window hidden like the tray state' (-not [ImageUpscalerTest.Window]::IsWindowVisible($Window))
    $Watch = [Diagnostics.Stopwatch]::StartNew()
    $Second = Start-Process -FilePath $Exe -WindowStyle Hidden -PassThru
    $Exited = $Second.WaitForExit(15000); $Watch.Stop()
    Check 'second launch exits quickly with success' ($Exited -and $Second.ExitCode -eq 0 -and $Watch.Elapsed.TotalSeconds -lt 10) ("{0:N2}s, exit {1}" -f $Watch.Elapsed.TotalSeconds, $(if ($Exited) { $Second.ExitCode } else { 'running' }))
    Check 'second launch did not extract or start another app' ((Get-Runs).Count -eq 1 -and (Get-Apps).Count -eq 1) ("runs $((Get-Runs).Count), apps $((Get-Apps).Count)")
    $Restored = $false
    for ($Deadline = [DateTime]::UtcNow.AddSeconds(5); [DateTime]::UtcNow -lt $Deadline -and -not $Restored; Start-Sleep -Milliseconds 100) {
        $Restored = [ImageUpscalerTest.Window]::IsWindowVisible($Window) -and -not [ImageUpscalerTest.Window]::IsIconic($Window)
    }
    Check 'existing window is brought back' $Restored
}
finally {
    # Ending the app directly avoids the exit confirmation; the launcher then removes its run folder.
    Get-Apps | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
    if ($First) { [void]$First.WaitForExit(20000) }
}
$Cleaned = $false
for ($Deadline = [DateTime]::UtcNow.AddSeconds(10); [DateTime]::UtcNow -lt $Deadline -and -not $Cleaned; Start-Sleep -Milliseconds 200) { $Cleaned = (Get-Runs).Count -eq 0 }
Check 'launcher cleans its run folder after the app ends' $Cleaned
Remove-WorkspaceItem $Work $TaskTemp
$Report = [ordered]@{ Date=[DateTime]::UtcNow.ToString('o'); Passed=@($Checks | Where-Object Passed).Count; Failed=@($Checks | Where-Object { -not $_.Passed }).Count; Checks=$Checks }
$Report | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $ProjectRoot 'tools\reports\verification-single-instance.json') -Encoding utf8
Write-Output "Single instance: $($Report.Passed) passed / $($Report.Failed) failed"
if ($Report.Failed) { $Checks | Where-Object { -not $_.Passed } | ForEach-Object { Write-Output "  failed: $($_.Name) $($_.Detail)" }; throw 'Single-instance verification failed' }
