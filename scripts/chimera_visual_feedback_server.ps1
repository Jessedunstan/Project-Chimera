<#
.SYNOPSIS
    Local Visual Feedback & Prototype Ideation Server for the Chimera Hub (127.0.0.1:18999).
.DESCRIPTION
    Listens for POST /api/flag from chimera_visual_feedback.js on any Chimera Hub page,
    appends a new TRAIN-XXX entry to docs/VISION_CRITIC_RUBRIC.json, and queries local Ollama
    for root-cause research + 3 prototype fix ideas.
#>

param(
    [int]$Port = 18999,
    [string]$Model = "llama3.2:1b"
)

$ErrorActionPreference = "Continue"
$rootDir = Split-Path -Parent $PSScriptRoot
$rubricPath = Join-Path $rootDir "docs/VISION_CRITIC_RUBRIC.json"

$listener = [System.Net.HttpListener]::new()
$listener.Prefixes.Add("http://127.0.0.1:$Port/")
$listener.Start()
Write-Host "[ChimeraVisualFeedback] Listening on http://127.0.0.1:$Port/ (Ctrl+C to stop)" -ForegroundColor Cyan

while ($listener.IsListening) {
    $ctx = $listener.GetContext()
    $req = $ctx.Request
    $resp = $ctx.Response
    $resp.Headers.Add("Access-Control-Allow-Origin", "*")
    $resp.Headers.Add("Access-Control-Allow-Methods", "POST, OPTIONS")
    $resp.Headers.Add("Access-Control-Allow-Headers", "Content-Type")

    if ($req.HttpMethod -eq "OPTIONS") {
        $resp.StatusCode = 204
        $resp.Close()
        continue
    }

    if ($req.HttpMethod -eq "POST" -and $req.Url.AbsolutePath -eq "/api/flag") {
        $reader = [System.IO.StreamReader]::new($req.InputStream, [System.Text.Encoding]::UTF8)
        $body = $reader.ReadToEnd()
        $data = $body | ConvertFrom-Json

        $rubric = Get-Content $rubricPath -Raw -Encoding UTF8 | ConvertFrom-Json
        $nextNum = ($rubric.trainingExamples.Count + 1).ToString("000")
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
        $rubric.trainingExamples += $newEntry
        $utf8Bom = New-Object System.Text.UTF8Encoding($true)
        [System.IO.File]::WriteAllText($rubricPath, ($rubric | ConvertTo-Json -Depth 6), $utf8Bom)

        $ideas = "Saved $trainId to docs/VISION_CRITIC_RUBRIC.json. Ollama offline — paste the /fix-this prompt into Antigravity to research & prototype fixes."
        try {
            $prompt = "Project Chimera visual defect flagged ($trainId): image=$($data.image), $boxDesc, failed=$($data.target), note=$($data.note). Give root cause + 3 concrete prototype fix ideas."
            $oBody = @{ model = $Model; prompt = $prompt; stream = $false } | ConvertTo-Json -Depth 3
            $oResp = Invoke-RestMethod -Uri "http://127.0.0.1:11434/api/generate" -Method Post -Body $oBody -ContentType "application/json" -TimeoutSec 25 -ErrorAction Stop
            if ($oResp.response) { $ideas = $oResp.response.Trim() }
        } catch {}

        $outBytes = [System.Text.Encoding]::UTF8.GetBytes((@{ trainId = $trainId; ideas = $ideas } | ConvertTo-Json -Depth 3))
        $resp.ContentType = "application/json"
        $resp.OutputStream.Write($outBytes, 0, $outBytes.Length)
        $resp.Close()
        Write-Host "[Logged $trainId] $($data.image) ($boxDesc)" -ForegroundColor Green
    } else {
        $resp.StatusCode = 404
        $resp.Close()
    }
}
