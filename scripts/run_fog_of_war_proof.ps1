<#
.SYNOPSIS
    Automated In-Game 3D Subterranean Fog of War & Anti-Cheat Occlusion Proof Harvester for Project Chimera Design Lab.
.DESCRIPTION
    Launches Godot directly into Scenes/FogOfWarProvingGround.tscn with --capture-proof-and-exit.
    Executes automated subterranean fog of war cycles:
    1. Baseline ambient monitoring: unmined mountain ridge occluding secret subterranean chamber (#08080A).
    2. Dynamic pickaxe excavation: tunnel breaches mountain, line of sight illuminates secret chamber and gold ore.
    3. Anti-cheat Z-slice cutaway verification: slicing mountain down demonstrates pitch-black cutaway stone preventing scouting.
    Captures proof screenshots to docs/dashboard/design_lab/testing/07_subterranean_fog_of_war/ and cleanly exits with exit code 0.
#>

$ErrorActionPreference = "Stop"
$OutputEncoding = [System.Text.Encoding]::UTF8
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$GodotExe = "C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
$ProjectDir = "$PSScriptRoot\..\src\Chimera.Presentation.Godot"
$TargetDir = "$PSScriptRoot\..\docs\dashboard\design_lab\testing\07_subterranean_fog_of_war"

if (-not (Test-Path $TargetDir)) {
    New-Item -ItemType Directory -Path $TargetDir -Force | Out-Null
}

Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "  PROJECT CHIMERA -- SUBTERRANEAN FOG OF WAR PROOF HARVESTER" -ForegroundColor Cyan
Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "Launching Godot to execute 3D Fog of War proofs..." -ForegroundColor Yellow

$proc = Start-Process -FilePath $GodotExe `
    -ArgumentList "--path `"$ProjectDir`" Scenes/FogOfWarProvingGround.tscn -- --capture-proof-and-exit" `
    -PassThru -Wait

Write-Host "Godot simulation finished with exit code: $($proc.ExitCode)" -ForegroundColor $(if ($proc.ExitCode -eq 0) { "Green" } else { "Red" })

$capturedFiles = Get-ChildItem -Path $TargetDir -Filter "*.png"
Write-Host "Captured Proof Screenshots: $($capturedFiles.Count)" -ForegroundColor Cyan
foreach ($f in $capturedFiles) {
    Write-Host " - $($f.Name) ($($f.Length) bytes, LastWrite: $($f.LastWriteTime))" -ForegroundColor White
}

if ($capturedFiles.Count -ge 3 -and $proc.ExitCode -eq 0) {
    Write-Host "[SUCCESS] Subterranean Fog of War proof screenshots harvested successfully!" -ForegroundColor Green
    exit 0
} else {
    Write-Host "[WARNING] Expected at least 3 screenshots, found $($capturedFiles.Count)." -ForegroundColor Yellow
    exit 1
}
