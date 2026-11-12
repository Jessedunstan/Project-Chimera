@echo off
setlocal
cd /d "%~dp0"
echo =====================================================================
echo  Project Chimera: Design Lab Proving Ground Scenario 18
echo  Subterranean Micro-Seismic Acoustics, Cave-In Resonance & Canary Warnings (Isolated Lab Presentation Sandbox)
echo =====================================================================

set "PATH=C:\Users\para-\chimera_tools\dotnet;C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64;%PATH%"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\sync_lab_sandbox.ps1" -Build -Scene "MicroSeismicAcousticsProvingGround.tscn"
if %ERRORLEVEL% NEQ 0 (
    echo [ERROR] Sandbox sync or build failed!
    pause
    exit /b %ERRORLEVEL%
)

"C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --path "%~dp0src\Staging\_LabPresentationSandbox" "res://Scenes/MicroSeismicAcousticsProvingGround.tscn" %*
