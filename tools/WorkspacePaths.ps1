function Assert-WorkspacePath([string]$Path, [string]$Boundary) {
    $Full = [IO.Path]::GetFullPath($Path).TrimEnd([IO.Path]::DirectorySeparatorChar)
    $Root = [IO.Path]::GetFullPath($Boundary).TrimEnd([IO.Path]::DirectorySeparatorChar)
    if ($Root.Length -lt [IO.Path]::GetPathRoot($Boundary).Length -or
        -not $Full.StartsWith($Root + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "Unsafe workspace path: $Full" }
    $Current = $Full
    while ($Current) {
        if ((Test-Path -LiteralPath $Current) -and ((Get-Item -LiteralPath $Current -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Workspace refuses link: $Current" }
        $Current = [IO.Path]::GetDirectoryName($Current)
    }
    return $Full
}

function Remove-WorkspaceItem([string]$Path, [string]$Boundary) {
    $Full = Assert-WorkspacePath $Path $Boundary
    if (-not (Test-Path -LiteralPath $Full)) { return }
    $Linked = Get-ChildItem -LiteralPath $Full -Recurse -Force -ErrorAction Stop | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint } | Select-Object -First 1
    if ($Linked) { throw "Cleanup refuses linked content: $($Linked.FullName)" }
    Remove-Item -LiteralPath $Full -Recurse -Force
}
