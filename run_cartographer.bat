@echo off
setlocal
chcp 65001 > nul
set "Path=%Path%;C:\Users\para-\chimera_tools\dotnet"
echo ===============================================================================
echo   CHIMERA SEED CARTOGRAPHER & GEOLOGICAL FORMATION FINDER (CLI/GUI)
echo   (Chunkbase / Amidst Parity)
echo ===============================================================================
dotnet run --project "%~dp0tools\ChimeraCartographer\ChimeraCartographer.csproj" -- --seed 1337 --radius 16 --find all --gui
pause
