<#
.SYNOPSIS
    Strict Evolvable Vision Critic & Visual Gate Auditor for Project Chimera.
.DESCRIPTION
    Loads docs/VISION_CRITIC_RUBRIC.json (evolvable prompt + hard-reject criteria + user training examples),
    runs real pixel/dimension/HUD-occlusion optical checks via System.Drawing, and queries local Ollama vision
    (moondream/llava). FAILS CLOSED (never rubber-stamps PASS) when Ollama is offline, when ExpectedValidation
    is missing, or when the model/optical check detects occlusion or defects.
#>

param(
    [string]$TargetFolder = "TESTS/proofs",
    [string]$SpecificImage = "",
    [string]$ExpectedValidation = "",
    [string]$RubricPath = "docs/VISION_CRITIC_RUBRIC.json",
    [string]$VisionModel = "qwen2.5vl:3b"
)

$ErrorActionPreference = "Continue"
$OutputEncoding = [System.Text.Encoding]::UTF8
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

Add-Type -AssemblyName System.Drawing

$parentDir = Split-Path -Path $PSScriptRoot -Parent
$resolvedRubric = [System.IO.Path]::GetFullPath((Join-Path $parentDir $RubricPath))
if (-not (Test-Path $resolvedRubric)) {
    Write-Error "Missing evolvable vision rubric: $resolvedRubric"
    exit 1
}
$rubric = Get-Content -Path $resolvedRubric -Raw -Encoding UTF8 | ConvertFrom-Json

Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "  PROJECT CHIMERA -- EVOLVABLE VISION CRITIC (RUBRIC v$($rubric.version))" -ForegroundColor Cyan
Write-Host "===================================================================" -ForegroundColor Cyan

$ollamaCandidates = @("http://127.0.0.1:11434", "http://localhost:11434")
if ($env:OLLAMA_HOST) {
    $envHost = $env:OLLAMA_HOST.Trim()
    if ($envHost -notmatch '^https?://') { $envHost = "http://$envHost" }
    $envHost = $envHost.TrimEnd('/') -replace '://0\.0\.0\.0(:|$)', '://127.0.0.1$1'
    $ollamaCandidates = @($envHost) + $ollamaCandidates | Select-Object -Unique
}

$ollamaUri = $ollamaCandidates[0]
$ollamaRunning = $false
$ollamaErrors = @()
foreach ($candidate in $ollamaCandidates) {
    try {
        $ver = Invoke-RestMethod -Uri "$candidate/api/version" -TimeoutSec 5 -ErrorAction Stop
        $ollamaUri = $candidate
        Write-Host "[Ollama] Service active ($ollamaUri): version $($ver.version)" -ForegroundColor Green
        $ollamaRunning = $true
        break
    } catch {
        $ollamaErrors += "${candidate}/api/version -> $($_.Exception.Message)"
        try {
            $tags = Invoke-RestMethod -Uri "$candidate/api/tags" -TimeoutSec 5 -ErrorAction Stop
            $ollamaUri = $candidate
            $modelCount = @($tags.models).Count
            Write-Host "[Ollama] Service active ($ollamaUri): $modelCount model(s) via /api/tags" -ForegroundColor Green
            $ollamaRunning = $true
            break
        } catch {
            $ollamaErrors += "${candidate}/api/tags -> $($_.Exception.Message)"
        }
    }
}
if (-not $ollamaRunning) {
    Write-Host "[Ollama] Service offline on port 11434 (FAIL-CLOSED: will NOT rubber-stamp PASS)." -ForegroundColor Red
    if ($ollamaErrors.Count -gt 0) {
        Write-Host "[Ollama] Probe details: $($ollamaErrors[0])" -ForegroundColor DarkYellow
    }
}

