@echo off
setlocal
echo Recompiling Project Chimera Living Wiki...
set "PATH=C:\Users\para-\chimera_tools\dotnet;%PATH%"
cd /d "%~dp0"
if %ERRORLEVEL% NEQ 0 exit /b %ERRORLEVEL%
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0wiki\build_viewer.ps1"
set "WIKI_EXIT=%ERRORLEVEL%"
if %WIKI_EXIT% NEQ 0 (
    echo [ERROR] Wiki build failed!
    pause
    exit /b %WIKI_EXIT%
)
echo Wiki recompiled successfully.
pause
exit /b 0
