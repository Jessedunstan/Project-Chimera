@echo off
setlocal
echo ========================================================
echo   Launching Project Chimera (Godot 4.7.2 Mono + .NET 8)
echo ========================================================

:: Setup local portable toolchain environment
set "PATH=C:\Users\para-\chimera_tools\dotnet;C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64;%PATH%"
set "GODOT_BIN=C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
set "AUTO_REC=%USERPROFILE%\.gemini\config\scripts\auto_record.ps1"

cd /d "%~dp0src\Chimera.Presentation.Godot"
if %ERRORLEVEL% NEQ 0 exit /b %ERRORLEVEL%

echo Building Chimera Solution (Presentation and Core)...
dotnet build "%~dp0Chimera.sln"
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

echo Starting Godot Interactive Simulation Viewport...
if exist "%AUTO_REC%" (
    powershell -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File "%AUTO_REC%" -LaunchExe "%GODOT_BIN%" -LaunchArgs "--path . %*" -WorkingDir "%CD%" -OutFile "%USERPROFILE%\Videos\AntigravityCaptures\latest_chimera_main.mp4"
    if %ERRORLEVEL% EQU 0 exit /b 0
)

"%GODOT_BIN%" --path . %*
exit /b %ERRORLEVEL%
