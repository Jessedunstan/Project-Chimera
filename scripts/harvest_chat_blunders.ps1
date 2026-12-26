# =====================================================================
# Project Chimera: Automated Multi-Chat Blunder & Correction Harvester
# Scans active, past, and archived conversation transcripts, extracting
# user corrections, agent blunders, and architectural drift.
# =====================================================================
param(
    [string]$WatermarkFile = "$PSScriptRoot\..\docs\transcripts_watermark.json",
    [string]$OutputFile = "$PSScriptRoot\..\docs\PENDING_BLUNDERS_INGEST.md",
    [int]$DefaultLookbackHours = 48,
    [switch]$ForceAll,
    [switch]$IncludeArchived,
    [switch]$ArchivedOnly,
    [switch]$UserCorrectionsOnly,
    [int]$MaxEventsPerConvo = 10,
    [switch]$SkipOllama,
    [switch]$AllWorkspaces
)

[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$brainDir = "C:\Users\para-\.gemini\antigravity\brain"
if (-not (Test-Path $brainDir)) {
    Write-Warning "Brain directory not found at $brainDir"
    exit 0
}

# 1. Determine Scan Window (Fixed: -ForceAll / -IncludeArchived / -ArchivedOnly scan full history)
$fullHistory = $ForceAll -or $IncludeArchived -or $ArchivedOnly
$lastScanTime = if ($fullHistory) {
    [DateTime]::MinValue
} else {
    (Get-Date).AddHours(-$DefaultLookbackHours)
}

if ($fullHistory) {
    Write-Host "Full-history scan enabled (including past & archived transcripts)." -ForegroundColor Cyan
} elseif (Test-Path $WatermarkFile) {
    try {
        $watermarkData = Get-Content $WatermarkFile -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($watermarkData.last_scanned_utc) {
            $lastScanTime = [DateTime]::Parse($watermarkData.last_scanned_utc).ToLocalTime()
            Write-Host "Resuming scan from watermark: $($lastScanTime.ToString('yyyy-MM-dd HH:mm:ss'))" -ForegroundColor Cyan
        }
    } catch {
        Write-Warning "Failed to parse watermark file; defaulting to lookback window."
    }
} else {
    Write-Host "Initial scan: looking back $DefaultLookbackHours hours (since $($lastScanTime.ToString('yyyy-MM-dd HH:mm:ss')))" -ForegroundColor Cyan
}

# 2. Optional Conversation Metadata Lookup (active vs archived) via local Antigravity API
$convoMeta = @{}
try {
    $apiResp = Invoke-RestMethod -Uri "http://127.0.0.1:42000/api/conversations?includeArchived=true" -TimeoutSec 2 -ErrorAction Stop
    foreach ($c in @($apiResp.conversations)) {
        if ($c.id) {
            $convoMeta[$c.id] = @{
                Title = $c.title
                Archived = [bool]$c.archived
            }
        }
    }
} catch {
    # Offline fallback: infer archive status by age (> 7 days) if API is unavailable
}

$scanStartTimeUtc = (Get-Date).ToUniversalTime().ToString("o")

# 3. Find Candidate Transcripts (all brain/<id>/.system_generated/logs/transcript.jsonl)
$transcriptFiles = Get-ChildItem -Path $brainDir -Filter "transcript.jsonl" -Recurse |
    Where-Object {
        $_.LastWriteTime -ge $lastScanTime -and
        $_.FullName -notmatch '\\\.system_generated\\logs\\.*\\'
    } |
    Sort-Object LastWriteTime -Descending

if ($ArchivedOnly) {
    $cutoff = (Get-Date).AddDays(-7)
    $transcriptFiles = $transcriptFiles | Where-Object {
        $cid = $_.Directory.Parent.Parent.Name
        if ($convoMeta.ContainsKey($cid)) { $convoMeta[$cid].Archived } else { $_.LastWriteTime -lt $cutoff }
    }
}

Write-Host "Evaluating $($transcriptFiles.Count) transcripts..." -ForegroundColor Yellow

$correctionsFound = [System.Collections.Generic.List[PSCustomObject]]::new()

$userCorrectionRegex = '(?i)(\bno,\s|\bnot\s+[^,\r\n]{1,40},|\bactually,\s|\binstead of\b|\bi meant\b|\bstill broken\b|\bstill happens\b|\bstill happening\b|\bdidn''t fix\b|\bsame issue\b|\bcheat\b|\bfake\b|\bhardcoded\b|\bhard-coded\b|\bproxy\b|\bstub\b|\bnot emerging\b|\bnaturally emerge\b|\byou skipped\b|\byou didn''t\b|\bwhy isn''t\b|\bshould have been attached\b|\bdon''t touch\b|\bstop doing\b|\bstop these\b|\byou were supposed to\b|\bundo\b|\brevert\b|\bredo\b|\btry again\b|\bstart over\b|\bdon''t see\b|\bdoesn''t show\b|\bit crashed\b|\bwrong output\b|\byou said you couldnt\b|\balways\b|\bnever\b|\bremember\b|\bmake sure\b|\bfrom now on\b|\bwhy did you\b|\bhow did this happen\b|\bblunder\b|\bwrong\b|\bbroken\b|\bmistake\b|\bfailed\b|\bbullshit\b|\blazy\b|\bdon''t\b|\bbug\b|\berror\b)'
$assistantAuditRegex = '(?i)\b(forensic|root-cause|lessons learned|how did this happen|prevention system)\b'

foreach ($tf in $transcriptFiles) {
    $convoId = $tf.Directory.Parent.Parent.Name
    $lines = Get-Content $tf.FullName -Encoding UTF8 -ErrorAction SilentlyContinue
    if (-not $lines) { continue }

    $convoItems = [System.Collections.Generic.List[PSCustomObject]]::new()
    $isExternalProject = $false
    $seenFirstUser = $false

    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($convoItems.Count -ge $MaxEventsPerConvo) { break }
        $line = $lines[$i]
        if ([string]::IsNullOrWhiteSpace($line)) { continue }

        try {
            $step = $line | ConvertFrom-Json
        } catch {
            continue
        }

        if ($step.type -eq "USER_INPUT") {
            $rawTxt = [string]$step.content
            $txt = $rawTxt -replace '<ADDITIONAL_METADATA>[\s\S]*?</ADDITIONAL_METADATA>', '' `
                           -replace '<USER_SETTINGS_CHANGE>[\s\S]*?</USER_SETTINGS_CHANGE>', '' `
                           -replace '</?USER_REQUEST>', ''

            $isFirstUser = (-not $seenFirstUser)
            $seenFirstUser = $true

            # Workspace isolation: skip external-only project transcripts (unless -AllWorkspaces)
            if ((-not $AllWorkspaces) -and $isFirstUser) {
                $hasExternalWorkspace = ($txt -match '(?i)\*{0,2}Workspace:\*{0,2}\s*C:[/\\]Users[/\\]para-[/\\]Documents[/\\]antigravity[/\\](?!Project Chimera\b)')
                $hasExternalTarget = ($txt -match '(?i)(PROJECT GOD|CHIMERA FORGE|ChimeraForge|The_AI_Leverage_Masterclass|Project Antimatter)' -and $txt -notmatch '(?i)Target Chat:.*Project Chimera')
                if ($hasExternalWorkspace -or $hasExternalTarget) {
                    $isExternalProject = $true
                    break
                }
            }
            # Skip Step-0 system/bootstrap handoff prompts (not user corrections)
            if ($isFirstUser -and $txt -match '^(?i)\s*(/(?:goal|do-all)\b[\s\S]{0,400}(Target Chat:|Chat Identity:|OPERATING MODE|HANDOFF_STATE)|You are `|Chat Identity:|\*\*From:\*\*|From:\s|rom:\s|Read HANDOFF_STATE|# CLAUDE BUILD BRIEF|Don''t read whole large files)') {
                continue
            }

            if ($txt -match $userCorrectionRegex) {
                $clean = $txt -replace '\r?\n', ' '
                $clean = $clean.Trim()
                if ($clean.Length -gt 240) { $clean = $clean.Substring(0, 240) + "..." }

                $convoItems.Add([PSCustomObject]@{
                    Source = "USER"
                    StepIndex = $step.step_index
                    Timestamp = $step.created_at
                    Text = $clean
                })
            }
        }
        elseif (-not $UserCorrectionsOnly -and $step.type -eq "PLANNER_RESPONSE") {
            $txt = $step.content
            if ($txt -match $assistantAuditRegex) {
                $linesInContent = $txt -split "\r?\n"
                $highlight = ""
                foreach ($cLine in $linesInContent) {
                    if ($cLine -match $assistantAuditRegex) {
                        $highlight = $cLine.Trim()
                        break
                    }
                }
                if ($highlight.Length -gt 200) { $highlight = $highlight.Substring(0, 200) + "..." }

                if (-not [string]::IsNullOrWhiteSpace($highlight)) {
                    $convoItems.Add([PSCustomObject]@{
                        Source = "ASSISTANT_FORENSIC"
                        StepIndex = $step.step_index
                        Timestamp = $step.created_at
                        Text = $highlight
                    })
                }
            }
        }
    }

    if ($convoItems.Count -gt 0) {
        $meta = $convoMeta[$convoId]
        $isArchived = if ($meta) { $meta.Archived } else { $tf.LastWriteTime -lt (Get-Date).AddDays(-7) }
        $title = if ($meta -and $meta.Title) { $meta.Title } else { "" }

        $correctionsFound.Add([PSCustomObject]@{
            ConversationId = $convoId
            Title = $title
            Archived = $isArchived
            TranscriptPath = $tf.FullName
            LastModified = $tf.LastWriteTime
            Events = $convoItems
        })
    }
}

