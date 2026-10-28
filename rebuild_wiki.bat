@echo off
echo Recompiling Project Chimera Living Wiki...
set "PATH=C:\Users\para-\chimera_tools\dotnet;%PATH%"
powershell -ExecutionPolicy Bypass -File "%~dp0wiki\build_viewer.ps1"
echo Wiki recompiled successfully.
pause