$resolvedTarget = [System.IO.Path]::GetFullPath((Join-Path $parentDir $TargetFolder))
$patrolPendingDir = Join-Path $parentDir "TESTS/proofs/glitch_patrol/pending"
$patrolConfirmedDir = Join-Path $parentDir "TESTS/proofs/glitch_patrol/confirmed"
$patrolDismissedDir = Join-Path $parentDir "TESTS/proofs/glitch_patrol/dismissed"
foreach ($d in @($patrolPendingDir, $patrolConfirmedDir, $patrolDismissedDir)) {
    if (-not (Test-Path $d)) { New-Item -ItemType Directory -Path $d -Force | Out-Null }
}
$imagesToAudit = @()
if ($SpecificImage -ne "" -and (Test-Path $SpecificImage)) {
    $imagesToAudit += (Get-Item $SpecificImage)
} else {
    $imagesToAudit = Get-ChildItem -Path $resolvedTarget -Recurse -Filter "*.png" |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 5
}

$auditResults = @()
$anyFailed = $false

# Build evolvable prompt from rubric + training examples
$rejectText = ($rubric.hardRejectCriteria | ForEach-Object { "- $_" }) -join "`n"
$trainText = ($rubric.trainingExamples | ForEach-Object {
    "- [$($_.id)] Expected: $($_.expectedValidation) | Saw: $($_.actualDepiction) | Verdict: $($_.expectedVerdict) ($($_.lesson))"
}) -join "`n"

