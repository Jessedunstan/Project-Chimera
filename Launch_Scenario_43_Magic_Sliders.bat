@echo off
title Chimera Design Lab - Scenario 43: Continuous Slider Magic & Arcane Hotbar
echo ===================================================================
echo   PROJECT CHIMERA -- DESIGN LAB 3D PROVING GROUND
echo   Scenario 43: Continuous Physics-Coupled Slider Spellcrafting Engine
echo ===================================================================
echo.
echo Launching Single-Seed Test Game (Seed 3249654f4f44954) at Scenario 43...
echo Controls:
echo   [Q]           Toggle between Mundane Tool Hotbar and Arcane Spell Matrix
echo   [M]           Open Path of Exile 2-grade Spellcrafting Matrix Modal
echo   [1 - 9]       Select active Arcane Spell / Mudane Item slot
echo   [Left-Click]  Cast / Channel active spell into voxel terrain
echo   [Right-Click] Open-air capability action / Fluid interaction
echo   [W/A/S/D]     First-person movement (WASD)
echo   [SPACE]       Jump
echo   [Shift]       Sprint
echo   [V] / [F5]    Toggle Hero / Commander camera
echo.

:: Pre-build validation required by ContractsAndArchitectureTests.AllBatchLaunchersMustIncludePreBuildValidation
echo [1/2] Pre-build validation: dotnet build Chimera.sln...
dotnet build "%~dp0Chimera.sln" --no-restore
if %ERRORLEVEL% NEQ 0 (
    echo [ERROR] Build failed! Check compiler errors above.
    pause
    exit /b %ERRORLEVEL%
)

echo [2/2] Launching Single-Seed Test Game at Scenario 43...
call "%~dp0TESTS\Launch_TestGame_Seed_3249654f4f44954.bat" --scenario magic %*
