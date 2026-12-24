@echo off
setlocal
title Project Chimera - Isolated Test Game (Seed 3249654f4f44954)
echo ===================================================================
echo   PROJECT CHIMERA -- ISOLATED TEST REPLICA (SEED 3249654f4f44954)
echo ===================================================================
echo   - Exact replica of the main game engine (builds latest local git)
echo   - Dedicated isolated seed: 3249654f4f44954 (0x03249654F4F44954)
echo   - Independent player session persistence & storage state
echo ===================================================================
echo.

:: Setup local portable toolchain environment
set "PATH=C:\Users\para-\chimera_tools\dotnet;C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64;%PATH%"
set "GODOT_BIN=C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
set "AUTO_REC=%USERPROFILE%\.gemini\config\scripts\auto_record.ps1"

cd /d "%~dp0..\src\Chimera.Presentation.Godot"
if %ERRORLEVEL% NEQ 0 exit /b %ERRORLEVEL%

echo [1/2] Building Chimera Solution with latest local git state...
dotnet build "%~dp0..\Chimera.sln"
if %ERRORLEVEL% NEQ 0 (
    echo [ERROR] Build failed! Check compiler errors above.
    pause
    exit /b %ERRORLEVEL%
)

if not exist "%GODOT_BIN%" (
    echo [ERROR] Godot binary not found at: %GODOT_BIN%
    pause
    exit /b 1
)

echo [2/2] Launching Godot 3D Simulation for Isolated Seed 3249654f4f44954...
if exist "%AUTO_REC%" (
    powershell -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File "%AUTO_REC%" -LaunchExe "%GODOT_BIN%" -LaunchArgs "--path . -- --seed 3249654f4f44954 %*" -WorkingDir "%CD%" -OutFile "%USERPROFILE%\Videos\AntigravityCaptures\latest_chimera_test_seed.mp4"
    if %ERRORLEVEL% EQU 0 exit /b 0
)

"%GODOT_BIN%" --path . -- --seed 3249654f4f44954 %*
exit /b %ERRORLEVEL%