foreach ($img in $imagesToAudit) {
    $kb = [math]::Round($img.Length / 1024, 1)
    $relPath = if ($img.FullName.StartsWith($resolvedTarget)) { $img.FullName.Substring($resolvedTarget.Length).TrimStart('\', '/') } else { $img.Name }
    $reportItem = [ordered]@{
        fileName           = $img.Name
        relativePath       = $relPath
        fileSizeBytes      = $img.Length
        timestamp          = (Get-Date).ToString("o")
        rubricVersion      = $rubric.version
        expectedValidation = $ExpectedValidation
        depicted           = ""
        verdict            = "FAIL"
        checks             = @()
    }

    # 1. Real Optical Pixel & Resolution Audit (System.Drawing)
    $opticalOk = $true
    if ($img.Length -lt 1024) {
        $opticalOk = $false
        $reportItem.checks += "FAIL: File size < 1 KB ($kb KB)."
    } else {
        try {
            $bmp = [System.Drawing.Bitmap]::new($img.FullName)
            $w = $bmp.Width; $h = $bmp.Height
            $reportItem.checks += "Resolution: ${w}x${h} ($kb KB)."
            if ($w -lt 640 -or $h -lt 360) {
                $opticalOk = $false
                $reportItem.checks += "FAIL: Resolution below minimum 640x360."
            }
            # Sample 24x16 grid for blank-frame variance & dark-HUD-overlay occlusion ratio
            $darkHudPixels = 0; $samples = 0; $lumaSum = 0.0; $lumaSqSum = 0.0
            for ($gy = 0; $gy -lt 16; $gy++) {
                $py = [int](($gy + 0.5) * $h / 16.0)
                for ($gx = 0; $gx -lt 24; $gx++) {
                    $px = [int](($gx + 0.5) * $w / 24.0)
                    $c = $bmp.GetPixel($px, $py)
                    $luma = (0.299 * $c.R + 0.587 * $c.G + 0.114 * $c.B) / 255.0
                    $lumaSum += $luma; $lumaSqSum += ($luma * $luma); $samples++
                    # Detect dark slate debug overlay backdrop (R,G,B all in [10..58, 10..62, 14..72])
                    if ($c.R -ge 10 -and $c.R -le 58 -and $c.G -ge 10 -and $c.G -le 62 -and $c.B -ge 14 -and $c.B -le 72) {
                        $darkHudPixels++
                    }
                }
            }
            $bmp.Dispose()
            $mean = $lumaSum / $samples
            $variance = ($lumaSqSum / $samples) - ($mean * $mean)
            $darkRatio = $darkHudPixels / [double]$samples
            $reportItem.checks += ("Optical luma mean={0:F3}, var={1:F4}, darkOverlayRatio={2:P1}." -f $mean, $variance, $darkRatio)
            if ($variance -lt 0.0005) {
                $opticalOk = $false
                $reportItem.checks += "FAIL: Blank or near-uniform framebuffer (variance < 0.0005)."
            }
            if ($darkRatio -gt 0.45) {
                $opticalOk = $false
                $reportItem.checks += ("FAIL: Heavy dark HUD/debug overlay occlusion detected ({0:P1} > 45%)." -f $darkRatio)
            }
        } catch {
            $opticalOk = $false
            $reportItem.checks += "FAIL: Corrupt/unreadable image: $($_.Exception.Message)"
        }
    }

    # 2. Require explicit ExpectedValidation for gate pass
    if ([string]::IsNullOrWhiteSpace($ExpectedValidation)) {
        $reportItem.verdict = "UNVERIFIED_FAIL"
        $reportItem.checks += "FAIL: No -ExpectedValidation criterion provided (cannot pass visual gate without explicit validation target)."
        $anyFailed = $true
    } elseif (-not $opticalOk) {
        $reportItem.verdict = "FAIL"
        $anyFailed = $true
    } elseif ($ollamaRunning) {
        try {
            $b64 = [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($img.FullName))
            $fullPrompt = "$($rubric.systemPrompt)`n`nHard Reject Criteria:`n$rejectText`n`nPrior Training Lessons:`n$trainText`n`nExpected Validation:`n$ExpectedValidation"
            $payload = @{
                model  = $VisionModel
                prompt = $fullPrompt
                stream = $false
                think  = $false
                images = @($b64)
            } | ConvertTo-Json -Depth 4
            $resp = Invoke-RestMethod -Uri "$ollamaUri/api/generate" -Method Post -Body $payload -ContentType "application/json" -TimeoutSec 45
            $text = "$($resp.response)".Trim()
            $reportItem.depicted = $text
            $reportItem.checks += "Vision ($VisionModel): $text"
            if ($text -match 'VERDICT:\s*PASS\b' -and $text -notmatch 'VERDICT:\s*FAIL\b') {
                $reportItem.verdict = "PASS"
            } else {
                $reportItem.verdict = "FAIL"
                $anyFailed = $true
            }
        } catch {
            $reportItem.verdict = "UNVERIFIED_FAIL"
            $reportItem.checks += "FAIL: Vision model query failed: $($_.Exception.Message)"
            $anyFailed = $true
        }
    } else {
        $reportItem.verdict = "UNVERIFIED_FAIL"
        $reportItem.checks += "FAIL-CLOSED: Local vision model offline; requires multimodal agent/human visual inspection before passing."
        $anyFailed = $true
    }

    Write-Host "[$($reportItem.verdict)] $($img.Name) -- $($reportItem.checks[-1])" -ForegroundColor $(if ($reportItem.verdict -eq "PASS") { "Green" } else { "Red" })
    if ($reportItem.verdict -ne "PASS") {
        $qName = "patrol_$($img.Name)"
        $alreadyTriaged = (Test-Path (Join-Path $patrolConfirmedDir $qName)) -or (Test-Path (Join-Path $patrolDismissedDir $qName))
        if (-not $alreadyTriaged) {
            $destPng = Join-Path $patrolPendingDir $qName
            Copy-Item -Path $img.FullName -Destination $destPng -Force
            $meta = [ordered]@{
                dimension     = if ($img.Name -match 'hollow_earth|radial') { "HollowEarth" } else { "Overworld" }
                seed          = "3249654f4f44954"
                botId         = "VisionPatrol ($VisionModel)"
                pos           = $relPath
                triggerReason = ($reportItem.checks[-1] -replace '\s+', ' ').Substring(0, [Math]::Min(180, ($reportItem.checks[-1] -replace '\s+', ' ').Length))
                localVerdict  = $reportItem.verdict
            }
            $meta | ConvertTo-Json -Depth 3 | Set-Content -Path ([System.IO.Path]::ChangeExtension($destPng, ".json")) -Encoding UTF8
        }
    }
    $auditResults += $reportItem
}

$reportJsonPath = Join-Path $resolvedTarget "vision_critic_report.json"
$auditResults | ConvertTo-Json -Depth 5 | Set-Content -Path $reportJsonPath -Encoding UTF8
Write-Host "Vision Critic QA Report exported to: $reportJsonPath" -ForegroundColor Cyan

if ($anyFailed) { exit 1 } else { exit 0 }
