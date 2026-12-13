. "$PSScriptRoot\Environment.ps1"
$Site = Join-Path $ProjectRoot 'docs\site'
$Page = Get-Content -LiteralPath "$Site\index.template.html" -Raw
$Style = Get-Content -LiteralPath "$Site\site.css" -Raw
$Style += "`n" + (Get-Content -LiteralPath "$Site\app-demo.css" -Raw)
$Script = Get-Content -LiteralPath "$Site\site.js" -Raw
$Manifest = Get-Content -LiteralPath "$ProjectRoot\build\build-manifest.json" -Raw | ConvertFrom-Json
if ((Get-FileHash -LiteralPath "$ProjectRoot\dist\ImageUpscaler.exe" -Algorithm SHA256).Hash -ne $Manifest.Sha256) { throw 'Build manifest and EXE differ' }
function Data-Uri([string]$Path,[string]$Type) { 'data:' + $Type + ';base64,' + [Convert]::ToBase64String([IO.File]::ReadAllBytes($Path)) }
$RegularFont = Join-Path $Site 'fonts\imageupscaler-site-regular.woff2'
$SemiboldFont = Join-Path $Site 'fonts\imageupscaler-site-semibold.woff2'
if (-not (Test-Path -LiteralPath $RegularFont) -or -not (Test-Path -LiteralPath $SemiboldFont)) { throw 'Prepare site fonts with tools/Prepare-SiteFonts.py first' }
$Style = $Style.Replace('@@FONT_REGULAR_URI@@',(Data-Uri $RegularFont 'font/woff2')).Replace('@@FONT_SEMIBOLD_URI@@',(Data-Uri $SemiboldFont 'font/woff2'))
$Page = $Page.Replace('@@STYLE@@',$Style).Replace('@@SCRIPT@@',$Script)
$Resources = @{
    '@@BRAND_URI@@' = (Data-Uri "$ProjectRoot\assets\branding\app-icon.svg" 'image/svg+xml')
    '@@BEFORE_URI@@' = (Data-Uri "$Site\media\before.png" 'image/png')
    '@@AFTER_URI@@' = (Data-Uri "$Site\media\after.webp" 'image/webp')
    '@@PHOTO_BEFORE_URI@@' = (Data-Uri "$Site\media\photo-before.png" 'image/png')
    '@@PHOTO_AFTER_URI@@' = (Data-Uri "$Site\media\photo-after.webp" 'image/webp')
    '@@VERSION@@' = $Manifest.Version
    '@@SIZE_MIB@@' = ([Math]::Round($Manifest.SizeBytes/1MB,1).ToString('0.0',[Globalization.CultureInfo]::InvariantCulture))
    '@@SHA256@@' = $Manifest.Sha256
    '@@FONT_LICENSE@@' = [Net.WebUtility]::HtmlEncode((Get-Content -LiteralPath "$ProjectRoot\licenses\Pretendard-OFL.txt" -Raw))
}
foreach ($Entry in $Resources.GetEnumerator()) { $Page = $Page.Replace($Entry.Key,$Entry.Value) }
foreach ($Icon in @('sparkle','image','shield','compare','github','close')) {
    $Svg = Get-Content -LiteralPath "$ProjectRoot\assets\icons\$Icon.svg" -Raw
    $Svg = [regex]::Replace($Svg,'fill="#[0-9a-fA-F]+"','fill="currentColor"')
    $Page = $Page.Replace('@@ICON_' + $Icon.ToUpperInvariant() + '@@',$Svg)
}
if ($Page -match '@@[A-Z_]+@@') { throw "Unresolved page token: $($Matches[0])" }
[IO.File]::WriteAllText("$ProjectRoot\docs\index.html",$Page,[Text.UTF8Encoding]::new($false))
# The README uses the same icon as the offline site.
Copy-Item -LiteralPath "$ProjectRoot\assets\branding\app-icon.png" -Destination "$Site\media\app-icon.png" -Force
Write-Output "Offline page: docs/index.html ($([Math]::Round((Get-Item "$ProjectRoot\docs\index.html").Length/1KB)) KiB); resources embedded"
