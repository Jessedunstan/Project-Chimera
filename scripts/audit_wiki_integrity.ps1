# scripts/audit_wiki_integrity.ps1
# Comprehensive Living Wiki Link-Integrity, Cross-Reference & Encoding Auditor
# Enforces Zero Broken Links, Zero Mojibake, and Zero Missing References across all 64 wiki pages.

[CmdletBinding()]
param()

$repoRoot = Split-Path -Parent $PSScriptRoot
$wikiDir = Join-Path $repoRoot "wiki"
$failures = 0
$totalLinksChecked = 0
$totalImagesChecked = 0
$totalPagesChecked = 0

Write-Host "=================================================================" -ForegroundColor Cyan
Write-Host " Project Chimera: Living Wiki Link & Reference Integrity Auditor " -ForegroundColor Cyan
Write-Host " Scanning directory: wiki/                                      " -ForegroundColor Cyan
Write-Host "=================================================================" -ForegroundColor Cyan

$mdFiles = Get-ChildItem -Path $wikiDir -Filter "*.md" -Recurse

foreach ($file in $mdFiles) {
    $totalPagesChecked++
    $filePath = $file.FullName
    $relPath = $file.FullName.Substring($repoRoot.Length + 1).Replace("\", "/")
    $content = [System.IO.File]::ReadAllText($filePath, [System.Text.Encoding]::UTF8)

    # 1. Mojibake / Corrupted Encoding Check
    if ($content -match "â€|Ã©|Ã|ï¿½|\uFFFD") {
        Write-Host "  [FAIL] Mojibake or corrupted encoding in: $relPath" -ForegroundColor Red
        $failures++
    }

    # 2. Markdown File Links [label](target)
    $linkMatches = [regex]::Matches($content, '\[([^\]]+)\]\(([^)]+)\)')
    foreach ($m in $linkMatches) {
        $target = $m.Groups[2].Value.Trim()
        
        # Skip external web URLs and pure in-page anchors
        if ($target.StartsWith("http://") -or $target.StartsWith("https://") -or $target.StartsWith("#") -or $target.StartsWith("mailto:")) {
            continue
        }

        # Strip fragment if present
        $cleanTarget = $target
        if ($target.Contains("#")) {
            $cleanTarget = $target.Substring(0, $target.IndexOf("#"))
        }

        if ([string]::IsNullOrWhiteSpace($cleanTarget)) {
            continue
        }

        # Remove file:/// prefix if used
        if ($cleanTarget.StartsWith("file:///")) {
            $cleanTarget = $cleanTarget.Substring(8).Replace("/", "\")
        }

        # Resolve relative target
        $targetPath = if ([System.IO.Path]::IsPathRooted($cleanTarget)) {
            $cleanTarget
        } else {
            Join-Path $file.DirectoryName $cleanTarget
        }

        $targetPath = [System.IO.Path]::GetFullPath($targetPath)
        $totalLinksChecked++

        if (-not (Test-Path $targetPath)) {
            Write-Host "  [FAIL] Broken link in $relPath : Target '$target' does not exist on disk." -ForegroundColor Red
            Write-Host "         Resolved path: $targetPath" -ForegroundColor DarkRed
            $failures++
        }
    }

    # 3. Markdown Images ![alt](target)
    $imgMatches = [regex]::Matches($content, '!\[([^\]]*)\]\(([^)]+)\)')
    foreach ($im in $imgMatches) {
        $target = $im.Groups[2].Value.Trim()
        if ($target.StartsWith("http://") -or $target.StartsWith("https://")) {
            continue
        }

        $cleanTarget = $target
        if ($target.Contains("#")) {
            $cleanTarget = $target.Substring(0, $target.IndexOf("#"))
        }
        if ([string]::IsNullOrWhiteSpace($cleanTarget)) {
            continue
        }
        if ($cleanTarget.StartsWith("file:///")) {
            $cleanTarget = $cleanTarget.Substring(8).Replace("/", "\")
        }

        $targetPath = if ([System.IO.Path]::IsPathRooted($cleanTarget)) {
            $cleanTarget
        } else {
            Join-Path $file.DirectoryName $cleanTarget
        }

        $targetPath = [System.IO.Path]::GetFullPath($targetPath)
        $totalImagesChecked++

        if (-not (Test-Path $targetPath)) {
            Write-Host "  [FAIL] Broken image reference in $relPath : Target '$target' does not exist on disk." -ForegroundColor Red
            $failures++
        }
    }
}

Write-Host "`nAudited $totalPagesChecked wiki pages:" -ForegroundColor Gray
Write-Host "  Total Links Checked:  $totalLinksChecked" -ForegroundColor Gray
Write-Host "  Total Images Checked: $totalImagesChecked" -ForegroundColor Gray

if ($failures -gt 0) {
    Write-Error "Wiki integrity audit failed with $failures error(s)."
    exit 1
}

Write-Host "[PASS] Living Wiki link and reference integrity verified with 0 errors!" -ForegroundColor Green
exit 0
