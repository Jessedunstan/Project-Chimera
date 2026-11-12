@echo off
setlocal
cd /d "%~dp0"
title Project Chimera - Design Lab Scenario 14: Master 53-Item Arsenal & 3D Gaussian Splats
echo =====================================================================
echo  Project Chimera: Design Lab 3D Proving Ground
echo  Scenario 14: Master 53-Item Arsenal ^& 3D Gaussian Splat Asset Studio
echo =====================================================================
echo.
echo Standard Studio Controls (Law VIII):
echo   [Click Viewport]  Capture mouse freelook (ESC to release cursor)
echo   [W, A, S, D]      Avatar Locomotion (Walk / Fly around 3D specimen)
echo   [Space / Ctrl]    Elevate / Descend
echo   [1, 2, 3]         Switch View Mode (1: Micro-Voxel, 2: Splat Cloud, 3: Hybrid Splat)
echo   [N / B]           Next / Previous Item in 53-Item Master Catalog
echo   [V] / [F5]        Toggle Camera: Hero First-Person / Commander Orbit
echo   [P]               Toggle Turntable Auto-Spin
echo   [S]               Toggle Bone Attachment Sockets (Grip / Sheath / Pocket)
echo   [F12]             Capture High-Resolution Proof Screenshot
echo.

set "PATH=C:\Users\para-\chimera_tools\dotnet;C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64;%PATH%"
set "GODOT_BIN=C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\sync_lab_sandbox.ps1" -Build -Scene "GaussianSplatAssetViewer.tscn"
if %ERRORLEVEL% NEQ 0 (
    echo [ERROR] Sandbox sync or build failed!
    pause
    exit /b %ERRORLEVEL%
)

"%GODOT_BIN%" --path "%~dp0src\Staging\_LabPresentationSandbox" "res://Scenes/GaussianSplatAssetViewer.tscn" %*
