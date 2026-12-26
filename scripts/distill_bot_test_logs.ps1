<#
.SYNOPSIS
  Deterministic Bot & Test-Seed Log Distiller for Project Chimera.
  Scans TESTS/proofs/ (*.log, *_log.txt, vision_critic_report.json) for failures,
  stuck/no-path states, and vision-critic misses, emitting docs/BOT_LEARNING_DIGEST.md
  and syncing distinct failure classes into docs/VISION_CRITIC_RUBRIC.json.
#>
param(
    [switch]$SyncRubric = $true
)

$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
Set-Location $repo

$proofsDir = Join-Path $repo "TESTS\proofs"
$digestPath = Join-Path $repo "docs\BOT_LEARNING_DIGEST.md"
$rubricPath = Join-Path $repo "docs\VISION_CRITIC_RUBRIC.json"

$logFiles = @()
$visionFiles = @()
if (Test-Path $proofsDir) {
    $logFiles = @(Get-ChildItem -Path $proofsDir -Recurse -File -Include *.log,*_log.txt -ErrorAction SilentlyContinue | Sort-Object FullName)
    $visionFiles = @(Get-ChildItem -Path $proofsDir -Recurse -File -Filter "vision_critic_report.json" -ErrorAction SilentlyContinue | Sort-Object FullName)
}

$logFindings = [System.Collections.Generic.List[pscustomobject]]::new()
$failurePattern = '(?i)\b(failed|FAIL|ERROR|Exception|stuck|timeout|did not happen)\b|path no'
foreach ($lf in $logFiles) {
    $rel = $lf.FullName.Replace($repo + "\", "").Replace("\", "/")
    $lines = @(Get-Content -LiteralPath $lf.FullName -Encoding UTF8 -ErrorAction SilentlyContinue)
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i].Trim()
        if ($line -match $failurePattern) {
            if ($line -match 'path no' -and $line -notmatch '(?i)\b(failed|FAIL|ERROR|Exception|stuck|timeout|did not happen)\b' -and $line -match 'Roaming \(Idle\)[^|]*path no') {
                continue
            }
            $kind = if ($line -match '(?i)did not happen|failed|error|exception') { "FAILURE" }
                    elseif ($line -match 'path no|stuck') { "STUCK_OR_NOPATH" }
                    else { "WARN" }
            $snippet = if ($line.Length -gt 160) { $line.Substring(0, 157) + "..." } else { $line }
            $logFindings.Add([pscustomobject]@{
                File    = $rel
                Line    = ($i + 1)
                Kind    = $kind
                Snippet = $snippet.Replace("|", "\|")
            })
        }
    }
}

$visionTotal = 0
$visionPass = 0
$visionFail = 0
$visionReasons = @{}
$visionSampleMiss = $null

