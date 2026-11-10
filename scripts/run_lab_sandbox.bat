@echo off
setlocal
echo ===================================================================
echo   PROJECT CHIMERA -- LAB PRESENTATION SANDBOX LAUNCHER
echo   Compiles and launches isolated Godot Mini Design Lab scenes
echo   without modifying src/Chimera.Presentation.Godot/ or run_game.bat
echo ===================================================================

set "SCENE=%~1"
if "%SCENE%"=="" set "SCENE=ContinuousVoxelSlidersProvingGround.tscn"

set "PATH=C:\Users\para-\chimera_tools\dotnet;C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64;%PATH%"

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0sync_lab_sandbox.ps1" -Build -Scene "%SCENE%"
if %ERRORLEVEL% NEQ 0 (
    echo [ERROR] Sandbox sync or build failed!
    pause
    exit /b %ERRORLEVEL%
)

echo.
echo Launching Godot Lab Sandbox: res://Scenes/%SCENE%...
"C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --path "%~dp0..\src\Staging\_LabPresentationSandbox" "res://Scenes/%SCENE%" %2 %3 %4 %5
