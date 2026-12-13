param([Parameter(Mandatory=$true)][string]$InputPath,[string]$CorruptPath,[switch]$Development)
. "$PSScriptRoot\Environment.ps1"
. "$PSScriptRoot\Invoke-AppTest.ps1"
$env:IMAGEUPSCALER_ROOT = $ProjectRoot
$Executable = if ($Development) { Join-Path $TaskTemp 'bin\net8.0-windows\win-x64\ImageUpscaler.App.exe' } else { Join-Path $ProjectRoot 'dist\ImageUpscaler.exe' }
$Report = Join-Path $ProjectRoot 'tools\reports\verification-quality.json'
$InputPath = (Resolve-Path -LiteralPath $InputPath).Path
$Arguments = @('--quality-test',$InputPath,$Report)
if ($CorruptPath) { $Arguments += (Resolve-Path -LiteralPath $CorruptPath).Path }
$Summary = Invoke-AppTest $Executable $Arguments $Report
Write-Output "quality: $($Summary.Passed) passed / $($Summary.Failed) failed; source unchanged: $($Summary.SourceUnchanged)"
if (-not $Summary.SourceUnchanged) { throw 'Quality verification failed' }
