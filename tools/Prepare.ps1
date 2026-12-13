. "$PSScriptRoot\Environment.ps1"
# Fonts, icons and license texts are in Git. Only fetch the pinned engine and model files.
$Catalog = Get-Content -LiteralPath "$ProjectRoot\build\dependencies.json" -Raw | ConvertFrom-Json
$Missing = $Catalog.binaryFiles | Where-Object { -not (Test-Path -LiteralPath (Join-Path $ProjectRoot $_.path) -PathType Leaf) }
foreach ($Group in ($Missing | Group-Object source)) {
    if ($Group.Name -notmatch '^https://github\.com/xinntao/Real-ESRGAN(-ncnn-vulkan)?/releases/download/[^/]+/[^/]+\.zip$') {
        throw 'Unexpected dependency download source'
    }
    $Archive = Assert-WorkspacePath (Join-Path $TaskTemp ("download-" + [Guid]::NewGuid().ToString('N') + '.zip')) $TaskTemp
    try {
        Invoke-WebRequest -Uri $Group.Name -OutFile $Archive -TimeoutSec 300
        $Zip = [IO.Compression.ZipFile]::OpenRead($Archive)
        try {
            foreach ($Item in $Group.Group) {
                $Target = Assert-WorkspacePath (Join-Path $ProjectRoot $Item.path) (Join-Path $ProjectRoot 'vendor\realesrgan')
                $Name = [IO.Path]::GetFileName($Target)
                $Entries = @($Zip.Entries | Where-Object { $_.Name -ceq $Name -and $_.Length -eq $Item.size })
                if ($Entries.Count -ne 1) { throw "Missing or ambiguous archive entry: $Name" }
                $Stage = Assert-WorkspacePath (Join-Path $TaskTemp ([Guid]::NewGuid().ToString('N') + '.part')) $TaskTemp
                try {
                    [IO.Compression.ZipFileExtensions]::ExtractToFile($Entries[0], $Stage)
                    if ((Get-FileHash -LiteralPath $Stage -Algorithm SHA256).Hash -ne $Item.sha256) { throw "Checksum mismatch: $Name" }
                    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Target))
                    [IO.File]::Move($Stage, $Target)
                } finally { Remove-WorkspaceItem $Stage $TaskTemp }
            }
        } finally { $Zip.Dispose() }
    } finally { Remove-WorkspaceItem $Archive $TaskTemp }
}
