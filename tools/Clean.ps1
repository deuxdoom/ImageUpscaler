. "$PSScriptRoot\Environment.ps1"
$Active = Get-CimInstance Win32_Process | Where-Object { $_.ExecutablePath -like "$TaskTemp\*" -and $_.Name -match '^ImageUpscaler.*\.exe$|^realesrgan-ncnn-vulkan\.exe$' }
if ($Active) { throw 'Close the task development/test app before cleaning its temporary files.' }
dotnet build-server shutdown | Out-Null
$Removed = 0
function Remove-Checked([string]$Path,[string]$Boundary) {
    $Full = Assert-WorkspacePath $Path $Boundary
    if (Test-Path -LiteralPath $Full) {
        Remove-WorkspaceItem $Full $Boundary
        $script:Removed++
    }
}
foreach ($Name in @('publish','verification','ui-verification','update-verification','drive-verification','quality-regression','realesrgan-download','site-verification','site-font-tools','social-preview','single-instance-verification','window-placement-verification','pip','MSBuildTemp','NuGetScratch','VBCSCompiler','state','appdata','localappdata')) { Remove-Checked (Join-Path $TaskTemp $Name) $TaskTemp }
Get-ChildItem -LiteralPath $TaskTemp -Directory | Where-Object { $_.Name -match '^(run|job|update)-[0-9a-f]{32}$' } | ForEach-Object { Remove-Checked $_.FullName $TaskTemp }
Get-ChildItem -LiteralPath $TaskTemp -Directory | Where-Object { $_.Name -match '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$' } | ForEach-Object { Remove-Checked $_.FullName $TaskTemp }
Get-ChildItem -LiteralPath $TaskTemp -File | Where-Object { $_.Name -match '^Microsoft\.NET\.Workload_.*\.log$|^payload\.zip$|^LauncherVersion\.cs$|^fatal-error\.txt$|^launcher-error\.txt$|^realesrgan\.zip$|^official-models\.zip$|^web-sample-source\.jpg$' } | ForEach-Object { Remove-Checked $_.FullName $TaskTemp }
$Remaining = @(Get-ChildItem -LiteralPath $TaskTemp -Force | Select-Object -ExpandProperty Name)
[ordered]@{ CompletedAtUtc=[DateTime]::UtcNow.ToString('o'); Root=$TaskTemp; RemovedEntries=$Removed; Remaining=$Remaining; Note='Retained NuGet cache, .NET CLI state and development bin/obj for incremental builds.' } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath "$ProjectRoot\tools\reports\cleanup.json" -Encoding utf8
Write-Output "Removed $Removed temporary entries. Kept NuGet cache and development bin/obj for reproducible incremental builds."
