#requires -Version 5.1
<#
.SYNOPSIS
  Mechanically applies docs/FANTASY_NAME_MAP.json across the Project Chimera repository.
  - Renames tracked files under src, tests, shaders, docs, wiki containing old stems via `git mv`.
  - Replaces PascalCase stems, camelCase stems, and slash-command verbs in file contents.
  - Preserves UTF-8 BOM (only where already present) and existing line endings.
  - Idempotent; logs every change to scratch/reskin_log.txt.
#>
[CmdletBinding()]
param(
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$mapPath = Join-Path $root 'docs/FANTASY_NAME_MAP.json'
if (-not (Test-Path -LiteralPath $mapPath)) {
    throw "Missing mapping file: $mapPath"
}

$map = Get-Content -LiteralPath $mapPath -Raw -Encoding UTF8 | ConvertFrom-Json
$stems = @($map.stems | Sort-Object { $_.old.Length } -Descending)

# Build ordered list of command mappings (longest cmdOld first)
$cmdEntries = New-Object System.Collections.Generic.List[psobject]
foreach ($s in $stems) {
    foreach ($co in @($s.cmdOld)) {
        if (-not [string]::IsNullOrWhiteSpace($co)) {
            $cmdEntries.Add([pscustomobject]@{
                Old = [string]$co
                New = [string]$s.cmdNew
            })
        }
    }
}
$cmdEntries = @($cmdEntries | Sort-Object { $_.Old.Length } -Descending)

$logDir = Join-Path $root 'scratch'
if (-not (Test-Path -LiteralPath $logDir)) {
    New-Item -ItemType Directory -Path $logDir -Force | Out-Null
}
$logPath = Join-Path $logDir 'reskin_log.txt'
$logLines = New-Object System.Collections.Generic.List[string]
$logLines.Add("=== reskin_fantasy.ps1 run at $(Get-Date -Format 'yyyy-MM-ddTHH:mm:ssK') (DryRun=$DryRun) ===")

function Test-IsExcludedPath([string]$relPath) {
    $norm = $relPath.Replace('\', '/')
    if ($norm -match '^(?:\.git|bin|obj|docs/archive|TESTS/proofs|scratch)(?:/|$)') { return $true }
    if ($norm -match '/(?:bin|obj)(?:/|$)') { return $true }
    if ($norm -eq 'docs/FANTASY_NAME_MAP.json') { return $true }
    if ($norm -eq 'docs/FANTASY_OWNER_QUESTIONS.md') { return $true }
    if ($norm -eq 'docs/FANTASY_THEME_EXCEPTIONS.md') { return $true }
    if ($norm -eq 'scripts/audit_fantasy_theme.ps1') { return $true }
    if ($norm -eq 'scripts/reskin_fantasy.ps1') { return $true }
    $ext = [System.IO.Path]::GetExtension($norm).ToLowerInvariant()
    if ($ext -in @('.png','.glb','.gltf','.dll','.exe','.pdb','.nupkg','.zip','.jpg','.jpeg','.webp','.ico','.wav','.mp3','.ogg','.ttf','.otf','.bin')) {
        return $true
    }
    return $false
}

function ConvertTo-CamelCase([string]$pascal) {
    if ([string]::IsNullOrEmpty($pascal)) { return $pascal }
    return $pascal.Substring(0, 1).ToLowerInvariant() + $pascal.Substring(1)
}

# 1. File renames via git mv (src, tests, shaders, docs, wiki)
$renamedCount = 0
$trackedFiles = @(& git ls-files)
foreach ($rel in $trackedFiles) {
    $norm = $rel.Replace('\', '/')
    if (Test-IsExcludedPath $norm) { continue }
    if ($norm -notmatch '^(?:src|tests|TESTS|shaders|docs|wiki)/') { continue }

    $dir = [System.IO.Path]::GetDirectoryName($norm)
    $leaf = [System.IO.Path]::GetFileName($norm)
    $newLeaf = $leaf
    foreach ($s in $stems) {
        if ($newLeaf.Contains($s.old)) {
            $newLeaf = $newLeaf.Replace($s.old, $s.new)
        }
    }
    if ($newLeaf -ne $leaf) {
        $newRel = if ([string]::IsNullOrEmpty($dir)) { $newLeaf } else { ($dir.Replace('\', '/') + '/' + $newLeaf) }
        if ($DryRun) {
            $logLines.Add("[RENAME-DRY] $norm -> $newRel")
        } else {
            & git mv -- $norm $newRel
            if ($LASTEXITCODE -ne 0) {
                throw "git mv failed: $norm -> $newRel"
            }
            $logLines.Add("[RENAME] $norm -> $newRel")
        }
        $renamedCount++
    }
}

# 2. Content replacements across repo (re-enumerate tracked files after git mv)
$allFiles = @(& git ls-files)
# Also include untracked non-excluded files in case docs/scripts were added
$untracked = @(& git ls-files --others --exclude-standard)
$candidateList = ($allFiles + $untracked) | Sort-Object -Unique

# Precompile regexes
$stemRules = New-Object System.Collections.Generic.List[psobject]
foreach ($s in $stems) {
    $oldPascal = [string]$s.old
    $newPascal = [string]$s.new
    $oldCamel = ConvertTo-CamelCase $oldPascal
    $newCamel = ConvertTo-CamelCase $newPascal
    $stemRules.Add([pscustomobject]@{
        Label = $oldPascal
        Regex = [regex]::new([regex]::Escape($oldPascal), [System.Text.RegularExpressions.RegexOptions]::Compiled)
        Replacement = $newPascal
    })
    if ($oldCamel -ne $oldPascal) {
        $stemRules.Add([pscustomobject]@{
            Label = $oldCamel
            Regex = [regex]::new([regex]::Escape($oldCamel), [System.Text.RegularExpressions.RegexOptions]::Compiled)
            Replacement = $newCamel
        })
    }
}

$cmdRules = New-Object System.Collections.Generic.List[psobject]
foreach ($c in $cmdEntries) {
    $oldCmd = $c.Old
    $newCmd = $c.New
    $cmdRules.Add([pscustomobject]@{
        Label = $oldCmd
        Regex = [regex]::new('(?<![A-Za-z0-9_])' + [regex]::Escape($oldCmd) + '(?![A-Za-z0-9_])', [System.Text.RegularExpressions.RegexOptions]::Compiled)
        Replacement = $newCmd
    })
    $bareOld = $oldCmd.TrimStart('/')
    $bareNew = $newCmd.TrimStart('/')
    if ($bareOld -ne $oldCmd) {
        $cmdRules.Add([pscustomobject]@{
            Label = "verb:`"$bareOld`""
            Regex = [regex]::new('(?<=verb\s*(?:!=|==)\s*")' + [regex]::Escape($bareOld) + '(?=")', [System.Text.RegularExpressions.RegexOptions]::Compiled)
            Replacement = $bareNew
        })
    }
}

$contentChangedFiles = 0
$totalReplacements = 0

foreach ($rel in $candidateList) {
    $norm = $rel.Replace('\', '/')
    if (Test-IsExcludedPath $norm) { continue }
    $fullPath = Join-Path $root $norm
    if (-not (Test-Path -LiteralPath $fullPath -PathType Leaf)) { continue }

    $bytes = [System.IO.File]::ReadAllBytes($fullPath)
    if ($bytes.Length -eq 0) { continue }

    $hasBom = ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF)
    $offset = if ($hasBom) { 3 } else { 0 }
    $text = [System.Text.Encoding]::UTF8.GetString($bytes, $offset, $bytes.Length - $offset)

    # Skip files with NUL bytes (safety against binary files)
    if ($text.IndexOf([char]0) -ge 0) { continue }

    $updated = $text
    $fileHits = 0

    foreach ($r in $stemRules) {
        if ($updated.Contains($r.Label)) {
            $matches = $r.Regex.Matches($updated)
            if ($matches.Count -gt 0) {
                $fileHits += $matches.Count
                $updated = $r.Regex.Replace($updated, $r.Replacement)
            }
        }
    }

    foreach ($cr in $cmdRules) {
        $matches = $cr.Regex.Matches($updated)
        if ($matches.Count -gt 0) {
            $fileHits += $matches.Count
            $updated = $cr.Regex.Replace($updated, $cr.Replacement)
        }
    }

    if ($updated -ne $text) {
        if (-not $DryRun) {
            $enc = New-Object System.Text.UTF8Encoding($hasBom)
            [System.IO.File]::WriteAllText($fullPath, $updated, $enc)
        }
        $contentChangedFiles++
        $totalReplacements += $fileHits
        $prefix = if ($DryRun) { '[CONTENT-DRY]' } else { '[CONTENT]' }
        $logLines.Add("$prefix $norm ($fileHits replacements)")
    }
}

$logLines.Add("=== Summary: renamed=$renamedCount files, content_updated=$contentChangedFiles files, replacements=$totalReplacements ===")
$utf8Bom = New-Object System.Text.UTF8Encoding($true)
[System.IO.File]::WriteAllLines($logPath, $logLines, $utf8Bom)

Write-Host "reskin_fantasy.ps1 complete: renamed=$renamedCount, content_updated=$contentChangedFiles, replacements=$totalReplacements"
exit 0
