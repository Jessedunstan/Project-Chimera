<#
.SYNOPSIS
    Project Chimera — Post-Reply Progress Cataloger (with Local Ollama Prose Polish).
.DESCRIPTION
    Catalogs recent git commits, test/milestone progress, and proof screenshots into
    docs/PROGRESS_CATALOG.md and docs/PROGRESS_CATALOG.json.
    Queries local Ollama (http://127.0.0.1:11434/api/generate) to polish the narrative
    summary, falling back cleanly to deterministic summary text if Ollama is offline.
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts/catalog_session_progress.ps1 -Milestone "Ocean Proof + Hydrothermal Vents"
#>
param(
    [string]$Milestone = "Session Progress Update",
    [string]$Notes = "",
    [string]$Model = "llama3.2:1b",
    [string]$TestSummary = "",
    [string[]]$Screenshots = @()
)

$ErrorActionPreference = "Continue"
$env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User")
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$rootDir = Split-Path -Parent $PSScriptRoot
Set-Location $rootDir

$timestamp = (Get-Date).ToString("yyyy-MM-dd HH:mm:ss zzz")
$recentCommits = @(git log -n 6 --oneline 2>$null)
$headCommit = if ($recentCommits.Count -gt 0) { $recentCommits[0] } else { "uncommitted" }
$changedFiles = @(git diff --name-only HEAD~1..HEAD 2>$null)
if ($changedFiles.Count -eq 0) {
    $changedFiles = @(git status --short 2>$null | Select-Object -First 20)
}

$rawFacts = @"
Milestone: $Milestone
Timestamp: $timestamp
HEAD Commit: $headCommit
Tests: $TestSummary
Notes: $Notes
Changed Files: $($changedFiles -join ', ')
Screenshots: $($Screenshots -join ', ')
"@

$polishedSummary = ""
$ollamaUsed = $false
try {
    $prompt = "Rewrite the following software engineering progress update into 2-3 crisp, clear, readable sentences for a game studio progress log. Do NOT invent any file names, numbers, or features not listed in the facts:`n`n$rawFacts"
    $body = @{
        model = $Model
        prompt = $prompt
        stream = $false
        options = @{ temperature = 0.2; num_predict = 180 }
    } | ConvertTo-Json -Depth 4 -Compress

    $resp = Invoke-RestMethod -Uri "http://127.0.0.1:11434/api/generate" -Method Post -ContentType "application/json; charset=utf-8" -Body $body -TimeoutSec 18 -ErrorAction Stop
    if ($resp -and $resp.response) {
        $polishedSummary = $resp.response.Trim()
        $ollamaUsed = $true
    }
} catch {
    $polishedSummary = ""
}

if ([string]::IsNullOrWhiteSpace($polishedSummary)) {
    $polishedSummary = "$Milestone completed at $timestamp (HEAD: $headCommit). $($Notes.Trim()) $(if ($TestSummary) { "Verification: $TestSummary." })".Trim()
}

$mdPath = Join-Path $rootDir "docs/PROGRESS_CATALOG.md"
$jsonPath = Join-Path $rootDir "docs/PROGRESS_CATALOG.json"
$utf8Bom = New-Object System.Text.UTF8Encoding($true)

if (-not (Test-Path $mdPath)) {
    $header = @"
# Project Chimera — Automated Session Progress Catalog

> Maintained by ``scripts/catalog_session_progress.ps1`` (Ollama-assisted prose polish with deterministic fallback).

---

"@
    [System.IO.File]::WriteAllText($mdPath, $header, $utf8Bom)
}

$shotLines = if ($Screenshots -and $Screenshots.Count -gt 0) {
    ($Screenshots | ForEach-Object { "  - ``$_``" }) -join "`n"
} else {
    "  - *(none attached this entry)*"
}

$entryMd = @"
## [$timestamp] $Milestone
- **Commit:** ``$headCommit`` | **Ollama Polish:** $ollamaUsed (``$Model``)
- **Summary:** $polishedSummary
$(if ($TestSummary) { "- **Verification:** $TestSummary" })
- **Files Touched ($($changedFiles.Count)):** $($changedFiles | Select-Object -First 12 | ForEach-Object { "``$_``" } | Join-String -Separator ", ")
- **Screenshots:**
$shotLines

---

"@

$existingMd = [System.IO.File]::ReadAllText($mdPath, [System.Text.Encoding]::UTF8)
[System.IO.File]::WriteAllText($mdPath, ($existingMd + $entryMd), $utf8Bom)

# Update JSON catalog
$entries = @()
if (Test-Path $jsonPath) {
    try {
        $parsed = [System.IO.File]::ReadAllText($jsonPath, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
        if ($parsed -and $parsed.entries) { $entries = @($parsed.entries) }
    } catch { $entries = @() }
}
$entries += [pscustomobject]@{
    timestamp = $timestamp
    milestone = $Milestone
    headCommit = $headCommit
    ollamaPolished = $ollamaUsed
    model = $Model
    summary = $polishedSummary
    testSummary = $TestSummary
    changedFiles = $changedFiles
    screenshots = $Screenshots
}
$jsonOut = (@{ updated = $timestamp; totalEntries = $entries.Count; entries = $entries } | ConvertTo-Json -Depth 5)
[System.IO.File]::WriteAllText($jsonPath, $jsonOut, $utf8Bom)

Write-Output "[CATALOG] Appended '$Milestone' to docs/PROGRESS_CATALOG.md & docs/PROGRESS_CATALOG.json (Ollama=$ollamaUsed)"
