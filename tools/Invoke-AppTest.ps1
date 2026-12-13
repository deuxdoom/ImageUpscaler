function Invoke-AppTest {
    param([string]$Executable, [string[]]$Arguments, [string]$Report, [int]$TimeoutSeconds = 180)
    if ($TimeoutSeconds -lt 1) { throw 'Test timeout must be positive' }
    $Boundary = if ([IO.Path]::GetFullPath($Report).StartsWith($TaskTemp + '\', [StringComparison]::OrdinalIgnoreCase)) { $TaskTemp } else { Join-Path $ProjectRoot 'tools\reports' }
    $Report = Assert-WorkspacePath $Report $Boundary
    New-Item -ItemType Directory -Force -Path ([IO.Path]::GetDirectoryName($Report)) | Out-Null
    if (Test-Path -LiteralPath $Report) { Remove-Item -LiteralPath $Report -Force }
    $Start = [Diagnostics.ProcessStartInfo]::new($Executable)
    $Start.UseShellExecute = $false
    $Start.CreateNoWindow = $true
    $Start.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
    foreach ($Argument in $Arguments) { $Start.ArgumentList.Add($Argument) }
    $Process = [Diagnostics.Process]::Start($Start)
    try {
        if (-not $Process.WaitForExit($TimeoutSeconds * 1000)) {
            $Process.Kill($true)
            [void]$Process.WaitForExit(5000)
            throw "Verification timed out: $Executable"
        }
        if ($Process.ExitCode -ne 0) { throw "Verification exited with $($Process.ExitCode): $Executable" }
        if (-not (Test-Path -LiteralPath $Report -PathType Leaf)) { throw "Missing new verification report: $Report" }
        $Summary = Get-Content -LiteralPath $Report -Raw | ConvertFrom-Json
        if ($null -eq $Summary.Passed -or $null -eq $Summary.Failed -or $Summary.Passed -lt 1 -or $Summary.Failed -ne 0) { throw "Verification failed: $Report" }
        return $Summary
    } finally { $Process.Dispose() }
}
