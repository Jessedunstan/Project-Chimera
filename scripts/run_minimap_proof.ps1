<#
.SYNOPSIS
    Automated Tactile Radar Mini-Map HUD Proof Harvester for Project Chimera.
.DESCRIPTION
    Launches Godot with --capture-minimap-proof to verify that the circular radar mini-map HUD
    renders live procedural stratigraphy elevations, water bodies, cardinal points, and player heading arrow,
    saving visual proof to docs/dashboard/design_lab/testing/minimap_hud/.
#>

$ErrorActionPreference = "Stop"
$OutputEncoding = [System.Text.Encoding]::UTF8
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$GodotExe = "C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
$ProjectDir = "$PSScriptRoot\..\src\Chimera.Presentation.Godot"
$TargetDir = "$PSScriptRoot\..\docs\dashboard\design_lab\testing\minimap_hud"

if (-not (Test-Path $TargetDir)) {
    New-Item -ItemType Directory -Path $TargetDir -Force | Out-Null
}

Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "  PROJECT CHIMERA -- TACTILE RADAR MINI-MAP HUD PROOF HARVESTER" -ForegroundColor Cyan
Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "Launching Godot to verify live radar mini-map HUD..." -ForegroundColor Yellow

$proc = Start-Process -FilePath $GodotExe `
    -ArgumentList "--path `"$ProjectDir`" res://Scenes/World.tscn -- --capture-minimap-proof" `
    -PassThru -Wait

Write-Host "Godot finished with exit code: $($proc.ExitCode)" -ForegroundColor $(if ($proc.ExitCode -eq 0) { "Green" } else { "Red" })

$capturedFiles = Get-ChildItem -Path $TargetDir -Filter "*.png"
Write-Host "Captured Proof Screenshots: $($capturedFiles.Count)" -ForegroundColor Cyan
foreach ($f in $capturedFiles) {
    Write-Host " - $($f.Name) ($($f.Length) bytes, LastWrite: $($f.LastWriteTime))" -ForegroundColor White
}

if ($capturedFiles.Count -ge 1 -and $proc.ExitCode -eq 0) {
    Write-Host "[SUCCESS] Mini-Map HUD proof screenshot harvested successfully!" -ForegroundColor Green
    exit 0
} else {
    Write-Host "[WARNING] Expected at least 1 screenshot, found $($capturedFiles.Count)." -ForegroundColor Yellow
    exit 1
}
