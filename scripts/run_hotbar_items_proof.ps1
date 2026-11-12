<#
.SYNOPSIS
    Automated 53 Micro-Voxel Hotbar Viewmodel Proof Harvester for Project Chimera.
.DESCRIPTION
    Launches Godot with --capture-hotbar-proof to verify that the avatar's first-person viewmodel arm
    renders equipped micro-voxel items (tools, weapons, organs, crucibles) and tactile hotbar HUD,
    saving visual proof to docs/dashboard/design_lab/testing/hotbar_items/.
#>

$ErrorActionPreference = "Stop"
$OutputEncoding = [System.Text.Encoding]::UTF8
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$GodotExe = "C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
$ProjectDir = "$PSScriptRoot\..\src\Chimera.Presentation.Godot"
$TargetDir = "$PSScriptRoot\..\docs\dashboard\design_lab\testing\hotbar_items"

if (-not (Test-Path $TargetDir)) {
    New-Item -ItemType Directory -Path $TargetDir -Force | Out-Null
}

Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "  PROJECT CHIMERA -- 53 MICRO-VOXEL HOTBAR VIEWMODEL PROOF HARVESTER" -ForegroundColor Cyan
Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "Launching Godot to verify viewmodel arm & hotbar items..." -ForegroundColor Yellow

$proc = Start-Process -FilePath $GodotExe `
    -ArgumentList "--path `"$ProjectDir`" res://Scenes/World.tscn -- --capture-hotbar-proof" `
    -PassThru -Wait

Write-Host "Godot finished with exit code: $($proc.ExitCode)" -ForegroundColor $(if ($proc.ExitCode -eq 0) { "Green" } else { "Red" })

$capturedFiles = Get-ChildItem -Path $TargetDir -Filter "*.png"
Write-Host "Captured Proof Screenshots: $($capturedFiles.Count)" -ForegroundColor Cyan
foreach ($f in $capturedFiles) {
    Write-Host " - $($f.Name) ($($f.Length) bytes, LastWrite: $($f.LastWriteTime))" -ForegroundColor White
}

if ($capturedFiles.Count -ge 1 -and $proc.ExitCode -eq 0) {
    Write-Host "[SUCCESS] Hotbar viewmodel proof screenshot harvested successfully!" -ForegroundColor Green
    exit 0
} else {
    Write-Host "[WARNING] Expected at least 1 screenshot, found $($capturedFiles.Count)." -ForegroundColor Yellow
    exit 1
}
