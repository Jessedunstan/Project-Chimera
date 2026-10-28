# Open the Project Chimera Master Plan Visualizer in the default browser
$htmlPath = Join-Path $PSScriptRoot "docs\dashboard\index.html"
Write-Host "Opening Project Chimera Master Plan Visualizer..." -ForegroundColor Cyan
Start-Process $htmlPath