# 4. Generate Structured Output
$reportLines = [System.Collections.Generic.List[string]]::new()
$reportLines.Add("# Multi-Chat Blunder & Correction Harvester Ledger")
$reportLines.Add("> Generated: $((Get-Date).ToString('yyyy-MM-dd HH:mm:ss')) | Scanned Transcripts: $($transcriptFiles.Count) | Flagged Conversations: $($correctionsFound.Count)")
$reportLines.Add("")

if ($correctionsFound.Count -eq 0) {
    $reportLines.Add("No new user corrections, blunders, or forensic reports found in scan window.")
} else {
    foreach ($entry in $correctionsFound) {
        $shortId = $entry.ConversationId.Substring(0, 8)
        $pathUrl = $entry.TranscriptPath -replace '\\', '/'
        $stateTag = if ($entry.Archived) { "[ARCHIVED]" } else { "[ACTIVE]" }
        $titlePart = if ($entry.Title) { " - $($entry.Title)" } else { "" }
        $reportLines.Add("### $stateTag Conversation $shortId$titlePart ($($entry.LastModified.ToString('yyyy-MM-dd HH:mm:ss')))")
        $reportLines.Add("- **Full ID:** $($entry.ConversationId)")
        $reportLines.Add("- **Transcript:** [transcript.jsonl](file:///$pathUrl)")
        $reportLines.Add("- **Flagged Events:**")
        foreach ($ev in $entry.Events) {
            $badge = if ($ev.Source -eq "USER") { "[USER CORRECTION]" } else { "[FORENSIC AUDIT]" }
            $reportLines.Add("  - $badge Step $($ev.StepIndex): $($ev.Text)")
        }
        $reportLines.Add("")
    }
}

