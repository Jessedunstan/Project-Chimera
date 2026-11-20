<#
.SYNOPSIS
    Automated 4-Waypoint Camera Tour & Living History Proof Harvester for Project Chimera.
.DESCRIPTION
    Launches Godot with --capture-history-proof to verify 4 distinct spatial waypoints:
    (1) Surface Settlement & Shelter,
    (2) Cavern Layer 1 Spore Forest,
    (3) Magma Caldera & Geothermal Depths,
    (4) Necromancer Spire Tower & Inscribed Death Slab.
    Saves visual proof to docs/dashboard/design_lab/testing/phase9_living_history/.
#>

$ErrorActionPreference = "Stop"
$OutputEncoding = [System.Text.Encoding]::UTF8
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$GodotExe = "C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
$ProjectDir = "$PSScriptRoot\..\src\Chimera.Presentation.Godot"
$TargetDir = "$PSScriptRoot\..\docs\dashboard/design_lab\testing\phase9_living_history"

if (-not (Test-Path $TargetDir)) {
    New-Item -ItemType Directory -Path $TargetDir -Force | Out-Null
}

Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "  PROJECT CHIMERA -- 4-WAYPOINT LIVING HISTORY CAMERA TOUR PROOF" -ForegroundColor Cyan
Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "Launching Godot to verify 4 living history waypoints..." -ForegroundColor Yellow

$proc = Start-Process -FilePath $GodotExe `
    -ArgumentList "--path `"$ProjectDir`" res://Scenes/World.tscn -- --capture-history-proof" `
    -PassThru -Wait

Write-Host "Godot finished with exit code: $($proc.ExitCode)" -ForegroundColor $(if ($proc.ExitCode -eq 0) { "Green" } else { "Red" })

$capturedFiles = Get-ChildItem -Path $TargetDir -Filter "*.png"
Write-Host "Captured Proof Screenshots: $($capturedFiles.Count)" -ForegroundColor Cyan
foreach ($f in $capturedFiles) {
    Write-Host " - $($f.Name) ($($f.Length) bytes, LastWrite: $($f.LastWriteTime))" -ForegroundColor White
}

if ($capturedFiles.Count -ge 4 -and $proc.ExitCode -eq 0) {
    Write-Host "[SUCCESS] All 4 Living History waypoints harvested successfully!" -ForegroundColor Green
    exit 0
} else {
    Write-Host "[WARNING] Expected at least 4 screenshots, found $($capturedFiles.Count)." -ForegroundColor Yellow
    exit 1
}
