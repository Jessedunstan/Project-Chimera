<#
.SYNOPSIS
  Episodic-to-Semantic Learning Consolidator for Project Chimera & Global Antigravity.
  Audits docs/PENDING_BLUNDERS_INGEST.md, docs/PREEMPTIVE_FORESIGHT_LEDGER.md, and global lessons.md
  for pending blunders, rule bloat, and un-promoted prose lessons, writing docs/LEARNING_CONSOLIDATION_REPORT.md.
#>
param(
    [int]$MaxLessonsLines = 150
)

$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
Set-Location $repo

$pendingPath = Join-Path $repo "docs\PENDING_BLUNDERS_INGEST.md"
$ledgerPath = Join-Path $repo "docs\PREEMPTIVE_FORESIGHT_LEDGER.md"
$globalLessonsPath = "C:\Users\para-\.gemini\config\lessons.md"
$reportPath = Join-Path $repo "docs\LEARNING_CONSOLIDATION_REPORT.md"

$pendingCount = 0
if (Test-Path $pendingPath) {
    $pendingCount = @(Get-Content $pendingPath | Select-String "^### \[(ACTIVE|ARCHIVED)\] Conversation").Count
}

$ledgerTotal = 0
$ledgerPending = 0
if (Test-Path $ledgerPath) {
    $ledgerTxt = Get-Content $ledgerPath -Raw
    if ($ledgerTxt -match "\*\*Total Cataloged Incidents:\*\*\s*(\d+)") { $ledgerTotal = [int]$Matches[1] }
    if ($ledgerTxt -match "\*\*Pending Analysis:\*\*\s*(\d+)") { $ledgerPending = [int]$Matches[1] }
}

$lessonsLines = 0
$lessonsStatus = "MISSING"
if (Test-Path $globalLessonsPath) {
    $lessonsLines = @(Get-Content $globalLessonsPath).Count
    $lessonsStatus = if ($lessonsLines -le $MaxLessonsLines) { "HEALTHY ($lessonsLines / $MaxLessonsLines lines)" } else { "BLOAT_WARNING ($lessonsLines / $MaxLessonsLines lines)" }
}

$ollamaDigestPath = Join-Path $repo "docs\OLLAMA_COMPACTED_LEARNINGS.json"
$ollamaMdPath = Join-Path $repo "docs\OLLAMA_COMPACTED_LEARNINGS.md"
$ollamaCount = 0
$ollamaUncovered = 0
$ollamaStatus = "NOT_RUN"
if (Test-Path $ollamaDigestPath) {
    try {
        $ollamaObj = Get-Content $ollamaDigestPath -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($null -ne $ollamaObj.item_count) { $ollamaCount = [int]$ollamaObj.item_count }
        if ($ollamaObj.ollama_status) { $ollamaStatus = [string]$ollamaObj.ollama_status }
    } catch {
        $ollamaStatus = "PARSE_ERROR"
    }
}
if (Test-Path $ollamaMdPath) {
    $ollamaUncovered = @(Get-Content $ollamaMdPath -Encoding UTF8 | Where-Object { $_ -match '\|\s*yes\s*\|\s*no\s*\|' }).Count
}

$report = @"
# Learning Consolidation & Episodic-to-Semantic Health Report

> **Generated:** $(Get-Date -Format "yyyy-MM-dd HH:mm:ss") | **Generator:** `scripts/consolidate_learning.ps1`

| Metric | Value | Status |
|---|---|---|
| **Global `lessons.md`** | $lessonsLines lines | $lessonsStatus |
| **Foresight Ledger (`PREEMPTIVE_FORESIGHT_LEDGER.md`)** | $ledgerTotal total / $ledgerPending pending | $(if ($ledgerPending -eq 0) { "SYNCHRONIZED" } else { "PENDING_ANALYSIS" }) |
| **Blunder Harvester (`PENDING_BLUNDERS_INGEST.md`)** | $pendingCount flagged conversations | $(if ($pendingCount -gt 0) { "REVIEW_AVAILABLE" } else { "CLEAR" }) |
| **Ollama Compacted Digest (`OLLAMA_COMPACTED_LEARNINGS.md`)** | $ollamaCount items ($ollamaUncovered uncovered) | $(if ($ollamaUncovered -gt 0) { "UNCOVERED_BLUNDERS ($ollamaUncovered)" } else { $ollamaStatus }) |

## Consolidation Rules
1. **Tier 1 First:** Promote recurring blunders into deterministic `scripts/audit_*.ps1` or xUnit `ContractsAndArchitectureTests` gates rather than prose.
2. **Memory Consolidation:** Keep `C:\Users\para-\.gemini\config\lessons.md` <= $MaxLessonsLines lines by merging duplicates and archiving superseded notes.
"@

[IO.File]::WriteAllText($reportPath, $report, [System.Text.UTF8Encoding]::new($true))
Write-Host "[LEARN] Consolidated: lessons=$lessonsLines/$MaxLessonsLines | ledger=$ledgerTotal (pending=$ledgerPending) | flagged_convos=$pendingCount | ollama_digest=$ollamaCount ($ollamaStatus, uncovered=$ollamaUncovered)"
exit 0
