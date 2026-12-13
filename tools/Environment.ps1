$ErrorActionPreference = 'Stop'
$ProjectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$Parent = [IO.Path]::GetDirectoryName($ProjectRoot)
# A checkout at the drive root uses a sibling temp directory. Nested clones have their own cache.
$Scratch = if ($Parent -eq [IO.Path]::GetPathRoot($ProjectRoot)) { Join-Path $Parent 'temp' } else { Join-Path $ProjectRoot '.work' }
$TaskTemp = Join-Path $Scratch 'ImageUpscaler'
. "$PSScriptRoot\WorkspacePaths.ps1"
[void](Assert-WorkspacePath $TaskTemp $Scratch)
[void](Assert-WorkspacePath (Join-Path $ProjectRoot 'tools') $ProjectRoot)
New-Item -ItemType Directory -Force -Path $TaskTemp | Out-Null
$env:TEMP = $TaskTemp
$env:TMP = $TaskTemp
$env:TMPDIR = $TaskTemp
$env:IMAGEUPSCALER_TEMP = $TaskTemp
$env:IMAGEUPSCALER_STATE = Join-Path $TaskTemp 'state'
$env:DOTNET_CLI_HOME = Join-Path $TaskTemp 'dotnet'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'
$env:NUGET_PACKAGES = Join-Path $TaskTemp 'nuget\packages'
$env:NUGET_HTTP_CACHE_PATH = Join-Path $TaskTemp 'nuget\http'
$env:NUGET_PLUGINS_CACHE_PATH = Join-Path $TaskTemp 'nuget\plugins'
$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = Join-Path $TaskTemp 'bundle'
$env:PYTHONDONTWRITEBYTECODE = '1'
$env:PIP_CACHE_DIR = Join-Path $TaskTemp 'pip'
$env:npm_config_cache = Join-Path $TaskTemp 'npm'
$env:APPDATA = Join-Path $TaskTemp 'appdata'
$env:LOCALAPPDATA = Join-Path $TaskTemp 'localappdata'
New-Item -ItemType Directory -Force -Path $env:APPDATA,$env:LOCALAPPDATA | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $ProjectRoot 'tools\reports'),(Join-Path $ProjectRoot 'build') | Out-Null
