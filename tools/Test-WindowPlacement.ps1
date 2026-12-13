. "$PSScriptRoot\Environment.ps1"
# Real EXE copy in its own temporary folder: first run centered, X + confirm saves the place,
# the next run reopens there, and a place on a missing monitor falls back to the center.
Add-Type -Namespace ImageUpscalerTest -Name Placement -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern System.IntPtr SetProcessDpiAwarenessContext(System.IntPtr value);
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool GetWindowRect(System.IntPtr window, out Rect rect);
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool SetWindowPos(System.IntPtr window, System.IntPtr after, int x, int y, int width, int height, uint flags);
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool PostMessage(System.IntPtr window, int message, System.IntPtr wParam, System.IntPtr lParam);
[System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] public static extern System.IntPtr FindWindow(string className, string title);
'@
# Per-monitor aware like the app, so window, screen and saved coordinates are all physical pixels.
[void][ImageUpscalerTest.Placement]::SetProcessDpiAwarenessContext([IntPtr]-4)
Add-Type -AssemblyName System.Windows.Forms
$Work = Assert-WorkspacePath (Join-Path $TaskTemp 'window-placement-verification') $TaskTemp
Remove-WorkspaceItem $Work $TaskTemp
New-Item -ItemType Directory -Force -Path (Join-Path $Work 'bin\temp') | Out-Null
$Exe = Join-Path $Work 'ImageUpscaler.exe'
Copy-Item -LiteralPath (Join-Path $ProjectRoot 'dist\ImageUpscaler.exe') -Destination $Exe
Remove-Item Env:IMAGEUPSCALER_ROOT -ErrorAction SilentlyContinue
$env:IMAGEUPSCALER_STATE = Join-Path $Work 'bin'
$env:IMAGEUPSCALER_TEMP = Join-Path $Work 'bin\temp'
$env:IMAGEUPSCALER_LANG = 'en'
$SettingsPath = Join-Path $env:IMAGEUPSCALER_STATE 'settings.json'
function Write-Settings([string]$Window) {
    # Updates stay off, so verification never contacts GitHub.
    "{`"Upscaling`":{`"Scale`":4,`"Mode`":`"Faithful`",`"Format`":`"Png`",`"Quality`":94,`"OutputDirectory`":null},`"CheckUpdates`":false,`"AutoInstallUpdates`":false$Window}" | Set-Content -LiteralPath $SettingsPath -Encoding utf8
}
function Get-Apps { @(Get-CimInstance Win32_Process -Filter "Name='ImageUpscaler.App.exe'" | Where-Object { $_.ExecutablePath -like "$Work\*" -and $_.CommandLine -notlike '*--vulkan-probe*' }) }
function Start-App {
    $Launcher = Start-Process -FilePath $Exe -WindowStyle Hidden -PassThru; $Window = [IntPtr]::Zero
    for ($Deadline = [DateTime]::UtcNow.AddSeconds(60); [DateTime]::UtcNow -lt $Deadline -and $Window -eq [IntPtr]::Zero; Start-Sleep -Milliseconds 100) {
        $App = Get-Apps | Select-Object -First 1
        if ($App) { $Window = (Get-Process -Id $App.ProcessId).MainWindowHandle }
    }
    if ($Window -eq [IntPtr]::Zero) { throw 'Main window did not appear' }
    Start-Sleep -Milliseconds 500
    [pscustomobject]@{ Launcher=$Launcher; Window=$Window }
}
function Get-Bounds([IntPtr]$Window) { $Rect = [ImageUpscalerTest.Placement+Rect]::new(); [void][ImageUpscalerTest.Placement]::GetWindowRect($Window, [ref]$Rect); [Drawing.Rectangle]::FromLTRB($Rect.Left, $Rect.Top, $Rect.Right, $Rect.Bottom) }
function Test-Centered([IntPtr]$Window) {
    $Bounds = Get-Bounds $Window; $Area = [Windows.Forms.Screen]::FromHandle($Window).WorkingArea
    [Math]::Abs(($Bounds.Left + $Bounds.Right) / 2 - ($Area.Left + $Area.Right) / 2) -le 2 -and [Math]::Abs(($Bounds.Top + $Bounds.Bottom) / 2 - ($Area.Top + $Area.Bottom) / 2) -le 2
}
function Close-WithConfirmation($App) {
    # SC_CLOSE is the close path of Alt+F4 and the taskbar; a bare WM_CLOSE counts as Task Manager and does not ask.
    [void][ImageUpscalerTest.Placement]::PostMessage($App.Window, 0x0112, [IntPtr]0xF060, [IntPtr]::Zero)
    $Dialog = [IntPtr]::Zero
    for ($Deadline = [DateTime]::UtcNow.AddSeconds(10); [DateTime]::UtcNow -lt $Deadline -and $Dialog -eq [IntPtr]::Zero; Start-Sleep -Milliseconds 100) { $Dialog = [ImageUpscalerTest.Placement]::FindWindow([NullString]::Value, 'Quit ImageUpscaler?') }
    if ($Dialog -eq [IntPtr]::Zero) { return $false }
    [void][ImageUpscalerTest.Placement]::PostMessage($Dialog, 0x0100, [IntPtr]0x0D, [IntPtr]::Zero)
    return $App.Launcher.WaitForExit(20000)
}
$Checks = [Collections.Generic.List[object]]::new()
function Check([string]$Name, [bool]$Passed, [string]$Detail = '') { $Checks.Add([ordered]@{ Name=$Name; Passed=$Passed; Detail=$Detail }) }
try {
    Write-Settings ''
    $App = Start-App
    Check 'first run starts centered on its monitor' (Test-Centered $App.Window) ((Get-Bounds $App.Window).ToString())
    $Area = [Windows.Forms.Screen]::FromHandle($App.Window).WorkingArea
    $Target = [Drawing.Point]::new($Area.Left + 140, $Area.Top + 96)
    [void][ImageUpscalerTest.Placement]::SetWindowPos($App.Window, [IntPtr]::Zero, $Target.X, $Target.Y, 0, 0, 0x0015)
    Start-Sleep -Milliseconds 400
    $Moved = Get-Bounds $App.Window
    Check 'window moved for the test' ($Moved.Location -eq $Target) $Moved.ToString()
    Check 'X asks first and Enter quits' (Close-WithConfirmation $App)
    $Saved = (Get-Content -LiteralPath $SettingsPath -Raw | ConvertFrom-Json).Window
    Check 'last place saved on exit' ($Saved.X -eq $Target.X -and $Saved.Y -eq $Target.Y -and $Saved.Width -eq $Moved.Width -and -not $Saved.Maximized) ($Saved | ConvertTo-Json -Compress)
    $App = Start-App
    $Reopened = Get-Bounds $App.Window
    Check 'next run reopens at the last place' ($Reopened.Location -eq $Target -and $Reopened.Size -eq $Moved.Size) $Reopened.ToString()
    Check 'second exit also confirms' (Close-WithConfirmation $App)
    Write-Settings ',"Window":{"X":-30000,"Y":-30000,"Width":1260,"Height":820,"Maximized":false}'
    $App = Start-App
    Check 'place on a missing monitor falls back to the center' (Test-Centered $App.Window) ((Get-Bounds $App.Window).ToString())
}
catch { Check 'window placement run' $false $_.Exception.Message }
finally {
    Get-Apps | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
    Start-Sleep -Seconds 1
    Remove-Item Env:IMAGEUPSCALER_LANG -ErrorAction SilentlyContinue
}
for ($Deadline = [DateTime]::UtcNow.AddSeconds(10); [DateTime]::UtcNow -lt $Deadline -and @(Get-ChildItem -LiteralPath $env:IMAGEUPSCALER_TEMP -Directory -Filter 'run-*').Count; Start-Sleep -Milliseconds 200) { }
Remove-WorkspaceItem $Work $TaskTemp
$Report = [ordered]@{ Date=[DateTime]::UtcNow.ToString('o'); Passed=@($Checks | Where-Object Passed).Count; Failed=@($Checks | Where-Object { -not $_.Passed }).Count; Checks=$Checks }
$Report | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $ProjectRoot 'tools\reports\verification-window-placement.json') -Encoding utf8
Write-Output "Window placement: $($Report.Passed) passed / $($Report.Failed) failed"
if ($Report.Failed) { $Checks | Where-Object { -not $_.Passed } | ForEach-Object { Write-Output "  failed: $($_.Name) $($_.Detail)" }; throw 'Window placement verification failed' }
