<#
.SYNOPSIS
    Autonomous In-Game Visual Proof Harvester for Project Chimera Design Lab.
.DESCRIPTION
    Boots Godot directly into Scenes/DesignLabWorld.tscn, executes 80 simulation frames
    (allowing continuous natural hydrology ticks and dam blowouts to occur), captures
    a pristine 1080p GPU framebuffer proof screenshot to disk, and cleanly terminates.
#>

$ErrorActionPreference = "Stop"
$OutputEncoding = [System.Text.Encoding]::UTF8
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$GodotExe = "C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
$ProjectDir = "$PSScriptRoot\..\src\Chimera.Presentation.Godot"
$TargetProof = "$PSScriptRoot\..\docs\dashboard\design_lab\testing\01_pressurized_hydrology_and_dams\screenshot_automated_proof.png"

Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "  PROJECT CHIMERA -- AUTONOMOUS IN-GAME PROOF HARVESTER" -ForegroundColor Cyan
Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "Launching Godot to capture automated visual proof..." -ForegroundColor Yellow

$proc = Start-Process -FilePath $GodotExe `
    -ArgumentList "--path `"$ProjectDir`" Scenes/DesignLabWorld.tscn -- --capture-proof-and-exit" `
    -PassThru -Wait

if ($proc.ExitCode -eq 0 -and (Test-Path $TargetProof)) {
    $fileInfo = Get-Item $TargetProof
    Write-Host "[SUCCESS] Proof captured! ($($fileInfo.Length) bytes)" -ForegroundColor Green
    Write-Host "File: $($fileInfo.FullName)" -ForegroundColor White
} else {
    Write-Host "[ERROR] Failed to harvest in-game proof. ExitCode: $($proc.ExitCode)" -ForegroundColor Red
    exit 1
}
