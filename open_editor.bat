@echo off
setlocal
echo Opening Project Chimera in Godot 4 Editor...
set "PATH=C:\Users\para-\chimera_tools\dotnet;C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64;%PATH%"
set "GODOT_BIN=C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
cd /d "%~dp0src\Chimera.Presentation.Godot"
if %ERRORLEVEL% NEQ 0 exit /b %ERRORLEVEL%
if not exist "%GODOT_BIN%" (
    echo [ERROR] Godot binary not found at: %GODOT_BIN%
    pause
    exit /b 1
)
"%GODOT_BIN%" -e --path . %*
exit /b %ERRORLEVEL%
