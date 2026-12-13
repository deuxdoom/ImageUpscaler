. "$PSScriptRoot\Environment.ps1"
$Catalog = Get-Content -LiteralPath "$ProjectRoot\build\dependencies.json" -Raw | ConvertFrom-Json
foreach ($Entry in $Catalog.binaryFiles) {
    $File = [IO.Path]::GetFullPath((Join-Path $ProjectRoot $Entry.path))
    if (-not $File.StartsWith($ProjectRoot + '\',[StringComparison]::OrdinalIgnoreCase)) { throw 'Dependency path escapes workspace' }
    if ((Get-Item -LiteralPath $File).Length -ne $Entry.size -or (Get-FileHash -LiteralPath $File -Algorithm SHA256).Hash -ne $Entry.sha256) { throw "Dependency hash/size mismatch: $($Entry.path)" }
}
Write-Output "$($Catalog.binaryFiles.Count) native/model dependency hashes verified"
