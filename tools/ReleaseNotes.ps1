function Format-Changelog([string]$Text,[string]$Version) {
    $Text = $Text.Replace("`r`n","`n")
    if ($Text -notmatch ('(?m)^## \[' + [regex]::Escape($Version) + '\]')) { throw "Add version $Version to CHANGELOG.md before building" }
    # Hashes belong to RELEASE.md and build records, never CHANGELOG.md.
    $Text = [regex]::Replace($Text,'(?ms)^### SHA-256 · 빌드 파일\n.*?(?=^## \[|\z)','')
    $Text = [regex]::Replace($Text,'(?m)^\[(?:\d+\.\d+\.\d+|Unreleased)\]:[^\n]*\n?','')
    # A build never infers a release date; it keeps only a date written before commit/push.
    $Heading = '(?m)^## \[' + [regex]::Escape($Version) + '\][^\n]*'
    if ([regex]::Match($Text,$Heading).Value -notmatch ' - \d{4}-\d{2}-\d{2}$') { $Text = [regex]::Replace($Text,$Heading,"## [$Version] - 배포 예정") }
    $Parts = [regex]::Split($Text,'(?m)(?=^## \[\d+\.\d+\.\d+\])')
    $Preamble = $Parts[0].TrimEnd()
    $Sections = @($Parts | Select-Object -Skip 1 | ForEach-Object { [regex]::Replace($_.Trim(),'\n+---\s*$','').TrimEnd() })
    $Text = $Preamble + "`n`n" + ($Sections -join "`n`n---`n`n") + "`n`n---`n`n"
    $Versions = @([regex]::Matches($Text,'(?m)^## \[(\d+\.\d+\.\d+)\]') | ForEach-Object { $_.Groups[1].Value })
    for ($Index=0;$Index -lt $Versions.Count;$Index++) {
        $Current = $Versions[$Index]
        $Url = if ($Index+1 -lt $Versions.Count) { "https://github.com/deuxdoom/ImageUpscaler/compare/$($Versions[$Index+1])...$Current" } else { "https://github.com/deuxdoom/ImageUpscaler/releases/tag/$Current" }
        $Text += "[$Current]: $Url`n"
    }
    return $Text
}
