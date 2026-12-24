@echo off
title Project Chimera - Radial Hollow Earth (Seed 3249654f4f44954)
echo ===================================================================
echo   PROJECT CHIMERA -- RADIAL HOLLOW EARTH (SEED 3249654f4f44954)
echo ===================================================================
echo   - 360-degree isotropic radial gravity (gDir = normalize(pos - center))
echo   - Central Dragon Sun lighting, DualContour shell & 0-7 radial fluids
echo   - 2-block radial inward clearance spawn (-gDir toward Dragon Sun)
echo   - Dedicated isolated seed: 3249654f4f44954 (0x03249654F4F44954)
echo ===================================================================
echo.

:: Setup local portable toolchain environment
set "PATH=C:\Users\para-\chimera_tools\dotnet;C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64;%PATH%"

cd /d "%~dp0..\src\Chimera.Presentation.Godot"

echo [1/2] Building Chimera Solution with latest local git state...
dotnet build "%~dp0..\Chimera.sln"
if %ERRORLEVEL% NEQ 0 (
    echo [ERROR] Build failed! Check compiler errors above.
    pause
    exit /b %ERRORLEVEL%
)

echo [2/2] Launching Godot 3D Radial Hollow Earth (Seed 3249654f4f44954)...
"C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --path . -- --seed 3249654f4f44954 --radial-hollow-earth %*
