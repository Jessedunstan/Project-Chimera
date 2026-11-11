@echo off
setlocal
cd /d "%~dp0"
echo =====================================================================
echo  Project Chimera: Design Lab Proving Ground Scenario 15
echo  Procedural Macro-Geometry, Continental Geomorphology & Fluvial Incision
echo  (Isolated Lab Presentation Sandbox - Dwarf Fortress Fluvial Sim)
echo =====================================================================
echo.
echo Standard Avatar Controls (Law VIII):
echo   [Click Viewport]  Capture mouse freelook (ESC to release cursor)
echo   [W, A, S, D]      Avatar Locomotion (Fly / Walk through landscape)
echo   [Space / Ctrl]    Ascend / Descend (Fly Up / Down)
echo   [Shift]           Sprint Boost (2.5x speed)
echo   [V]               Toggle Camera Mode: Hero Avatar Nav / Commander Orbit
echo   [T] / [/]         Command Chat (Press [Down Arrow] for categorized command menu)
echo   [F1]              Toggle Polygon Wireframe Mode
echo   [F2]              Toggle Hydrological Runoff Drainage Vectors
echo   [F3]              Toggle Lithology & Angle-of-Repose Color Tint
echo   [F12]             Capture High-Resolution Proof Screenshot
echo.

set "PATH=C:\Users\para-\chimera_tools\dotnet;C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64;%PATH%"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\sync_lab_sandbox.ps1" -Build -Scene "MacroGeometryProvingGround.tscn"
if %ERRORLEVEL% NEQ 0 (
    echo [ERROR] Sandbox sync or build failed!
    pause
    exit /b %ERRORLEVEL%
)

"C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --path "%~dp0src\Staging\_LabPresentationSandbox" "res://Scenes/MacroGeometryProvingGround.tscn" %*
