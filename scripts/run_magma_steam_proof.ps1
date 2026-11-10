<#
.SYNOPSIS
    Automated In-Game Geothermal Magma & Hydrothermal Steam Explosion Proof Harvester for Project Chimera Design Lab.
.DESCRIPTION
    Launches Godot directly into Scenes/MagmaSteamProvingGround.tscn with --capture-proof-and-exit.
    Executes automated thermodynamic proving ground sequence:
    1. Stage 1: Captures initial boiling magma caldera pool (T ~ 1350K) and intact granite sluice gate (screenshot_magma_caldera.png).
    2. Blows 2-block granite sluice gate, releasing elevated water cascade directly into the magma pool.
    3. Stage 2: Simulates hydrothermal flash steam reaction (1,600x volume expansion), instant obsidian crust quenching (MaterialId.RockObsidian),
       and pneumatic steam shockwave shattering brittle overhang (screenshot_steam_explosion.png).
    Saves proof artifacts to docs/dashboard/design_lab/testing/05_geothermal_magma_and_steam/ and cleanly terminates.
#>

$ErrorActionPreference = "Stop"
$OutputEncoding = [System.Text.Encoding]::UTF8
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$GodotExe = "C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
$ProjectDir = "$PSScriptRoot\..\src\Chimera.Presentation.Godot"
$TargetDir = "$PSScriptRoot\..\docs\dashboard\design_lab\testing\05_geothermal_magma_and_steam"

if (-not (Test-Path $TargetDir)) {
    New-Item -ItemType Directory -Path $TargetDir -Force | Out-Null
}

Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "  PROJECT CHIMERA -- GEOTHERMAL MAGMA & STEAM PROOF HARVESTER" -ForegroundColor Cyan
Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "Launching Godot to execute geothermal magma & hydrothermal steam explosion simulation..." -ForegroundColor Yellow

$proc = Start-Process -FilePath $GodotExe `
    -ArgumentList "--path `"$ProjectDir`" Scenes/MagmaSteamProvingGround.tscn -- --capture-proof-and-exit" `
    -PassThru -Wait

Write-Host "Godot simulation finished with exit code: $($proc.ExitCode)" -ForegroundColor $(if ($proc.ExitCode -eq 0) { "Green" } else { "Red" })

$capturedFiles = Get-ChildItem -Path $TargetDir -Filter "screenshot_*.png"
Write-Host "Captured Proof Screenshots: $($capturedFiles.Count)" -ForegroundColor Cyan
foreach ($f in $capturedFiles) {
    Write-Host " - $($f.Name) ($($f.Length) bytes, LastWrite: $($f.LastWriteTime))" -ForegroundColor White
}

if ($capturedFiles.Count -ge 2 -and $proc.ExitCode -eq 0) {
    Write-Host "[SUCCESS] All geothermal magma & hydrothermal steam proof screenshots harvested successfully!" -ForegroundColor Green
    exit 0
} else {
    Write-Host "[WARNING] Expected at least 2 screenshots, found $($capturedFiles.Count)." -ForegroundColor Yellow
    exit 1
}
