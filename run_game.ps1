# Launch script for Project Chimera interactive viewport
$env:Path = "C:\Users\para-\chimera_tools\dotnet;C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64;" + [Environment]::GetEnvironmentVariable("Path", "Machine") + ";" + [Environment]::GetEnvironmentVariable("Path", "User")

Write-Host "========================================================" -ForegroundColor Cyan
Write-Host "  Launching Project Chimera (Godot 4.7.2 Mono + .NET 8) " -ForegroundColor Cyan
Write-Host "========================================================" -ForegroundColor Cyan

$scriptRoot = $PSScriptRoot
Set-Location "$scriptRoot\src\Chimera.Presentation.Godot"

Write-Host "Building C# solution..." -ForegroundColor Yellow
dotnet build "$scriptRoot\Chimera.sln"
if ($LASTEXITCODE -ne 0) {
    Write-Error "Build failed! Please resolve errors."
    exit $LASTEXITCODE
}

Write-Host "Starting Godot interactive window..." -ForegroundColor Green
& "C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --path .
