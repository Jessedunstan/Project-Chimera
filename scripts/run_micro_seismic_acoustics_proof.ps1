<#
.SYNOPSIS
    Automated 3D Proof Harvester for Scenario 18: Subterranean Micro-Seismic Acoustics, Cave-In Resonance & Canary Warnings.
#>
$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$GodotExe = "C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"
$ProjectDir = "$PSScriptRoot\..\src\Staging\_LabPresentationSandbox"
$TargetDir = "$PSScriptRoot\..\docs\dashboard\design_lab\testing\18_micro_seismic_acoustics"

# Terminate lingering background testhost processes to prevent binary file locks
Get-Process -Name "testhost*" -ErrorAction SilentlyContinue | Stop-Process -Force

Write-Host "Syncing Lab Presentation Sandbox for Scenario 18..." -ForegroundColor Cyan
& "$PSScriptRoot\sync_lab_sandbox.ps1" -Build -Scene "MicroSeismicAcousticsProvingGround.tscn"

Write-Host "Launching Godot Scenario 18 Proof Harvester..." -ForegroundColor Cyan
$proc = Start-Process -FilePath $GodotExe `
    -ArgumentList "--path `"$ProjectDir`" res://Scenes/MicroSeismicAcousticsProvingGround.tscn --capture-proof-and-exit" `
    -PassThru -Wait

Write-Host "Godot exited with code: $($proc.ExitCode)" -ForegroundColor $(if ($proc.ExitCode -eq 0) { "Green" } else { "Red" })
exit $proc.ExitCode
