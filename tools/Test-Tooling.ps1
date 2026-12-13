. "$PSScriptRoot\Environment.ps1"
. "$PSScriptRoot\Invoke-AppTest.ps1"
$Work = Assert-WorkspacePath (Join-Path $TaskTemp 'tooling-verification') $TaskTemp
Remove-WorkspaceItem $Work $TaskTemp
New-Item -ItemType Directory -Force -Path $Work | Out-Null
$Script = Join-Path $Work 'fixture with spaces.ps1'
$Report = Join-Path $Work 'report with spaces.json'
@'
param([string]$Mode, [string]$Report)
if ($Mode -eq 'delay') { Start-Sleep -Seconds 30; exit }
if ($Mode -eq 'missing') { exit }
@{ Passed=1; Failed=0 } | ConvertTo-Json | Set-Content -LiteralPath $Report
if ($Mode -eq 'failed-exit') { exit 3 }
'@ | Set-Content -LiteralPath $Script -Encoding utf8
$Executable = Join-Path $PSHOME 'pwsh.exe'
$Checks = [Collections.Generic.List[object]]::new()
function Check-Tool([string]$Name, [scriptblock]$Action) {
    try { & $Action; $Checks.Add([ordered]@{Name=$Name;Passed=$true}) }
    catch { $Checks.Add([ordered]@{Name=$Name;Passed=$false;Detail=$_.Exception.Message}) }
}
function Expect-Rejection([scriptblock]$Action, [string]$Message) {
    $Rejected = $false
    try { & $Action | Out-Null } catch { $Rejected = $_.Exception.Message.Contains($Message) }
    if (-not $Rejected) { throw "Expected rejection: $Message" }
}
try {
    Check-Tool 'process arguments preserve paths with spaces' {
        $Result = Invoke-AppTest $Executable @('-NoProfile','-File',$Script,'success',$Report) $Report 10
        if ($Result.Passed -ne 1) { throw 'Wrong report' }
    }
    Check-Tool 'stale report removed before missing-report failure' {
        Expect-Rejection { Invoke-AppTest $Executable @('-NoProfile','-File',$Script,'missing',$Report) $Report 10 } 'Missing new'
        if (Test-Path -LiteralPath $Report) { throw 'Stale report retained' }
    }
    Check-Tool 'nonzero process exit rejects an otherwise passing report' {
        Expect-Rejection { Invoke-AppTest $Executable @('-NoProfile','-File',$Script,'failed-exit',$Report) $Report 10 } 'exited with 3'
    }
    Check-Tool 'timeout terminates the owned process' {
        Expect-Rejection { Invoke-AppTest $Executable @('-NoProfile','-File',$Script,'delay',$Report) $Report 1 } 'timed out'
    }
    Check-Tool 'filesystem boundary blocks root, siblings and parent paths' {
        foreach ($Path in @($TaskTemp, "$TaskTemp-other", (Join-Path $TaskTemp '..\outside'))) {
            Expect-Rejection { Assert-WorkspacePath $Path $TaskTemp } 'Unsafe workspace'
        }
    }
    Check-Tool 'trim refuses paths outside task temporary root' {
        Expect-Rejection { & "$PSScriptRoot\Trim-Publish.ps1" -Publish $ProjectRoot } 'Unsafe workspace'
    }
    $Summary = [ordered]@{Date=[DateTime]::UtcNow.ToString('o');Passed=@($Checks | Where-Object Passed).Count;Failed=@($Checks | Where-Object { -not $_.Passed }).Count;Checks=@($Checks.ToArray())}
    $Summary | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$ProjectRoot\tools\reports\verification-tooling.json" -Encoding utf8
    if ($Summary.Failed) { throw 'Tooling verification failed' }
    Write-Output "Tooling: $($Summary.Passed) passed"
} finally { Remove-WorkspaceItem $Work $TaskTemp }
