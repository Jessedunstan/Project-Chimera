<#
.SYNOPSIS
    All-in-One Chimera Vision Hub Server (Static Hub + Glitch Patrol Review + Bidirectional Ollama Trainer on 127.0.0.1:18999).
.DESCRIPTION
    Serves docs/dashboard/* over http://127.0.0.1:18999/ (zero command prompts needed via open_vision_hub.bat)
    and provides live REST endpoints for Glitch Patrol triage, image upload testing, and bidirectional
    VISION_CRITIC_RUBRIC.json calibration.
#>

param(
    [int]$Port = 18999,
    [string]$Model = "llama3.2:1b",
    [string]$DefaultVisionModel = "qwen3-vl:4b"
)

$ErrorActionPreference = "Continue"
$rootDir = Split-Path -Parent $PSScriptRoot
$dashDir = Join-Path $rootDir "docs/dashboard"
$rubricPath = Join-Path $rootDir "docs/VISION_CRITIC_RUBRIC.json"
$patrolRoot = Join-Path $rootDir "TESTS/proofs/glitch_patrol"
$pendingDir = Join-Path $patrolRoot "pending"
$confirmedDir = Join-Path $patrolRoot "confirmed"
$dismissedDir = Join-Path $patrolRoot "dismissed"
$trainingDir = Join-Path $patrolRoot "training"
$confirmedLog = Join-Path $rootDir "docs/GLITCH_PATROL_CONFIRMED.jsonl"

foreach ($d in @($patrolRoot, $pendingDir, $confirmedDir, $dismissedDir, $trainingDir)) {
    if (-not (Test-Path $d)) { New-Item -ItemType Directory -Path $d -Force | Out-Null }
}

$utf8Bom = New-Object System.Text.UTF8Encoding($true)

function Read-Rubric {
    $r = Get-Content $rubricPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if (-not $r.PSObject.Properties["metrics"]) {
        $r | Add-Member -NotePropertyName "metrics" -NotePropertyValue ([PSCustomObject]@{ correct = 0; missedArtifacts = 0; falsePositives = 0 })
    }
    return $r
}

function Save-Rubric($r) {
    [System.IO.File]::WriteAllText($rubricPath, ($r | ConvertTo-Json -Depth 8), $utf8Bom)
}

function Ensure-OllamaRunning {
    try {
        $tags = Invoke-RestMethod -Uri "http://127.0.0.1:11434/api/tags" -TimeoutSec 2 -ErrorAction Stop
        return @{ running = $true; models = @($tags.models | ForEach-Object { $_.name }) }
    } catch {
        try {
            Start-Process -FilePath "ollama" -ArgumentList "serve" -WindowStyle Hidden -ErrorAction Stop
            Start-Sleep -Milliseconds 1400
            $tags = Invoke-RestMethod -Uri "http://127.0.0.1:11434/api/tags" -TimeoutSec 3 -ErrorAction Stop
            return @{ running = $true; models = @($tags.models | ForEach-Object { $_.name }) }
        } catch {
            return @{ running = $false; models = @() }
        }
    }
}

function Build-VisionPrompt($r, [string]$expectedContext) {
    $criteria = ($r.hardRejectCriteria | ForEach-Object { "- $_" }) -join "`n"
    $recentFail = @($r.trainingExamples | Where-Object { $_.expectedVerdict -eq "FAIL" } | Select-Object -Last 6)
    $recentPass = @($r.trainingExamples | Where-Object { $_.expectedVerdict -eq "PASS" } | Select-Object -Last 6)
    $failStr = ($recentFail | ForEach-Object { "  * [REAL ARTIFACT / FAIL] $($_.id): $($_.lesson)" }) -join "`n"
    $passStr = ($recentPass | ForEach-Object { "  * [CLEAN / FALSE-POSITIVE COUNTER-EXAMPLE / PASS] $($_.id): $($_.lesson)" }) -join "`n"
    return @"
$($r.systemPrompt)

HARD REJECT (REAL ARTIFACT) CRITERIA:
$criteria

LEARNED REAL-ARTIFACT EXAMPLES (flag these as VERDICT: FAIL):
$failStr

LEARNED CLEAN / FALSE-POSITIVE COUNTER-EXAMPLES (do NOT false-alarm on these; return VERDICT: PASS):
$passStr

Context: $expectedContext
Respond concisely: 2 factual sentences describing what is visible, then end with exactly 'VERDICT: PASS' (clean geometry) or 'VERDICT: FAIL - <artifact reason>'.
"@
}

$patrolLogPath = Join-Path $patrolRoot "patrol_run.log"
$script:patrolProcess = $null

function Send-Json($resp, $obj, [int]$status = 200) {
    $resp.StatusCode = $status
    $resp.ContentType = "application/json; charset=utf-8"
    $bytes = [System.Text.Encoding]::UTF8.GetBytes(($obj | ConvertTo-Json -Depth 8))
    $resp.OutputStream.Write($bytes, 0, $bytes.Length)
    $resp.Close()
}

function Get-MimeType([string]$ext) {
    switch ($ext.ToLowerInvariant()) {
        ".html" { return "text/html; charset=utf-8" }
        ".js"   { return "application/javascript; charset=utf-8" }
        ".css"  { return "text/css; charset=utf-8" }
        ".json" { return "application/json; charset=utf-8" }
        ".png"  { return "image/png" }
        ".jpg"  { return "image/jpeg" }
        ".jpeg" { return "image/jpeg" }
        ".svg"  { return "image/svg+xml" }
        ".webp" { return "image/webp" }
        ".md"   { return "text/plain; charset=utf-8" }
        ".txt"  { return "text/plain; charset=utf-8" }
        ".jsonl" { return "text/plain; charset=utf-8" }
        default { return "application/octet-stream" }
    }
}

$listener = [System.Net.HttpListener]::new()
$listener.Prefixes.Add("http://127.0.0.1:$Port/")
$listener.Start()
Write-Host "[ChimeraVisionHub] Listening on http://127.0.0.1:$Port/vision_review.html" -ForegroundColor Cyan

while ($listener.IsListening) {
    $ctx = $listener.GetContext()
    $req = $ctx.Request
    $resp = $ctx.Response
    $resp.Headers.Add("Access-Control-Allow-Origin", "*")
    $resp.Headers.Add("Access-Control-Allow-Methods", "GET, POST, OPTIONS")
    $resp.Headers.Add("Access-Control-Allow-Headers", "Content-Type")

    if ($req.HttpMethod -eq "OPTIONS") {
        $resp.StatusCode = 204
        $resp.Close()
        continue
    }

    $path = $req.Url.AbsolutePath

    try {
        if ($req.HttpMethod -eq "GET" -and $path -eq "/api/health") {
            $ol = Ensure-OllamaRunning
            $rubric = Read-Rubric
            Send-Json $resp @{
                ok = $true
                ollamaRunning = $ol.running
                models = $ol.models
                metrics = $rubric.metrics
                trainingCount = @($rubric.trainingExamples).Count
            }
            continue
        }

        if ($req.HttpMethod -eq "GET" -and $path -eq "/api/patrol-captures") {
            try { $null = & python (Join-Path $PSScriptRoot "vision_critic_core.py") --enforce-rate-limit 2>$null } catch {}
            $rubric = Read-Rubric
            $items = @()
            foreach ($bucket in @(@{ name = "pending"; dir = $pendingDir }, @{ name = "confirmed"; dir = $confirmedDir })) {
                $imgs = Get-ChildItem -Path $bucket.dir -File -Include *.png,*.jpg,*.jpeg -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 40
                foreach ($img in $imgs) {
                    $metaPath = [System.IO.Path]::ChangeExtension($img.FullName, ".json")
                    $meta = if (Test-Path $metaPath) { Get-Content $metaPath -Raw -Encoding UTF8 | ConvertFrom-Json } else { [PSCustomObject]@{} }
                    $b64 = [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($img.FullName))
                    $mime = if ($img.Extension -match "png") { "image/png" } else { "image/jpeg" }
                    $items += [ordered]@{
                        id = $img.BaseName
                        bucket = $bucket.name
                        filename = $img.Name
                        dataUrl = "data:$mime;base64,$b64"
                        dimension = if ($meta.dimension) { $meta.dimension } else { "Unknown" }
                        seed = if ($meta.seed) { $meta.seed } else { "Unknown" }
                        botId = if ($meta.botId) { $meta.botId } else { "PatrolBot" }
                        pos = if ($meta.pos) { $meta.pos } else { "" }
                        triggerReason = if ($meta.triggerReason) { $meta.triggerReason } else { "Patrol capture" }
                        localVerdict = if ($meta.localVerdict) { $meta.localVerdict } else { "UNAUDITED" }
                    }
                }
            }
            $dismissedCount = @(Get-ChildItem -Path $dismissedDir -File -Include *.png,*.jpg,*.jpeg -ErrorAction SilentlyContinue).Count
            Send-Json $resp @{
                ok = $true
                metrics = $rubric.metrics
                trainingCount = @($rubric.trainingExamples).Count
                trainingExamples = @($rubric.trainingExamples | Select-Object -Last 20)
                dismissedCount = $dismissedCount
                items = $items
            }
            continue
        }

        if ($req.HttpMethod -eq "GET" -and $path -eq "/favicon.ico") {
            $resp.StatusCode = 204
            $resp.Close()
            continue
        }

        if ($req.HttpMethod -eq "GET" -and -not $path.StartsWith("/api/")) {
            $rel = $path.TrimStart("/")
            if ([string]::IsNullOrWhiteSpace($rel)) { $rel = "vision_review.html" }
            $rel = [Uri]::UnescapeDataString($rel)
            $rootFull = [System.IO.Path]::GetFullPath($rootDir)
            $cleanRel = ($rel -replace '^(\.\./)+', '')
            $resolved = $null
            foreach ($tryPath in @(
                (Join-Path $dashDir $rel),
                (Join-Path (Join-Path $rootDir "docs") $cleanRel),
                (Join-Path $rootDir $cleanRel)
            )) {
                $full = [System.IO.Path]::GetFullPath($tryPath)
                if ($full.StartsWith($rootFull, [System.StringComparison]::OrdinalIgnoreCase) -and (Test-Path $full -PathType Leaf)) {
                    $resolved = $full
                    break
                }
            }
            if (-not $resolved) {
                $resp.StatusCode = 404
                $resp.Close()
                continue
            }
            $bytes = [System.IO.File]::ReadAllBytes($resolved)
            $resp.StatusCode = 200
            $resp.ContentType = Get-MimeType ([System.IO.Path]::GetExtension($resolved))
            $resp.OutputStream.Write($bytes, 0, $bytes.Length)
            $resp.Close()
            continue
        }

        $reader = [System.IO.StreamReader]::new($req.InputStream, [System.Text.Encoding]::UTF8)
        $body = $reader.ReadToEnd()
        $data = if ($body) { $body | ConvertFrom-Json } else { [PSCustomObject]@{} }

        if ($req.HttpMethod -eq "POST" -and $path -eq "/api/flag") {
            $rubric = Read-Rubric
            $nextNum = (@($rubric.trainingExamples).Count + 1).ToString("000")
            $trainId = "TRAIN-$nextNum"
            $box = $data.bbox
            $boxDesc = "bbox(x=$([math]::Round($box.x,3)),y=$([math]::Round($box.y,3)),w=$([math]::Round($box.w,3)),h=$([math]::Round($box.h,3)))"
            $newEntry = [ordered]@{
                id                 = $trainId
                date               = (Get-Date).ToString("yyyy-MM-dd")
                image              = "$($data.image)"
                expectedValidation = "Unobstructed, defect-free render in $boxDesc"
                actualDepiction    = "$($data.target) flagged $boxDesc : $($data.note)"
                expectedVerdict    = "FAIL"
                lesson             = "$($data.note)"
            }
            $rubric.trainingExamples = @($rubric.trainingExamples) + $newEntry
            Save-Rubric $rubric

            $ideas = "Saved $trainId to docs/VISION_CRITIC_RUBRIC.json."
            try {
                $null = Ensure-OllamaRunning
                $prompt = "Project Chimera visual defect flagged ($trainId): image=$($data.image), $boxDesc, failed=$($data.target), note=$($data.note). Give root cause + 3 concrete prototype fix ideas."
                $oBody = @{ model = $Model; prompt = $prompt; stream = $false } | ConvertTo-Json -Depth 3
                $oResp = Invoke-RestMethod -Uri "http://127.0.0.1:11434/api/generate" -Method Post -Body $oBody -ContentType "application/json" -TimeoutSec 25 -ErrorAction Stop
                if ($oResp.response) { $ideas = $oResp.response.Trim() }
            } catch {}

            Send-Json $resp @{ trainId = $trainId; ideas = $ideas }
            continue
        }

        if ($req.HttpMethod -eq "POST" -and $path -eq "/api/patrol-review") {
            $rubric = Read-Rubric
            $fname = Split-Path -Leaf "$($data.filename)"
            $srcImg = Join-Path $pendingDir $fname
            if (-not (Test-Path $srcImg)) {
                Send-Json $resp @{ ok = $false; error = "Pending capture not found: $fname" } 404
                continue
            }
            $srcMeta = [System.IO.Path]::ChangeExtension($srcImg, ".json")
            $isConfirm = ($data.decision -eq "confirm_glitch")
            $destDir = if ($isConfirm) { $confirmedDir } else { $dismissedDir }
            $destImg = Join-Path $destDir $fname
            Move-Item -Path $srcImg -Destination $destImg -Force
            if (Test-Path $srcMeta) {
                Move-Item -Path $srcMeta -Destination ([System.IO.Path]::ChangeExtension($destImg, ".json")) -Force
            }

            $nextNum = (@($rubric.trainingExamples).Count + 1).ToString("000")
            $trainId = "TRAIN-$nextNum"
            $note = if ($data.note) { "$($data.note)".Trim() } else { if ($isConfirm) { "Confirmed real geometry/rendering glitch." } else { "False positive: clean terrain/water, not a glitch." } }
            $newEntry = [ordered]@{
                id                 = $trainId
                date               = (Get-Date).ToString("yyyy-MM-dd")
                image              = "TESTS/proofs/glitch_patrol/$(if ($isConfirm) { 'confirmed' } else { 'dismissed' })/$fname"
                expectedValidation = "Bot glitch patrol triage ($($data.dimension))"
                actualDepiction    = $note
                expectedVerdict    = if ($isConfirm) { "FAIL" } else { "PASS" }
                lesson             = if ($isConfirm) { "REAL GLITCH: $note" } else { "FALSE POSITIVE COUNTER-EXAMPLE: $note — Do NOT flag scenes like this." }
            }
            $rubric.trainingExamples = @($rubric.trainingExamples) + $newEntry
            Save-Rubric $rubric

            if ($isConfirm) {
                $logLine = (@{ ts = (Get-Date).ToString("o"); trainId = $trainId; file = $fname; dimension = $data.dimension; pos = $data.pos; note = $note } | ConvertTo-Json -Compress)
                Add-Content -Path $confirmedLog -Value $logLine -Encoding UTF8
            }
            Send-Json $resp @{ ok = $true; trainId = $trainId; decision = $data.decision; trainingCount = @($rubric.trainingExamples).Count }
            continue
        }

        if ($req.HttpMethod -eq "POST" -and $path -eq "/api/vision-test") {
            $ol = Ensure-OllamaRunning
            if (-not $ol.running) {
                Send-Json $resp @{ ok = $false; error = "Local Ollama could not be started on port 11434." } 503
                continue
            }
            $rubric = Read-Rubric
            $modelToUse = if ($data.model) { "$($data.model)" } else { $DefaultVisionModel }
            $b64 = "$($data.imageBase64)" -replace '^data:image/[^;]+;base64,', ''
            $prompt = Build-VisionPrompt $rubric ($(if ($data.context) { "$($data.context)" } else { "User-uploaded screenshot test for broken geometry, inside-out faces, terrain holes, or fluid disc artifacts." }))
            $oBody = @{ model = $modelToUse; prompt = $prompt; images = @($b64); stream = $false } | ConvertTo-Json -Depth 4
            $oResp = Invoke-RestMethod -Uri "http://127.0.0.1:11434/api/generate" -Method Post -Body $oBody -ContentType "application/json" -TimeoutSec 90 -ErrorAction Stop
            $raw = "$($oResp.response)".Trim()
            $isArtifact = ($raw -match 'VERDICT:\s*FAIL') -or ($raw -notmatch 'VERDICT:\s*PASS')
            Send-Json $resp @{
                ok = $true
                model = $modelToUse
                verdict = if ($isArtifact) { "ARTIFACT" } else { "CLEAN" }
                rawResponse = $raw
                rubricVersion = $rubric.version
                trainingCount = @($rubric.trainingExamples).Count
                metrics = $rubric.metrics
            }
            continue
        }

        if ($req.HttpMethod -eq "POST" -and $path -eq "/api/vision-feedback") {
            $rubric = Read-Rubric
            $outcome = "$($data.outcome)"
            $note = "$($data.note)".Trim()
            if ($outcome -eq "correct") {
                $rubric.metrics.correct = [int]$rubric.metrics.correct + 1
                Save-Rubric $rubric
                Send-Json $resp @{ ok = $true; metrics = $rubric.metrics; trainingCount = @($rubric.trainingExamples).Count; trainingExamples = @($rubric.trainingExamples | Select-Object -Last 20) }
                continue
            }

            $b64 = "$($data.imageBase64)" -replace '^data:image/[^;]+;base64,', ''
            $nextNum = (@($rubric.trainingExamples).Count + 1).ToString("000")
            $trainId = "TRAIN-$nextNum"
            $imgName = "${trainId}_upload.png"
            if ($b64) {
                [System.IO.File]::WriteAllBytes((Join-Path $trainingDir $imgName), [Convert]::FromBase64String($b64))
            }

            $isMissed = ($outcome -eq "missed_artifact")
            if ($isMissed) {
                $rubric.metrics.missedArtifacts = [int]$rubric.metrics.missedArtifacts + 1
            } else {
                $rubric.metrics.falsePositives = [int]$rubric.metrics.falsePositives + 1
            }

            $lesson = if ($isMissed) {
                if ($note) { "MISSED ARTIFACT: $note — MUST flag as VERDICT: FAIL." } else { "MISSED ARTIFACT: Model said CLEAN on a broken geometry/glitch image; MUST flag as VERDICT: FAIL." }
            } else {
                if ($note) { "FALSE POSITIVE COUNTER-EXAMPLE: $note — Adjust opposite: do NOT flag clean scenes like this (VERDICT: PASS)." } else { "FALSE POSITIVE COUNTER-EXAMPLE: Model flagged a clean image as artifact; adjust opposite and return VERDICT: PASS." }
            }

            $newEntry = [ordered]@{
                id                 = $trainId
                date               = (Get-Date).ToString("yyyy-MM-dd")
                image              = "TESTS/proofs/glitch_patrol/training/$imgName"
                expectedValidation = "User upload calibration ($($data.model))"
                actualDepiction    = $note
                expectedVerdict    = if ($isMissed) { "FAIL" } else { "PASS" }
                lesson             = $lesson
            }
            $rubric.trainingExamples = @($rubric.trainingExamples) + $newEntry
            Save-Rubric $rubric
            Send-Json $resp @{ ok = $true; trainId = $trainId; metrics = $rubric.metrics; trainingCount = @($rubric.trainingExamples).Count; trainingExamples = @($rubric.trainingExamples | Select-Object -Last 20) }
            continue
        }

        if ($req.HttpMethod -eq "GET" -and $path -eq "/api/patrol-status") {
            $running = ($null -ne $script:patrolProcess) -and (-not $script:patrolProcess.HasExited)
            $tail = if (Test-Path $patrolLogPath) { @(Get-Content $patrolLogPath -Tail 8 -ErrorAction SilentlyContinue) -join "`n" } else { "" }
            Send-Json $resp @{
                ok = $true
                running = $running
                pid = if ($null -ne $script:patrolProcess) { $script:patrolProcess.Id } else { $null }
                exitCode = if ($null -ne $script:patrolProcess -and $script:patrolProcess.HasExited) { $script:patrolProcess.ExitCode } else { $null }
                logTail = $tail
            }
            continue
        }

        if ($req.HttpMethod -eq "POST" -and $path -eq "/api/start-patrol") {
            $running = ($null -ne $script:patrolProcess) -and (-not $script:patrolProcess.HasExited)
            if ($running) {
                Send-Json $resp @{ ok = $true; alreadyRunning = $true; pid = $script:patrolProcess.Id; message = "AI Patrol is already running (PID $($script:patrolProcess.Id))." }
                continue
            }
            $ol = Ensure-OllamaRunning
            $patrolScript = Join-Path $PSScriptRoot "patrol_moondream_vision_critic.ps1"
            $targetFolder = if ($data.targetFolder) { "$($data.targetFolder)" } else { "TESTS/proofs/51_radial_hollow_earth" }
            $expected = if ($data.expectedValidation) { "$($data.expectedValidation)" } else { "Hollow Earth & Test Seed terrain/flora/shader render without inside-out faces, missing floors, or solid HUD occlusion." }
            $cmd = "& '$patrolScript' -TargetFolder '$targetFolder' -ExpectedValidation '$expected' *>&1 | Tee-Object -FilePath '$patrolLogPath'"
            $script:patrolProcess = Start-Process powershell -WindowStyle Hidden -PassThru -ArgumentList @("-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", $cmd)
            Send-Json $resp @{
                ok = $true
                started = $true
                pid = $script:patrolProcess.Id
                ollamaRunning = $ol.running
                message = "Started AI Patrol (PID $($script:patrolProcess.Id)) scanning $targetFolder."
            }
            continue
        }

        Send-Json $resp @{ ok = $false; error = "Unknown endpoint: $path" } 404
    } catch {
        Send-Json $resp @{ ok = $false; error = $_.Exception.Message } 500
    }
}