foreach ($vf in $visionFiles) {
    $relVf = $vf.FullName.Replace($repo + "\", "").Replace("\", "/")
    try {
        $raw = Get-Content -LiteralPath $vf.FullName -Raw -Encoding UTF8
        $parsed = $raw | ConvertFrom-Json
        $entries = if ($parsed -is [System.Array]) { $parsed } else { @($parsed) }
        foreach ($e in $entries) {
            $visionTotal++
            $v = [string]$e.verdict
            if ($v -eq "PASS") {
                $visionPass++
            } else {
                $visionFail++
                $reason = "Unspecified fail"
                if ($e.checks) {
                    $failCheck = @($e.checks | Where-Object { $_ -match '^(FAIL|FAIL-CLOSED):|^Vision\s*\([^)]+\):|VERDICT:\s*FAIL' } | Select-Object -First 1)
                    if ($failCheck.Count -gt 0) { $reason = [string]$failCheck[0] }
                }
                $reason = ($reason -replace '\s+', ' ').Trim()
                if ($reason.Length -gt 140) { $reason = $reason.Substring(0, 137) + "..." }
                if (-not $visionReasons.ContainsKey($reason)) { $visionReasons[$reason] = 0 }
                $visionReasons[$reason]++
                if ($null -eq $visionSampleMiss -and $reason -match '^Vision\s*\(') {
                    $imgFull = Join-Path $vf.DirectoryName ([string]$e.relativePath)
                    $imgRel = $imgFull.Replace($repo + "\", "").Replace("\", "/")
                    $visionSampleMiss = [pscustomobject]@{
                        Image  = $imgRel
                        Report = $relVf
                        Reason = $reason
                    }
                }
            }
        }
    } catch {
        $visionFail++
        $key = "JSON parse error in $relVf"
        if (-not $visionReasons.ContainsKey($key)) { $visionReasons[$key] = 0 }
        $visionReasons[$key]++
    }
}

$rubricAdded = 0
if ($SyncRubric -and (Test-Path $rubricPath) -and $visionFail -gt 0 -and $null -ne $visionSampleMiss) {
    $rubric = Get-Content -LiteralPath $rubricPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $examples = @($rubric.trainingExamples)
    $alreadyHasBlankOrVision = @($examples | Where-Object { $_.image -eq $visionSampleMiss.Image }).Count -gt 0
    if (-not $alreadyHasBlankOrVision) {
        $nextNum = $examples.Count + 1
        $newId = ("TRAIN-{0:D3}" -f $nextNum)
        $newEntry = [pscustomobject]@{
            id                 = $newId
            date               = (Get-Date -Format "yyyy-MM-dd")
            image              = $visionSampleMiss.Image
            expectedValidation = "Visual gate pass without blank framebuffer or VLM rejection"
            actualDepiction    = $visionSampleMiss.Reason
            expectedVerdict    = "FAIL"
            lesson             = "Vision critic failure logged in $($visionSampleMiss.Report): $($visionSampleMiss.Reason)"
        }
        $rubric.trainingExamples = @($examples + $newEntry)
        $jsonOut = $rubric | ConvertTo-Json -Depth 6
        [IO.File]::WriteAllText($rubricPath, ($jsonOut + "`n"), [System.Text.UTF8Encoding]::new($true))
        $rubricAdded++
    }
}

$sb = [System.Text.StringBuilder]::new()
[void]$sb.AppendLine("# Bot & Test-Seed Proof Learning Digest")
[void]$sb.AppendLine("")
[void]$sb.AppendLine(("> **Generated:** {0} | **Generator:** ``scripts/distill_bot_test_logs.ps1``" -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss')))
[void]$sb.AppendLine("")
[void]$sb.AppendLine("| Metric | Value |")
[void]$sb.AppendLine("|---|---:|")
[void]$sb.AppendLine("| **Proof Log Files Scanned** | $($logFiles.Count) |")
[void]$sb.AppendLine("| **Failure / Stuck / No-Path Lines** | $($logFindings.Count) |")
[void]$sb.AppendLine("| **Vision Critic Reports Scanned** | $($visionFiles.Count) |")
[void]$sb.AppendLine("| **Vision Critic Entries (PASS / FAIL)** | $visionTotal ($visionPass PASS / $visionFail FAIL) |")
[void]$sb.AppendLine("| **Rubric Training Examples Added** | $rubricAdded |")
[void]$sb.AppendLine("")
[void]$sb.AppendLine("## 1. Proof Log Failures & Stuck States")
if ($logFindings.Count -eq 0) {
    [void]$sb.AppendLine("_No failure or stuck lines detected in `TESTS/proofs/` logs._")
} else {
    [void]$sb.AppendLine("| Kind | File:Line | Snippet |")
    [void]$sb.AppendLine("|---|---|---|")
    foreach ($f in ($logFindings | Select-Object -First 25)) {
        [void]$sb.AppendLine(("| {0} | ``{1}:{2}`` | {3} |" -f $f.Kind, $f.File, $f.Line, $f.Snippet))
    }
    if ($logFindings.Count -gt 25) {
        [void]$sb.AppendLine("_...and $($logFindings.Count - 25) more findings omitted._")
    }
}
[void]$sb.AppendLine("")
[void]$sb.AppendLine("## 2. Vision Critic Miss Breakdown")
if ($visionReasons.Count -eq 0) {
    [void]$sb.AppendLine("_All Vision Critic entries passed._")
} else {
    [void]$sb.AppendLine("| Failure Reason | Count |")
    [void]$sb.AppendLine("|---|---:|")
    foreach ($k in ($visionReasons.Keys | Sort-Object)) {
        [void]$sb.AppendLine("| $($k.Replace('|', '\|')) | $($visionReasons[$k]) |")
    }
}

[IO.File]::WriteAllText($digestPath, $sb.ToString(), [System.Text.UTF8Encoding]::new($true))
Write-Host "[BOT-DISTILL] logs=$($logFiles.Count) log_findings=$($logFindings.Count) vision_reports=$($visionFiles.Count) vision_fail=$visionFail/$visionTotal rubric_added=$rubricAdded"
exit 0
