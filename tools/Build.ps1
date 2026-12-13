param([switch]$SkipPrepare)
. "$PSScriptRoot\Environment.ps1"
if (-not $SkipPrepare) { & "$PSScriptRoot\Prepare.ps1" | Out-Null }
& "$PSScriptRoot\Verify-Dependencies.ps1"
$Project = Join-Path $ProjectRoot 'src\ImageUpscaler.csproj'
dotnet restore $Project --configfile "$ProjectRoot\NuGet.Config" --locked-mode --verbosity minimal
if ($LASTEXITCODE -ne 0) { throw 'Restore failed' }
dotnet build $Project -c Release --no-restore --verbosity minimal
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
$env:IMAGEUPSCALER_ROOT = $ProjectRoot
$App = Join-Path $TaskTemp 'bin\net8.0-windows\win-x64\ImageUpscaler.App.exe'
$AssetProcess = Start-Process -FilePath $App -ArgumentList '--build-assets' -WindowStyle Hidden -PassThru -Wait
if ($AssetProcess.ExitCode -ne 0) { throw 'Brand asset generation failed' }
$Licenses = Join-Path $ProjectRoot 'licenses'
Copy-Item -LiteralPath "$env:NUGET_PACKAGES\magick.net-q8-x64\14.17.2\Notice.txt" -Destination "$Licenses\Magick.NET-Delegate-NOTICE.txt"
Copy-Item -LiteralPath "$env:NUGET_PACKAGES\skiasharp.nativeassets.win32\3.119.4\THIRD-PARTY-NOTICES.txt" -Destination "$Licenses\Skia-Native-NOTICES.txt"
$Publish = Join-Path $TaskTemp 'publish'
Remove-WorkspaceItem $Publish $TaskTemp
dotnet publish $Project -c Release --no-restore -o $Publish --verbosity minimal
if ($LASTEXITCODE -ne 0) { throw 'Publish failed' }
& "$PSScriptRoot\Trim-Publish.ps1" -Publish $Publish
Get-ChildItem (Join-Path $env:NUGET_PACKAGES 'microsoft.netcore.app.runtime.win-x64') -Directory | Select-Object -Last 1 | ForEach-Object {
    Get-ChildItem -LiteralPath $_.FullName -File | Where-Object { $_.Name -match 'LICENSE|THIRD-PARTY' } | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination "$Publish\licenses\DotNet-$($_.Name)" }
}
$Archive = Join-Path $TaskTemp 'payload.zip'
if (Test-Path -LiteralPath $Archive) { Remove-Item -LiteralPath $Archive }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($Publish,$Archive,[IO.Compression.CompressionLevel]::Optimal,$false)
$Dist = Join-Path $ProjectRoot 'dist'
New-Item -ItemType Directory -Force -Path $Dist | Out-Null
$Exe = Join-Path $Dist 'ImageUpscaler.exe'
$Compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$Version = ([xml](Get-Content -LiteralPath $Project -Raw)).Project.PropertyGroup.Version
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Set a stable three-part Version in the project file' }
$VersionSource = Join-Path $TaskTemp 'LauncherVersion.cs'
@"
using System.Reflection;
[assembly: AssemblyVersion("$Version.0")]
[assembly: AssemblyFileVersion("$Version.0")]
[assembly: AssemblyProduct("ImageUpscaler")]
[assembly: AssemblyDescription("Portable image upscaler")]
"@ | Set-Content -LiteralPath $VersionSource -Encoding utf8
& $Compiler /nologo /target:winexe /platform:x64 /optimize+ "/out:$Exe" "/win32icon:$ProjectRoot\assets\branding\app.ico" "/win32manifest:$ProjectRoot\src\Platform\app.manifest" /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll /reference:System.Windows.Forms.dll "/resource:$Archive,payload.zip" "$ProjectRoot\src\Launcher\PortableLauncher.cs" $VersionSource
if ($LASTEXITCODE -ne 0) { throw 'Portable launcher compilation failed' }
$Checksum = (Get-FileHash -LiteralPath $Exe -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText((Join-Path $Dist 'SHA256SUMS.txt'), "$Checksum  ImageUpscaler.exe`n", [Text.UTF8Encoding]::new($false))
$Manifest = [ordered]@{
    Date=(Get-Date).ToString('yyyy-MM-dd'); Version=$Version; BuiltAtUtc=[DateTime]::UtcNow.ToString('o')
    Runtime='net8.0-windows / win-x64 self-contained'; PortableFile='dist/ImageUpscaler.exe'
    SizeBytes=(Get-Item $Exe).Length; Sha256=(Get-FileHash -LiteralPath $Exe -Algorithm SHA256).Hash
    Files=@(Get-ChildItem "$ProjectRoot\vendor","$ProjectRoot\assets" -Recurse -File | ForEach-Object {
        [ordered]@{Path=$_.FullName.Substring($ProjectRoot.Length+1).Replace('\','/');Size=$_.Length;Sha256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash}
    })
}
$Manifest | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$ProjectRoot\build\build-manifest.json" -Encoding utf8
& "$PSScriptRoot\Update-ReleaseMetadata.ps1" -Version $Version
if (Test-Path -LiteralPath "$PSScriptRoot\Build-Site.ps1") { & "$PSScriptRoot\Build-Site.ps1" }
Write-Output "Portable EXE: $Exe ($([Math]::Round((Get-Item $Exe).Length/1MB,2)) MiB)"
