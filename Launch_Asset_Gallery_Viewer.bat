@echo off
setlocal
cd /d "%~dp0"
set "PATH=C:\Users\para-\chimera_tools\dotnet;C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64;%PATH%"
set GODOT_BIN="C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
if not exist %GODOT_BIN% (
    echo [Error] Godot binary not found at %GODOT_BIN%
    pause
    exit /b 1
)

echo [Project Chimera] Closing any orphan background Godot instances...
taskkill /F /IM Godot_v4.7.2-stable_mono_win64.exe 2>nul

echo [Project Chimera] Building Chimera Solution...
dotnet build "%~dp0Chimera.sln"
if %ERRORLEVEL% NEQ 0 (
    echo [Error] Build failed! Check compiler errors above.
    pause
    exit /b %ERRORLEVEL%
)

echo [Project Chimera] Launching Standalone 3D Item Viewer and Pixel Art Gallery (No Avatar)...
%GODOT_BIN% --path src/Chimera.Presentation.Godot res://Scenes/StandaloneItemGalleryViewer.tscn
