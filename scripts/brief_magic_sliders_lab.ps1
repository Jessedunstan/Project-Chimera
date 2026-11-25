# Project Chimera — Briefing Launcher for Secondary Chat: DESIGN LAB (Magic Sliders & Anti-Hardcoding Audit)
[CmdletBinding()]
param()

$briefPath = Join-Path $PSScriptRoot "..\docs\briefs\DESIGN_LAB_MAGIC_SLIDERS_AND_ANTI_HARDCODING_BRIEF.md"
if (Test-Path $briefPath) {
    Write-Host "==========================================================================" -ForegroundColor Cyan
    Write-Host " PROJECT CHIMERA: DESIGN LAB PROMPT FOR SECONDARY CHAT" -ForegroundColor Yellow
    Write-Host "==========================================================================" -ForegroundColor Cyan
    Get-Content $briefPath | Out-Host
    Write-Host "==========================================================================" -ForegroundColor Cyan
    Write-Host "Dossier located at: $briefPath" -ForegroundColor Green
    Write-Host "Ready to paste into secondary chat: 'DESIGN LAB: Magic Sliders & Anti-Hardcoding Audit'" -ForegroundColor Green
} else {
    Write-Error "Briefing dossier not found at: $briefPath"
}
