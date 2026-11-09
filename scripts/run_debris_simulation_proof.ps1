<#
.SYNOPSIS
    Automated In-Game Loose Debris Physics Proof Harvester for Project Chimera Design Lab.
.DESCRIPTION
    Launches Godot directly into Scenes/UnifiedPhysicsWorld.tscn with --test-debris.
    Executes a high-load structural cantilever rupture, simulates falling granular rubble
    accelerating under gravity, captures five high-resolution proof screenshots across key
    milestones (initial, rupture, mid-air falling, ground impact, and settled angle-of-repose pile),
    and cleanly terminates.
#>

$ErrorActionPreference = "Stop"
$OutputEncoding = [System.Text.Encoding]::UTF8
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$GodotExe = "C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
$ProjectDir = "$PSScriptRoot\..\src\Chimera.Presentation.Godot"
$TargetDir = "$PSScriptRoot\..\docs\dashboard\design_lab\testing\02_unified_lattice_physics"

Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "  PROJECT CHIMERA -- LOOSE DEBRIS PHYSICS PROOF HARVESTER" -ForegroundColor Cyan
Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "Launching Godot to execute loose debris fracture, fall & repose simulation..." -ForegroundColor Yellow

$proc = Start-Process -FilePath $GodotExe `
    -ArgumentList "--path `"$ProjectDir`" Scenes/UnifiedPhysicsWorld.tscn -- --test-debris" `
    -PassThru -Wait

Write-Host "Godot simulation finished with exit code: $($proc.ExitCode)" -ForegroundColor $(if ($proc.ExitCode -eq 0) { "Green" } else { "Red" })

$capturedFiles = Get-ChildItem -Path $TargetDir -Filter "screenshot_debris_*.png"
Write-Host "Captured Proof Screenshots: $($capturedFiles.Count)" -ForegroundColor Cyan
foreach ($f in $capturedFiles) {
    Write-Host " - $($f.Name) ($($f.Length) bytes, LastWrite: $($f.LastWriteTime))" -ForegroundColor White
}

if ($capturedFiles.Count -ge 5 -and $proc.ExitCode -eq 0) {
    Write-Host "[SUCCESS] All 5 loose debris verification screenshots harvested successfully!" -ForegroundColor Green
    exit 0
} else {
    Write-Host "[WARNING] Expected 5 screenshots, found $($capturedFiles.Count)." -ForegroundColor Yellow
    exit 1
}
