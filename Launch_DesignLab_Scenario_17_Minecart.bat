@echo off
chcp 65001 > nul
setlocal enabledelayedexpansion

echo ===================================================================
echo   PROJECT CHIMERA -- DESIGN LAB SCENARIO 17
echo   Dwarven Minecart Kinematics, Rail Trajectory ^& Roller Physics
echo ===================================================================

set "TOOLS_DIR=C:\Users\para-\chimera_tools"
set "GODOT_EXE=%TOOLS_DIR%\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
set "SANDBOX_DIR=%~dp0src\Staging\_LabPresentationSandbox"

powershell -ExecutionPolicy Bypass -File "%~dp0scripts\sync_lab_sandbox.ps1" -Build -Scene "MinecartRailProvingGround.tscn"
if %ERRORLEVEL% NEQ 0 (
    echo [ERROR] Lab Presentation Sandbox build failed!
    pause
    exit /b %ERRORLEVEL%
)

echo Launching Scenario 17 Proving Ground in Godot...
start "" "%GODOT_EXE%" --path "%SANDBOX_DIR%" res://Scenes/MinecartRailProvingGround.tscn
