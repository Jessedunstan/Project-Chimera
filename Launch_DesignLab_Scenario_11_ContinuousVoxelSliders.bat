@echo off
title Project Chimera - Design Lab Scenario 11: Continuous Voxel Sliders
echo ===================================================================
echo   PROJECT CHIMERA -- DESIGN LAB 3D PROVING GROUND
echo   Scenario 11: 12-Byte Continuous Voxel Slider Architecture,
echo   Smooth Hydrology & Isolated Lab Presentation Sandbox
echo ===================================================================
echo.
echo Launching isolated Godot sandbox: Scenes/ContinuousVoxelSlidersProvingGround.tscn...
echo Controls:
echo   [W/A/S/D]     Camera locomotion
echo   [F12]         Save proof screenshot
echo   [ESC]         Toggle mouse cursor
echo.

set "PATH=C:\Users\para-\chimera_tools\dotnet;C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64;%PATH%"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\sync_lab_sandbox.ps1" -Build -Scene "ContinuousVoxelSlidersProvingGround.tscn"
if %ERRORLEVEL% NEQ 0 (
    echo [ERROR] Sandbox sync or build failed!
    pause
    exit /b %ERRORLEVEL%
)

"C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --path "%~dp0src\Staging\_LabPresentationSandbox" "res://Scenes/ContinuousVoxelSlidersProvingGround.tscn" %*
