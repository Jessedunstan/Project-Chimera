@echo off
echo ========================================================
echo   Launching Project Chimera (Godot 4.7.2 Mono + .NET 8)
echo ========================================================

:: Setup local portable toolchain environment
set "PATH=C:\Users\para-\chimera_tools\dotnet;C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64;%PATH%"

cd /d "%~dp0src\Chimera.Presentation.Godot"

echo Building Chimera Solution (Presentation and Core)...
dotnet build "%~dp0Chimera.sln"
if %ERRORLEVEL% NEQ 0 (
    echo [ERROR] Build failed! Check compiler errors above.
    pause
    exit /b %ERRORLEVEL%
)

echo Starting Godot Interactive Simulation Viewport...
"C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --path .
