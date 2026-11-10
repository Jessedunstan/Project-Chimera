# ==============================================================================
# Project Chimera -- Automated Proof Harvester for Scenario 11
# Runs the isolated Lab Presentation Sandbox with ContinuousVoxelSlidersProvingGround,
# captures proof screenshot, and performs local multimodal AI vision audit via Ollama Moondream.
# ==============================================================================
$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = (Resolve-Path "$PSScriptRoot\..").Path
$testingDir = Join-Path $repoRoot "docs\dashboard\design_lab\testing\11_continuous_voxel_sliders"
$screenshotPath = Join-Path $testingDir "screenshot_continuous_sliders_proof.png"
$godotExe = "C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"

Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "  SCENARIO 11 PROOF HARVESTER & VISION AUDIT" -ForegroundColor Cyan
Write-Host "===================================================================" -ForegroundColor Cyan

# 1. Sync and Build Isolated Lab Sandbox
Write-Host "Step 1: Syncing and building isolated Lab Presentation Sandbox..." -ForegroundColor Yellow
& "$repoRoot\scripts\sync_lab_sandbox.ps1" -Build -Scene "ContinuousVoxelSlidersProvingGround.tscn"
if ($LASTEXITCODE -ne 0) {
    Write-Error "Sandbox build failed!"
    exit 1
}

# 2. Run Headless Proof Capture
Write-Host "`nStep 2: Launching Godot headless proof harvester..." -ForegroundColor Yellow
$sandboxDir = Join-Path $repoRoot "src\Staging\_LabPresentationSandbox"
& $godotExe --path $sandboxDir res://Scenes/ContinuousVoxelSlidersProvingGround.tscn --capture-proof-and-exit
Start-Sleep -Seconds 2

if (-not (Test-Path $screenshotPath)) {
    Write-Error "Screenshot was not generated at: $screenshotPath"
    exit 1
}

$fileInfo = Get-Item $screenshotPath
Write-Host "  [SUCCESS] Harvested proof screenshot: $($fileInfo.Name) ($($fileInfo.Length) bytes)" -ForegroundColor Green

# 3. Multimodal Vision Audit via Ollama Moondream
Write-Host "`nStep 3: Running Multimodal AI Vision Audit (Moondream)..." -ForegroundColor Yellow
try {
    $imgBytes = [System.IO.File]::ReadAllBytes($screenshotPath)
    $b64 = [Convert]::ToBase64String($imgBytes)
    $body = @{
        model = "moondream"
        prompt = "Describe this 3D voxel game screenshot in detail. What terrain, paths, colors, water pool, and HUD text do you see?"
        stream = $false
        images = @($b64)
    } | ConvertTo-Json

    $response = Invoke-RestMethod -Uri "http://localhost:11434/api/generate" -Method Post -Body $body -ContentType "application/json"
    Write-Host "  [Moondream Audit]:" -ForegroundColor Cyan
    Write-Host "  $($response.response)" -ForegroundColor Gray
} catch {
    Write-Warning "Moondream vision audit skipped or Ollama offline: $_"
}

Write-Host "`nProof harvest and vision audit complete!" -ForegroundColor Green