$utf8Bom = New-Object System.Text.UTF8Encoding $true
[System.IO.File]::WriteAllLines($OutputFile, $reportLines, $utf8Bom)
Write-Host "`n[SUCCESS] Harvest report written to $OutputFile" -ForegroundColor Green
Write-Host "  Scanned $($transcriptFiles.Count) transcripts | Flagged $($correctionsFound.Count) conversations." -ForegroundColor Green

# 5. Save New Watermark (skip overwriting incremental watermark during -ArchivedOnly sweeps)
if (-not $ArchivedOnly) {
    $newWatermark = [ordered]@{
        last_scanned_utc = $scanStartTimeUtc
        scanned_at_local = (Get-Date).ToString("yyyy-MM-dd HH:mm:ss")
        total_conversations_flagged = $correctionsFound.Count
    }
    $newWatermark | ConvertTo-Json -Depth 3 | Set-Content -Path $WatermarkFile -Encoding UTF8
    Write-Host "  Updated watermark: $WatermarkFile" -ForegroundColor Cyan
}

# 6. Local Ollama Online-Research & Compaction Digest (non-blocking)
if (-not $SkipOllama -and $correctionsFound.Count -gt 0) {
    $ollamaScript = Join-Path $PSScriptRoot "ollama_blunder_researcher.py"
    if (Test-Path $ollamaScript) {
        try {
            & python $ollamaScript
        } catch {
            Write-Warning "Local Ollama blunder compactor skipped: $($_.Exception.Message)"
        }
    }
}
