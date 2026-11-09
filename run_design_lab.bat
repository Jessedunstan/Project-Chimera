@echo off
echo ========================================================
echo   Launching Design Lab Proving Ground (Godot 4.7.2 Mono)
echo   Scenario 01: Pressurized Hydrology & Dam Blowout
echo ========================================================

:: Setup local portable toolchain environment
set "PATH=C:\Users\para-\chimera_tools\dotnet;C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64;%PATH%"

cd /d "%~dp0src\Chimera.Presentation.Godot"

echo Building C# solution...
dotnet build "%~dp0Chimera.sln"
if %ERRORLEVEL% NEQ 0 (
    echo [ERROR] Build failed! Check compiler errors above.
    pause
    exit /b %ERRORLEVEL%
)

echo Starting Design Lab 3D Proving Ground Viewport...
"C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --path . Scenes/DesignLabWorld.tscn
